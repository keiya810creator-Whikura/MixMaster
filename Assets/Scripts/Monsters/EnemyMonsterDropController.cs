using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using MixMaster.Combat;
using MixMaster.Core;
using MixMaster.World;

namespace MixMaster.Monsters
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyHealth))]
    public sealed class EnemyMonsterDropController : MonoBehaviour
    {
        [SerializeField] private MonsterSO monsterDefinition;

        private EnemyHealth health;
        private DropManager dropManager;
        private AltarManager altarManager;
        private MapManager mapManager;
        private static int titleCacheFrame = -1;
        private static int titleCacheScene;
        private static EnemySpawnPoint[] titleSpawnPoints;
        private static readonly Dictionary<MonsterSO, List<TitleSO>> frameTitlePools =
            new Dictionary<MonsterSO, List<TitleSO>>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetTitleCache()
        {
            titleCacheFrame = -1;
            titleSpawnPoints = null;
            frameTitlePools.Clear();
        }

        private void Awake()
        {
            health = GetComponent<EnemyHealth>();
        }

        private void OnEnable()
        {
            if (health == null)
                health = GetComponent<EnemyHealth>();

            if (health != null)
                health.Died += HandleDied;
        }

        private void OnDisable()
        {
            if (health != null)
                health.Died -= HandleDied;
        }

        public void Configure(MonsterSO definition)
        {
            monsterDefinition = definition;
        }

        private void HandleDied(EnemyHealth enemy)
        {
            // Runtime enemies award drops after recording their defeat, regardless of event subscription order.
            if (TryGetComponent<MonsterRuntimeSetup>(out var runtime) && runtime.isActiveAndEnabled)
                return;
            AwardMonster(false);
        }

        internal void AwardMonster(bool firstDefeat, MonsterIndividualValues guaranteedGiantIvs = null)
        {
            if (monsterDefinition == null)
                return;

            CacheManagers();

            string mapId = ResolveCurrentMapId();
            bool guaranteed = guaranteedGiantIvs != null ||
                (firstDefeat && GameManager.Instance?.CurrentMode == GameMode.Exploration &&
                 string.Equals(mapId, "MAP_001", StringComparison.OrdinalIgnoreCase));

            if (!guaranteed)
            {
                float bodyDropRate = altarManager != null
                    ? altarManager.GetMonsterBodyDropRate(mapId, monsterDefinition)
                    : AltarBalance.GetMonsterBodyDropRate(monsterDefinition, null,
                        EncyclopediaManager.Instance?.MonsterDropRateBonus ?? 0f);
                if (dropManager == null || !dropManager.RollMonsterBodyDrop(bodyDropRate)) return;
            }

            MonsterIndividualValues ivs =
                guaranteedGiantIvs ?? MonsterDropRoller.RollIndividualValues();

            List<TitleSO> titlePool =
                BuildCurrentMapTitlePool(
                    monsterDefinition);

            // The altar's map-wide dungeon material upgrade affects
            // the title chance of every monster caught on this map.
            float titleChance = altarManager != null
                ? altarManager.GetMapTitleRate(mapId)
                : AltarBalance.GetMapTitleRate(0, EncyclopediaManager.Instance?.TitleRateBonus ?? 0f);
            TitleSO title =
                MonsterDropRoller.RollTitle(titlePool, titleChance);
            int extra=(int)System.Math.Min(1000,SkillProgressionManager.PartyBonus(SkillPassiveType.TitleRolls));
            // Additional chances apply only until a title is acquired; existing title is preserved.
            for(int i=0;i<extra&&title==null;i++)title=MonsterDropRoller.RollTitle(titlePool,titleChance);

            if (guaranteed)
            {
                var monsters = GameManager.Instance?.GetComponent<MonsterManager>() ??
                    FindFirstObjectByType<MonsterManager>();
                if (monsters != null)
                {
                    monsters.ObtainMonster(monsterDefinition.monsterId, ivs, title != null ? title.titleId : string.Empty,
                        bypassAutoSell: true);
                    return;
                }
            }

            MonsterDropRollData rollData =
                new MonsterDropRollData
                {
                    monster = monsterDefinition,
                    individualValues = ivs,
                    title = title,
                    bypassAutoSell = guaranteedGiantIvs != null
                };

            dropManager?.SpawnMonsterDrop(
                rollData,
                transform.position);
        }

        private void CacheManagers()
        {
            if (dropManager == null)
                dropManager = FindFirstObjectByType<DropManager>();

            if (altarManager == null)
                altarManager = FindFirstObjectByType<AltarManager>();

            if (mapManager == null)
                mapManager = FindFirstObjectByType<MapManager>();
        }

        private string ResolveCurrentMapId()
        {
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

        private static List<TitleSO> BuildCurrentMapTitlePool(
            MonsterSO currentMonster)
        {
            int scene = SceneManager.GetActiveScene().handle;
            if (titleCacheFrame != Time.frameCount || titleCacheScene != scene)
            {
                titleCacheFrame = Time.frameCount;
                titleCacheScene = scene;
                frameTitlePools.Clear();
                titleSpawnPoints = FindObjectsByType<EnemySpawnPoint>(FindObjectsSortMode.None);
            }
            if (currentMonster != null && frameTitlePools.TryGetValue(currentMonster, out var cached))
                return cached;
            List<TitleSO> result =
                new List<TitleSO>();

            HashSet<TitleSO> unique =
                new HashSet<TitleSO>();

            AddTitles(
                currentMonster,
                unique,
                result);

            EnemySpawnPoint[] spawnPoints = titleSpawnPoints;

            for (int i = 0; i < spawnPoints.Length; i++)
            {
                EnemySpawnPoint spawnPoint =
                    spawnPoints[i];

                MonsterSO monster =
                    spawnPoint != null
                        ? spawnPoint.MonsterDefinition
                        : null;

                AddTitles(
                    monster,
                    unique,
                    result);
            }

            if (currentMonster != null) frameTitlePools[currentMonster] = result;
            return result;
        }

        private static void AddTitles(
            MonsterSO monster,
            HashSet<TitleSO> unique,
            List<TitleSO> result)
        {
            if (monster == null ||
                monster.titlePool == null)
            {
                return;
            }

            for (int i = 0;
                 i < monster.titlePool.Count;
                 i++)
            {
                TitleSO title =
                    monster.titlePool[i];

                if (title != null &&
                    unique.Add(title))
                {
                    result.Add(title);
                }
            }
        }
    }
}
