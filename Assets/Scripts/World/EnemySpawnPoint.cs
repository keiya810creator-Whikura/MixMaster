using System.Collections.Generic;
using UnityEngine;
using MixMaster.Combat;
using MixMaster.Monsters;
using MixMaster.Core;
using UnityEngine.SceneManagement;

namespace MixMaster.World
{
    [DisallowMultipleComponent]
    public sealed class EnemySpawnPoint : MonoBehaviour
    {
        [Header("MonsterSO")]
        [SerializeField] private MonsterSO monsterDefinition;
        [Tooltip("MapSO が設定されていない場合に使う基準レベル。")]
        [SerializeField, Min(1)] private int monsterLevel = 1;

        [Header("Legacy / Fallback Enemy")]
        [Tooltip("Used only when MonsterSO has no Enemy Prefab, or when MonsterSO is not assigned.")]
        [SerializeField] private GameObject enemyPrefab;

        [Header("Spawn")]
        [SerializeField, Min(0f)] private float spawnInterval = 5f;
        [SerializeField, Min(1)] private int maxAlive = 5;
        [SerializeField] private bool spawnImmediately = true;
        [SerializeField, Min(0f)] private float randomSpawnRadius = 1f;

        [Header("Runtime / Altar Hook")]
        [Tooltip("1 = normal, 0.5 = twice as fast, 0 = instant respawn. Later the altar system can control this value.")]
        [SerializeField, Min(0f)] private float spawnIntervalMultiplier = 1f;

        private readonly List<EnemyHealth> aliveEnemies = new List<EnemyHealth>();
        private float nextSpawnTime;
        private int pendingSpawnCount;
        private bool usesFieldBudget;
        private static readonly FieldEnemySpawnBudget<EnemySpawnPoint> fieldBudget =
            new FieldEnemySpawnBudget<EnemySpawnPoint>(5);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetFieldBudget() => fieldBudget.Reset();

        private void CancelPendingBatch()
        {
            pendingSpawnCount = 0;
            fieldBudget.Cancel(this);
        }

        private AltarManager altarManager;
        private SpawnManager spawnManager;
        private MapManager mapManager;

        public MonsterSO MonsterDefinition => monsterDefinition;
        public int MonsterLevel
        {
            get
            {
                MonsterRuntimeSetup fallback = monsterDefinition == null
                    ? enemyPrefab?.GetComponent<MonsterRuntimeSetup>() : null;
                return ResolveBaseLevel(GetMapDefinition(),
                    monsterDefinition ?? fallback?.Definition, fallback?.Level ?? monsterLevel, out _);
            }
        }
        public float BaseSpawnInterval => GetBaseSpawnInterval();
        public float SpawnIntervalMultiplier => spawnIntervalMultiplier;
        public int AliveCount => aliveEnemies.Count;

        private void OnEnable()
        {
            CancelPendingBatch();
            usesFieldBudget = GetComponentInParent<TilemapMapRoot>(true) != null;
            CacheManagers();

            if (altarManager != null)
                altarManager.AltarProgressChanged += HandleAltarProgressChanged;

            // Re-entering a map should start a fresh spawn cycle rather than
            // keeping a timer from the last visit to this inactive map.
            if (Application.isPlaying)
                StartSpawnCycle();
        }

        private void Start() => StartSpawnCycle();

        private void StartSpawnCycle()
        {
            float interval = GetEffectiveSpawnInterval(out bool manuallyStopped);
            // Even an immediate first wave must respect a saved field stop.
            // Keep the previous first-wave behavior in automatic mode.
            nextSpawnTime = manuallyStopped
                ? float.PositiveInfinity
                : spawnImmediately ? Time.time : Time.time + interval;
        }

        private void OnDisable()
        {
            CancelPendingBatch();
            if (altarManager != null)
                altarManager.AltarProgressChanged -= HandleAltarProgressChanged;

            // Spawned enemies live outside the TilemapMapRoot hierarchy.
            // Clean them up on leaving that map, otherwise they would remain
            // visible and hostile while the player is in a different map.
            // Only applies to spawners owned by a TilemapMapRoot.
            if (!Application.isPlaying ||
                GetComponentInParent<TilemapMapRoot>(true) == null)
                return;

            for (int i = 0; i < aliveEnemies.Count; i++)
            {
                EnemyHealth enemy = aliveEnemies[i];
                if (enemy == null)
                    continue;

                enemy.Died -= HandleEnemyDied;
                enemy.gameObject.SetActive(false);
                Destroy(enemy.gameObject);
            }
            aliveEnemies.Clear();
        }

        private void Update()
        {
            aliveEnemies.RemoveAll(x => x == null || !x.IsAlive);

            // A cooldown still applies to the whole batch. For field maps, a
            // shared FIFO budget spreads instantiation across frames instead
            // of filling every spawn point in the first frame after arrival.
            int missingCount = maxAlive - aliveEnemies.Count;
            if (missingCount <= 0)
            {
                CancelPendingBatch();
                return;
            }
            if (pendingSpawnCount == 0 && Time.time < nextSpawnTime)
            {
                fieldBudget.Cancel(this);
                return;
            }

            GameObject prefab = ResolveEnemyPrefab();
            if (prefab == null)
            {
                CancelPendingBatch();
                return;
            }

            int requested = pendingSpawnCount > 0
                ? Mathf.Min(pendingSpawnCount, missingCount)
                : missingCount;

            int count = usesFieldBudget
                ? fieldBudget.Take(this, requested, Time.frameCount)
                : requested;
            if (count <= 0) return;

            // Snapshot the vacancies at the beginning of a batch. A death
            // during the staggered fill does not restart the cooldown or add
            // another free spawn to this batch.
            pendingSpawnCount = requested - count;
            for (int i = 0; i < count; i++)
                SpawnEnemyInternal(prefab);

            if (pendingSpawnCount > 0 && aliveEnemies.Count < maxAlive) return;

            CancelPendingBatch();
            // Do the altar/respawn-delay lookup once per completed batch.
            nextSpawnTime = Time.time + GetEffectiveSpawnInterval();
        }

        public void SetEnemyPrefab(GameObject prefab)
        {
            CancelPendingBatch();
            enemyPrefab = prefab;
        }

        public void SetSpawnIntervalMultiplier(float multiplier)
        {
            spawnIntervalMultiplier = Mathf.Max(0f, multiplier);
        }

        public void SetMonster(
            MonsterSO definition,
            int level = 1)
        {
            CancelPendingBatch();
            monsterDefinition = definition;
            monsterLevel = Mathf.Max(1, level);

            nextSpawnTime =
                Time.time + GetEffectiveSpawnInterval();
        }

        public void SpawnEnemy()
        {
            GetEffectiveSpawnInterval(out bool manuallyStopped);
            if (manuallyStopped) return;
            GameObject prefab = ResolveEnemyPrefab();

            if (prefab == null ||
                aliveEnemies.Count >= maxAlive)
            {
                return;
            }

            // Explicit single-spawn callers own their timing; cancel any
            // outstanding automatic fill before this immediate spawn.
            CancelPendingBatch();
            SpawnEnemyInternal(prefab);
            nextSpawnTime = Time.time + GetEffectiveSpawnInterval();
        }

        private void SpawnEnemyInternal(GameObject prefab)
        {
            Vector2 offset = randomSpawnRadius > 0f
                ? Random.insideUnitCircle * randomSpawnRadius
                : Vector2.zero;

            Vector3 spawnPosition =
                transform.position + (Vector3)offset;

            GameObject enemyObject =
                Instantiate(
                    prefab,
                    spawnPosition,
                    Quaternion.identity);

            // Root instantiation uses the active scene, which can be a
            // different scene from this map during additive loading.
            if (enemyObject.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(enemyObject, gameObject.scene);

            MonsterRuntimeSetup runtimeSetup =
                enemyObject.GetComponent<MonsterRuntimeSetup>();

            MonsterSO definition = monsterDefinition ?? runtimeSetup?.Definition;
            int fallbackLevel = monsterDefinition == null && runtimeSetup != null
                ? runtimeSetup.Level : monsterLevel;
            MapSO map = GetMapDefinition();
            int baseLevel = ResolveBaseLevel(map, definition, fallbackLevel, out bool isStrongEnemy);
            if (definition != null)
            {
                if (runtimeSetup == null)
                    runtimeSetup = enemyObject.AddComponent<MonsterRuntimeSetup>();

                int ordinaryLevel = MonsterRuntimeSetup.RollNonDungeonLevel(baseLevel);
                if (map != null && !map.isTown && RegionDeliveryManager.IsField && !isStrongEnemy &&
                    GiantFieldRules.IsGiantRoll(Random.Range(0, 100)) &&
                    !HasActiveGiant(enemyObject))
                {
                    runtimeSetup.InitializeFieldGiant(definition, ordinaryLevel);
                }
                else
                {
                    runtimeSetup.Initialize(definition, ordinaryLevel);
                }
            }

            EnemyHealth health =
                enemyObject.GetComponent<EnemyHealth>();

            if (health == null)
                health = enemyObject.AddComponent<EnemyHealth>();

            health.IsBoss = isStrongEnemy;

            EnemyWanderAI wander =
                enemyObject.GetComponent<EnemyWanderAI>();

            if (wander != null)
                wander.SetHome(transform.position);

            aliveEnemies.Add(health);
            health.Died += HandleEnemyDied;
        }

        private static bool HasActiveGiant(GameObject spawning)
        {
            // Normal field roots despawn enemies on exit; at most one giant
            // occupies a regular slot in the active field at a time.
            var enemies = EnemyHealth.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                var enemy = enemies[i];
                if (enemy != null && enemy.IsAlive && enemy.IsFieldGiant &&
                    enemy.gameObject.scene == spawning.scene)
                    return true;
            }
            return false;
        }

        private MapSO GetMapDefinition() =>
            GetComponentInParent<TilemapMapRoot>(true)?.MapDefinition;

        private static bool IsStrongEnemy(MapSO map, MonsterSO definition) =>
            map != null && definition != null && map.bossMonster == definition;

        private static int ResolveBaseLevel(MapSO map, MonsterSO definition, int fallbackLevel,
            out bool isStrongEnemy)
        {
            isStrongEnemy = IsStrongEnemy(map, definition);
            if (map == null)
                return Mathf.Max(1, fallbackLevel);

            return Mathf.Max(1, isStrongEnemy ? map.strongMonsterLevel : map.normalMonsterLevel);
        }

        private GameObject ResolveEnemyPrefab()
        {
            if (monsterDefinition != null &&
                monsterDefinition.enemyPrefab != null)
            {
                return monsterDefinition.enemyPrefab;
            }

            return enemyPrefab;
        }

        private void HandleEnemyDied(EnemyHealth enemy)
        {
            if (enemy != null)
                enemy.Died -= HandleEnemyDied;

            aliveEnemies.Remove(enemy);
            if (pendingSpawnCount == 0)
                nextSpawnTime = Time.time + GetEffectiveSpawnInterval();
        }

        private float GetBaseSpawnInterval()
        {
            if (monsterDefinition != null)
            {
                return Mathf.Max(
                    0f,
                    monsterDefinition.baseRespawnInterval);
            }

            return Mathf.Max(0f, spawnInterval);
        }

        private float GetEffectiveSpawnInterval() => GetEffectiveSpawnInterval(out _);

        private float GetEffectiveSpawnInterval(out bool manuallyStopped)
        {
            manuallyStopped = false;
            MapSO map = GetMapDefinition();
            MonsterSO definition = monsterDefinition != null
                ? monsterDefinition : enemyPrefab?.GetComponent<MonsterRuntimeSetup>()?.Definition;
            float interval = SpawnManager.ApplyRespawnBonuses(GetAltarSpawnInterval(out AltarProgressRecord record),
                RegionDeliveryManager.IsField, IsStrongEnemy(map, definition));

            // Map roots, not dungeon room or raid spawners. A map can activate
            // before MapManager announces its new mode, so use its own data.
            if (map != null && !map.isTown && record != null)
            {
                int setting = FieldRespawnRules.Setting(record);
                manuallyStopped = setting == FieldRespawnRules.Stopped;
                return FieldRespawnRules.Delay(GetBaseSpawnInterval(), interval, setting);
            }
            return interval;
        }

        private float GetAltarSpawnInterval(out AltarProgressRecord altarRecord)
        {
            altarRecord = null;
            float baseInterval =
                Mathf.Max(
                    0f,
                    GetBaseSpawnInterval());

            if (monsterDefinition == null)
            {
                return baseInterval *
                       Mathf.Max(0f, spawnIntervalMultiplier);
            }

            CacheManagers();

            if (altarManager == null ||
                spawnManager == null)
            {
                return baseInterval *
                       Mathf.Max(0f, spawnIntervalMultiplier);
            }

            string mapId =
                ResolveCurrentMapId();

            AltarProgressRecord record =
                altarManager.GetOrCreateMonster(
                    mapId,
                    monsterDefinition.monsterId);
            altarRecord = record;

            bool canRespawn =
                spawnManager.TryGetRespawnDelay(
                    baseInterval,
                    record.spawnEfficiencyLevel,
                    AltarBalance.SpawnEfficiencyMaxLevel,
                    record.postMaxRespawnEnabled,
                    record.postMaxRespawnDelayScale,
                    out float delaySeconds);

            if (!canRespawn)
                return float.PositiveInfinity;

            return Mathf.Max(
                0f,
                delaySeconds *
                Mathf.Max(0f, spawnIntervalMultiplier));
        }

        private void HandleAltarProgressChanged(
            AltarProgressRecord record)
        {
            if (record == null ||
                monsterDefinition == null)
            {
                return;
            }

            if (!string.Equals(
                    record.monsterId,
                    monsterDefinition.monsterId,
                    System.StringComparison.Ordinal))
            {
                return;
            }

            if (!string.Equals(
                    record.mapId,
                    ResolveCurrentMapId(),
                    System.StringComparison.Ordinal))
            {
                return;
            }

            CancelPendingBatch();
            float interval =
                GetEffectiveSpawnInterval();

            nextSpawnTime =
                float.IsPositiveInfinity(interval)
                    ? float.PositiveInfinity
                    : Time.time + interval;
        }

        private void CacheManagers()
        {
            if (altarManager == null)
                altarManager = FindFirstObjectByType<AltarManager>();

            if (spawnManager == null)
                spawnManager = FindFirstObjectByType<SpawnManager>();

            if (mapManager == null)
                mapManager = FindFirstObjectByType<MapManager>();
        }

        private string ResolveCurrentMapId()
        {
            // Resolve the owning map even during transition activation.
            MapSO map = GetMapDefinition();
            if (map != null && !string.IsNullOrWhiteSpace(map.mapId)) return map.mapId;
            if (mapManager != null &&
                !string.IsNullOrWhiteSpace(
                    mapManager.CurrentMapId))
            {
                return mapManager.CurrentMapId;
            }

            return SceneManager
                .GetActiveScene()
                .name;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            monsterLevel = Mathf.Max(1, monsterLevel);
            spawnInterval = Mathf.Max(0f, spawnInterval);
            maxAlive = Mathf.Max(1, maxAlive);
            randomSpawnRadius = Mathf.Max(0f, randomSpawnRadius);
            spawnIntervalMultiplier = Mathf.Max(0f, spawnIntervalMultiplier);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.DrawWireSphere(transform.position, randomSpawnRadius);
        }
#endif
    }
}
