using System;
using System.Collections.Generic;
using MixMaster.Combat;
using MixMaster.Core;
using MixMaster.Monsters;
using UnityEngine;

namespace MixMaster.World
{
    /// <summary>
    /// Seeded placement is planned at generation; each room spawns once
    /// when the player first steps into it. Field EnemySpawnPoints and
    /// dungeon boss/treasure rules are unchanged.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DungeonEnemySpawner : MonoBehaviour
    {

        private const decimal NormalLevelMultiplier = 1.025m;
        private const int NormalMinimumLevelGain = 1;

        [Header("Normal monster placement")]
        [SerializeField, Min(0)] private int minMonstersPerRoom = 5;
        [SerializeField, Min(0)] private int maxMonstersPerRoom = 5;

        [Header("Mid boss (per DungeonGenerationSettings.sideBossCount)")]
        [SerializeField, Min(1f)] private float midBossSizeMultiplier = 1.5f;
        [SerializeField, Min(1)] private int midBossHpMultiplier = 5;

        [Header("Final boss")]
        [SerializeField, Min(1f)] private float finalBossSizeMultiplier = 2f;
        [SerializeField, Min(1)] private int finalBossHpMultiplier = 10;

        [Header("Debug")]
        [SerializeField] private bool logSpawnSummary = true;

        private readonly Dictionary<EnemyHealth, DungeonEnemyRole> liveEnemies =
            new Dictionary<EnemyHealth, DungeonEnemyRole>();
        private DungeonMapGenerator generator;
        private DungeonManager dungeon;
        private bool finalBossReported;
        private int remainingDangerEnemies;
        private readonly struct PlannedEnemy
        {
            public readonly MonsterSO Definition;
            public readonly Vector2Int Offset;
            public readonly int Level;
            public readonly DungeonEnemyRole Role;
            public readonly float SizeMultiplier;
            public readonly int HpMultiplier;

            public PlannedEnemy(MonsterSO definition, Vector2Int offset, int level,
                DungeonEnemyRole role, float sizeMultiplier, int hpMultiplier)
            {
                Definition = definition;
                Offset = offset;
                Level = level;
                Role = role;
                SizeMultiplier = sizeMultiplier;
                HpMultiplier = hpMultiplier;
            }
        }

        private readonly Dictionary<DungeonRoom, List<PlannedEnemy>> pendingRooms =
            new Dictionary<DungeonRoom, List<PlannedEnemy>>();

        // Receives only generated normal-enemy defeats, never field enemies.
        public event Action<MonsterSO, Vector3> NormalEnemyDefeated;

        public event Action DangerRoomCleared;
        public event Action DangerRoomSpawned;

        public int RemainingEnemies => liveEnemies.Count;
        public bool FinalBossDefeated => finalBossReported;

        private void OnEnable()
        {
            generator = GetComponent<DungeonMapGenerator>() ??
                FindFirstObjectByType<DungeonMapGenerator>();
            dungeon = GetComponent<DungeonManager>() ??
                FindFirstObjectByType<DungeonManager>();

            if (generator != null)
            {
                generator.DungeonMapReady += HandleMapReady;
                generator.RoomEntered += SpawnRoom;
            }
            if (dungeon != null)
                dungeon.DungeonEnded += ClearTrackedEnemies;
        }

        private void OnDisable()
        {
            if (generator != null)
            {
                generator.DungeonMapReady -= HandleMapReady;
                generator.RoomEntered -= SpawnRoom;
            }
            if (dungeon != null)
                dungeon.DungeonEnded -= ClearTrackedEnemies;
            ClearTrackedEnemies();
        }

        private void HandleMapReady(DungeonLayout layout)
        {
            ClearTrackedEnemies();
            finalBossReported = false;

            if (layout == null || layout.EntranceRoom == null ||
                layout.BossRoom == null || generator == null)
                return;

            MapSO map = generator.SourceMap;
            if (map == null)
            {
                Debug.LogWarning("[DungeonEnemySpawner] MapSOが見つからないため、" +
                    "敵を生成できません。TilemapMapRoot.MapDefinitionを確認してください。", this);
                return;
            }

            var pool = new List<MonsterSO>();
            if (map.normalMonsters != null)
                for (int i = 0; i < map.normalMonsters.Count; i++)
                    if (map.normalMonsters[i] != null)
                        pool.Add(map.normalMonsters[i]);

            if (pool.Count == 0 && map.monsters != null)
                for (int i = 0; i < map.monsters.Count; i++)
                    if (map.monsters[i] != null &&
                        map.monsters[i] != map.bossMonster)
                        pool.Add(map.monsters[i]);

            int requestCount = dungeon != null &&
                dungeon.CurrentSettings != null
                ? dungeon.CurrentSettings.sideBossCount : 0;

            // Select deeper rooms for mid bosses, excluding the safe
            // entrance and final boss room. Never place two bosses together.
            var candidates = new List<DungeonRoom>();
            foreach (DungeonRoom room in layout.Rooms)
                if (room != layout.EntranceRoom &&
                    room != layout.BossRoom && room != layout.DangerRoom)
                    candidates.Add(room);
            candidates.Sort((a, b) =>
            {
                int result = b.DistanceFromEntrance.CompareTo(
                    a.DistanceFromEntrance);
                return result != 0 ? result : a.Index.CompareTo(b.Index);
            });

            int midCount = Mathf.Clamp(requestCount, 0, candidates.Count);
            var midBossRoomIds = new HashSet<int>();
            for (int i = 0; i < midCount; i++)
            {
                DungeonRoom room = candidates[i];
                midBossRoomIds.Add(room.Index);
                generator.TintBossRoom(room, false);
            }

            generator.TintBossRoom(layout.BossRoom, true);

            int seed = dungeon != null &&
                dungeon.CurrentSettings != null
                ? dungeon.CurrentSettings.seed : 1;
            var random = new System.Random(unchecked(seed ^ 0x41D92B));
            int normalTotal = 0;
            int midTotal = 0;
            int finalTotal = 0;
            int dangerTotal = 0;
            int baseLevel = Mathf.Max(1, map.normalMonsterLevel);
            int normalLevel = ScaleLevel(baseLevel, NormalLevelMultiplier, NormalMinimumLevelGain);
            int midBossLevel = ScaleLevel(baseLevel, 1.05m, 5);
            int finalBossLevel = ScaleLevel(baseLevel, 1.2m, 15);

            foreach (DungeonRoom room in layout.Rooms)
            {
                if (room == layout.EntranceRoom) continue;

                if (room == layout.BossRoom)
                {
                    MonsterSO boss = map.bossMonster ??
                        (pool.Count > 0 ? pool[pool.Count - 1] : null);
                    Plan(room, boss, Vector2Int.zero, finalBossLevel,
                        DungeonEnemyRole.FinalBoss, finalBossSizeMultiplier, finalBossHpMultiplier);
                    finalTotal++;
                }
                else if (midBossRoomIds.Contains(room.Index))
                {
                    MonsterSO mid = pool.Count > 0
                        ? pool[random.Next(pool.Count)] : map.bossMonster;
                    Plan(room, mid, Vector2Int.zero, midBossLevel,
                        DungeonEnemyRole.MidBoss, midBossSizeMultiplier, midBossHpMultiplier);
                    midTotal++;
                }
                else if (pool.Count > 0)
                {
                    bool danger = room == layout.DangerRoom;
                    var roomPool = danger ? pool.FindAll(monster => monster.enemyPrefab != null &&
                        monster.enemyPrefab.GetComponent<EnemyHealth>() != null) : pool;
                    if (roomPool.Count == 0) continue;
                    int minimum = Mathf.Max(0, minMonstersPerRoom);
                    int maximum = Mathf.Max(minimum, maxMonstersPerRoom);
                    int baseCount = random.Next(minimum, maximum + 1);
                    int boostLevel = dungeon != null
                        ? dungeon.GetAppliedDungeonUpgradeLevel(
                            DungeonUpgradeType.NormalEnemyCount) : 0;
                    // Each level adds +10%. Stochastic rounding avoids
                    // turning 5 -> 6 at Lv1 on every single room.
                    double scaled = baseCount * (1d + 0.1d * boostLevel);
                    int count = (int)Math.Floor(scaled);
                    if (random.NextDouble() < scaled - count)
                        count++;

                    if (danger) count *= 2;
                    int level = danger
                        ? ScaleLevel(3L * baseLevel, NormalLevelMultiplier, NormalMinimumLevelGain)
                        : normalLevel;
                    DungeonEnemyRole role = danger ? DungeonEnemyRole.Danger : DungeonEnemyRole.Normal;

                    // Sample without replacement so a crowded room still
                    // reaches its requested count whenever it fits.
                    int size = danger ? generator.RoomSize : Mathf.Max(3, generator.RoomSize - 3);
                    int half = size / 2;
                    var offsets = new List<Vector2Int>(size * size);
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                            offsets.Add(new Vector2Int(x - half, y - half));

                    for (int i = 0; i < count && i < offsets.Count; i++)
                    {
                        int index = random.Next(i, offsets.Count);
                        (offsets[i], offsets[index]) = (offsets[index], offsets[i]);
                        MonsterSO chosen = roomPool[random.Next(roomPool.Count)];
                        Plan(room, chosen, offsets[i], level, role, 1f, 1);
                        if (danger) dangerTotal++;
                        else normalTotal++;
                    }
                }
            }

            if (logSpawnSummary)
                Debug.Log("[DungeonEnemySpawner] " + map.mapId +
                    " 出現予定: 雑魚 " + normalTotal + " / 中ボス " + midTotal +
                    " / 最終ボス " + finalTotal +
                    " / 危険ルート " + dangerTotal, this);
        }

        private static int ScaleLevel(long baseLevel, decimal multiplier, int minimumGain)
        {
            decimal rounded = Math.Round(baseLevel * multiplier, MidpointRounding.AwayFromZero);
            decimal level = Math.Max(rounded, baseLevel + minimumGain);
            return (int)Math.Min(int.MaxValue, level);
        }

        private void Plan(DungeonRoom room, MonsterSO definition,
            Vector2Int offset, int level, DungeonEnemyRole role,
            float sizeMultiplier, int hpMultiplier)
        {
            if (!pendingRooms.TryGetValue(room, out var plans))
                pendingRooms[room] = plans = new List<PlannedEnemy>();
            plans.Add(new PlannedEnemy(definition, offset, level, role, sizeMultiplier, hpMultiplier));
        }

        private void SpawnRoom(DungeonRoom room)
        {
            if (room == null || dungeon == null || !dungeon.IsDungeonActive ||
                !pendingRooms.TryGetValue(room, out var plans)) return;

            // Consume before invoking any prefab callbacks. Leaving and
            // reentering cannot recreate either live or defeated enemies.
            pendingRooms.Remove(room);
            int dangerCount = 0;
            foreach (PlannedEnemy plan in plans)
            {
                if (!dungeon.IsDungeonActive) return;
                if (Spawn(plan.Definition, room, plan.Offset, plan.Level,
                    plan.Role, plan.SizeMultiplier, plan.HpMultiplier) &&
                    plan.Role == DungeonEnemyRole.Danger)
                    dangerCount++;
            }

            if (dangerCount > 0)
            {
                remainingDangerEnemies = dangerCount;
                DangerRoomSpawned?.Invoke();
            }
        }

        private bool Spawn(MonsterSO definition, DungeonRoom room,
            Vector2Int cellOffset, int level, DungeonEnemyRole role,
            float sizeMultiplier, int hpMultiplier)
        {
            if (definition == null || definition.enemyPrefab == null)
            {
                Debug.LogWarning(
                    "[DungeonEnemySpawner] 敵Prefabがありません: " +
                    (definition != null ? definition.monsterId : "(null)"), this);
                return false;
            }

            Vector3 position = generator.GetRoomCellWorldPosition(
                room, cellOffset);
            // Spawn into world space first: retaining world scale is
            // important because the generated Grid is scaled like the field.
            GameObject enemy = Instantiate(
                definition.enemyPrefab, position, Quaternion.identity);
            if (generator.RuntimeRoot != null)
                enemy.transform.SetParent(generator.RuntimeRoot, true);

            MonsterRuntimeSetup setup =
                enemy.GetComponent<MonsterRuntimeSetup>();
            if (setup == null)
                setup = enemy.AddComponent<MonsterRuntimeSetup>();
            setup.Initialize(definition, level);

            enemy.transform.localScale *= Mathf.Max(1f, sizeMultiplier);

            EnemyHealth health = enemy.GetComponent<EnemyHealth>();
            if (health == null)
            {
                Debug.LogError("[DungeonEnemySpawner] EnemyHealthがありません: " +
                    definition.monsterId, enemy);
                Destroy(enemy);
                return false;
            }

            health.DungeonRole = role;
            health.IsBoss = role == DungeonEnemyRole.MidBoss || role == DungeonEnemyRole.FinalBoss;
            health.RefreshOriginalScale();

            if (hpMultiplier > 1)
                health.SetStats(
                    LongMath.SaturatingMultiply(health.MaxHp,
                        (long)hpMultiplier),
                    health.MaxMp, health.Defense, health.MagicDefense, true);

            EnemyWanderAI wander = enemy.GetComponent<EnemyWanderAI>();
            if (wander != null)
                wander.SetHome(position);

            if (role == DungeonEnemyRole.MidBoss || role == DungeonEnemyRole.FinalBoss)
            {
                enemy.name = (role == DungeonEnemyRole.MidBoss ? "MidBoss_" : "FinalBoss_") +
                    definition.monsterId;
                EnemyCombatAI combat = enemy.GetComponent<EnemyCombatAI>();
                if (combat != null) combat.IgnoreMonsterLure = true;
            }

            health.Died += HandleEnemyDied;
            liveEnemies[health] = role;
            return true;
        }

        private void HandleEnemyDied(EnemyHealth enemy)
        {
            if (enemy == null || !liveEnemies.TryGetValue(enemy,
                out DungeonEnemyRole role))
                return;

            enemy.Died -= HandleEnemyDied;
            liveEnemies.Remove(enemy);

            if (dungeon == null || !dungeon.IsDungeonActive)
                return;

            if (role == DungeonEnemyRole.Normal || role == DungeonEnemyRole.Danger)
            {
                MonsterRuntimeSetup setup =
                    enemy.GetComponent<MonsterRuntimeSetup>();
                if (setup != null && setup.Definition != null)
                    NormalEnemyDefeated?.Invoke(
                        setup.Definition, enemy.transform.position);
                if (role == DungeonEnemyRole.Danger && --remainingDangerEnemies == 0)
                    DangerRoomCleared?.Invoke();
            }
            else if (role == DungeonEnemyRole.MidBoss)
                dungeon.RegisterSideBossDefeated();
            else if (role == DungeonEnemyRole.FinalBoss && !finalBossReported)
            {
                finalBossReported = true;
                dungeon.NotifyFinalBossDefeated(enemy.transform.position);
            }
        }

        private void ClearTrackedEnemies()
        {
            foreach (EnemyHealth enemy in liveEnemies.Keys)
                if (enemy != null)
                    enemy.Died -= HandleEnemyDied;
            liveEnemies.Clear();
            remainingDangerEnemies = 0;
            pendingRooms.Clear();
            finalBossReported = false;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            minMonstersPerRoom = Mathf.Max(0, minMonstersPerRoom);
            maxMonstersPerRoom = Mathf.Max(
                minMonstersPerRoom, maxMonstersPerRoom);
            midBossSizeMultiplier = Mathf.Max(1f, midBossSizeMultiplier);
            finalBossSizeMultiplier = Mathf.Max(1f, finalBossSizeMultiplier);
            midBossHpMultiplier = Mathf.Max(1, midBossHpMultiplier);
            finalBossHpMultiplier = Mathf.Max(1, finalBossHpMultiplier);
        }
#endif
    }
}
