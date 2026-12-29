using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed class AltarManager : MonoBehaviour
    {
        private bool upgradingDungeon;
        private bool upgradingMonster;
        private readonly List<AltarProgressRecord> monsterRecords =
            new List<AltarProgressRecord>();

        private readonly List<MapAltarProgressRecord> mapRecords =
            new List<MapAltarProgressRecord>();

        public IReadOnlyList<AltarProgressRecord> Records => monsterRecords;
        public IReadOnlyList<AltarProgressRecord> MonsterRecords => monsterRecords;
        public IReadOnlyList<MapAltarProgressRecord> MapRecords => mapRecords;

        public event Action<AltarProgressRecord> AltarProgressChanged;
        public event Action<MapAltarProgressRecord> MapAltarProgressChanged;

        public void RestoreAltars(
            IReadOnlyList<AltarProgressRecord> savedMonsters,
            IReadOnlyList<MapAltarProgressRecord> savedMaps)
        {
            monsterRecords.Clear();
            mapRecords.Clear();

            if (savedMonsters != null)
            {
                for (int i = 0; i < savedMonsters.Count; i++)
                {
                    AltarProgressRecord record = savedMonsters[i];
                    if (record == null)
                        continue;

                    record.spawnEfficiencyLevel = Mathf.Clamp(
                        record.spawnEfficiencyLevel, 0,
                        AltarBalance.SpawnEfficiencyMaxLevel);
                    record.dropRateLevel = Mathf.Clamp(
                        record.dropRateLevel, 0,
                        AltarBalance.MonsterDropRateMaxLevel);
                    record.postMaxRespawnDelayScale =
                        Mathf.Clamp01(record.postMaxRespawnDelayScale);
                    record.postMaxMonsterDropRateScale =
                        Mathf.Clamp01(record.postMaxMonsterDropRateScale);
                    record.fieldRespawnSetting = FieldRespawnRules.Clamp(record.fieldRespawnSetting);

                    monsterRecords.Add(record);
                }
            }

            if (savedMaps != null)
            {
                for (int i = 0; i < savedMaps.Count; i++)
                {
                    MapAltarProgressRecord record = savedMaps[i];
                    if (record == null)
                        continue;

                    record.titledMonsterRateLevel =
                        Mathf.Clamp(record.titledMonsterRateLevel,
                            0, AltarBalance.TitleRateMaxLevel);
                    foreach (DungeonUpgradeType type in DungeonUpgradeBalance.All)
                    {
                        DungeonUpgradeBalance.SetLevel(record, type,
                            DungeonUpgradeBalance.Level(record, type));
                        if (record.dungeonAppliedLevelsConfigured)
                            DungeonUpgradeBalance.SetAppliedLevel(record, type,
                                DungeonUpgradeBalance.AppliedLevel(record, type));
                    }
                    mapRecords.Add(record);
                }
            }

            foreach (AltarProgressRecord record in monsterRecords)
                AltarProgressChanged?.Invoke(record);

            foreach (MapAltarProgressRecord record in mapRecords)
                MapAltarProgressChanged?.Invoke(record);
        }

        public AltarProgressRecord GetOrCreate(string mapId, string monsterId)
        {
            return GetOrCreateMonster(mapId, monsterId);
        }

        public AltarProgressRecord GetOrCreateMonster(string mapId, string monsterId)
        {
            mapId ??= string.Empty;
            monsterId ??= string.Empty;

            AltarProgressRecord record =
                monsterRecords.Find(x =>
                    x.mapId == mapId &&
                    x.monsterId == monsterId);

            if (record != null)
                return record;

            record = new AltarProgressRecord
            {
                mapId = mapId,
                monsterId = monsterId
            };

            monsterRecords.Add(record);
            return record;
        }

        public MapAltarProgressRecord GetOrCreateMap(string mapId)
        {
            mapId ??= string.Empty;

            MapAltarProgressRecord record =
                mapRecords.Find(x => x.mapId == mapId);

            if (record != null)
                return record;

            record = new MapAltarProgressRecord
            {
                mapId = mapId
            };

            mapRecords.Add(record);
            return record;
        }

#if UNITY_EDITOR
        internal void EditorMaxAllAltars(MapCatalogSO catalog)
        {
            if (catalog?.Maps == null) return;
            foreach (MapSO map in catalog.Maps)
            {
                if (map == null || map.isTown || string.IsNullOrWhiteSpace(map.mapId)) continue;
                var ids = new HashSet<string>(StringComparer.Ordinal);
                void Add(MonsterSO monster)
                {
                    if (monster == null || string.IsNullOrWhiteSpace(monster.monsterId) || !ids.Add(monster.monsterId)) return;
                    var record = GetOrCreateMonster(map.mapId, monster.monsterId);
                    record.spawnEfficiencyLevel = AltarBalance.SpawnEfficiencyMaxLevel;
                    record.dropRateLevel = AltarBalance.MonsterDropRateMaxLevel;
                    // Retain the existing post-MAX respawn toggle; do not force an unlimited spawn loop.
                    record.postMaxMonsterDropRateScale = 1f;
                    AltarProgressChanged?.Invoke(record);
                }
                if (map.normalMonsters != null) foreach (var monster in map.normalMonsters) Add(monster);
                if (map.monsters != null) foreach (var monster in map.monsters) Add(monster);
                Add(map.bossMonster);
                var mapRecord = GetOrCreateMap(map.mapId);
                mapRecord.titledMonsterRateLevel = AltarBalance.TitleRateMaxLevel;
                MapAltarProgressChanged?.Invoke(mapRecord);
            }
        }

        internal void EditorMaxAllDungeons(MapCatalogSO catalog)
        {
            if (catalog?.Maps == null) return;
            foreach (MapSO map in catalog.Maps)
            {
                if (map == null || map.isTown || string.IsNullOrWhiteSpace(map.mapId) || map.dungeonMaterial == null) continue;
                var record = GetOrCreateMap(map.mapId);
                foreach (DungeonUpgradeType type in DungeonUpgradeBalance.All)
                    DungeonUpgradeBalance.SetLevel(record, type, DungeonUpgradeBalance.MaxLevel(type));
                foreach (DungeonUpgradeType type in DungeonUpgradeBalance.All)
                    DungeonUpgradeBalance.SetAppliedLevel(record, type, DungeonUpgradeBalance.MaxLevel(type));
                MapAltarProgressChanged?.Invoke(record);
            }
        }
#endif

        public void DonateMaterial(
            string mapId,
            string monsterId,
            long amount)
        {
            if (amount <= 0L)
                return;

            AltarProgressRecord record =
                GetOrCreateMonster(mapId, monsterId);

            record.donatedMaterial =
                LongMath.SaturatingAdd(
                    record.donatedMaterial,
                    amount);

            AltarProgressChanged?.Invoke(record);
        }

        // Single taps and MAX share the original per-step prices and commit
        // materials, donation total and final level before notifying listeners.
        internal int TryUpgradeMonster(string mapId, MonsterSO monster, bool spawn,
            MaterialInventoryManager inventory, bool maximum)
        {
            if (upgradingMonster || monster == null || monster.uniqueMaterial == null ||
                inventory == null || string.IsNullOrWhiteSpace(mapId) ||
                string.IsNullOrWhiteSpace(monster.monsterId) ||
                string.IsNullOrWhiteSpace(monster.uniqueMaterial.materialId))
                return 0;
            var record = GetOrCreateMonster(mapId, monster.monsterId);
            int cap = spawn ? AltarBalance.SpawnEfficiencyMaxLevel : AltarBalance.MonsterDropRateMaxLevel;
            int level = Mathf.Clamp(spawn ? record.spawnEfficiencyLevel : record.dropRateLevel, 0, cap);
            Func<int, long> price = spawn ? AltarBalance.GetUpgradeCost : AltarBalance.GetRecruitmentUpgradeCost;
            var material = monster.uniqueMaterial;
            int count = UpgradeBatchBudget.AffordableLevels(level, cap, inventory.GetAmount(material),
                price, out long cost, maximum ? int.MaxValue : 1);
            if (count <= 0) return 0;

            var set = new[] { material };
            upgradingMonster = true;
            try
            {
                if (!inventory.TryConsumeSet(set, cost)) return 0;
                record.donatedMaterial = LongMath.SaturatingAdd(record.donatedMaterial, cost);
                if (spawn) record.spawnEfficiencyLevel = level + count;
                else record.dropRateLevel = level + count;
                inventory.NotifyConsumedSet(set, cost);
                AltarProgressChanged?.Invoke(record);
                return count;
            }
            finally { upgradingMonster = false; }
        }

        public void DonateDungeonMaterial(string mapId, long amount)
        {
            if (amount <= 0L)
                return;

            MapAltarProgressRecord record =
                GetOrCreateMap(mapId);

            record.donatedDungeonMaterial =
                LongMath.SaturatingAdd(
                    record.donatedDungeonMaterial,
                    amount);

            MapAltarProgressChanged?.Invoke(record);
        }

        public void SetSpawnEfficiencyLevel(
            string mapId,
            string monsterId,
            int level)
        {
            AltarProgressRecord record =
                GetOrCreateMonster(mapId, monsterId);

            record.spawnEfficiencyLevel =
                Mathf.Clamp(
                    level,
                    0,
                    AltarBalance.SpawnEfficiencyMaxLevel);

            AltarProgressChanged?.Invoke(record);
        }

        public void SetDropRateLevel(
            string mapId,
            string monsterId,
            int level)
        {
            AltarProgressRecord record =
                GetOrCreateMonster(mapId, monsterId);

            record.dropRateLevel =
                Mathf.Clamp(
                    level,
                    0,
                    AltarBalance.MonsterDropRateMaxLevel);

            AltarProgressChanged?.Invoke(record);
        }

        /// <summary>
        /// Title rate is map-wide because dungeon material affects
        /// every monster on that map.
        /// </summary>
        public void SetMapTitledMonsterRateLevel(
            string mapId,
            int level)
        {
            MapAltarProgressRecord record =
                GetOrCreateMap(mapId);

            record.titledMonsterRateLevel =
                Mathf.Clamp(level, 0, AltarBalance.TitleRateMaxLevel);

            MapAltarProgressChanged?.Invoke(record);
        }

        public float GetMapTitleRate(string mapId)
        {
            MapAltarProgressRecord record = GetOrCreateMap(mapId);
            return AltarBalance.GetMapTitleRate(record.titledMonsterRateLevel,
                EncyclopediaManager.Instance?.TitleRateBonus ?? 0f);
        }

        /// <summary>
        /// Atomically checks availability and consumes the map's dungeon
        /// material before advancing its level. Does not upgrade at MAX.
        /// </summary>
        public bool TryUpgradeMapTitleRate(
            string mapId, MaterialSO dungeonMaterial,
            MaterialInventoryManager inventory) =>
            TryUpgradeMapTitleRateBatch(mapId, dungeonMaterial, inventory, false) > 0;

        internal int TryUpgradeMapTitleRateBatch(string mapId, MaterialSO dungeonMaterial,
            MaterialInventoryManager inventory, bool maximum)
        {
            if (upgradingDungeon || string.IsNullOrWhiteSpace(mapId) ||
                dungeonMaterial == null || inventory == null ||
                string.IsNullOrWhiteSpace(dungeonMaterial.materialId))
                return 0;

            MapAltarProgressRecord record = GetOrCreateMap(mapId);
            int level = Mathf.Clamp(record.titledMonsterRateLevel, 0, AltarBalance.TitleRateMaxLevel);
            int count = UpgradeBatchBudget.AffordableLevels(level, AltarBalance.TitleRateMaxLevel,
                inventory.GetAmount(dungeonMaterial), AltarBalance.GetMapTitleUpgradeCost,
                out long cost, maximum ? int.MaxValue : 1);
            if (count <= 0) return 0;
            var set = new[] { dungeonMaterial };
            upgradingDungeon = true;
            try
            {
                if (!inventory.TryConsumeSet(set, cost)) return 0;
                record.donatedDungeonMaterial = LongMath.SaturatingAdd(record.donatedDungeonMaterial, cost);
                record.titledMonsterRateLevel = level + count;
                inventory.NotifyConsumedSet(set, cost);
                MapAltarProgressChanged?.Invoke(record);
                return count;
            }
            finally { upgradingDungeon = false; }
        }

        /// <summary>Spends the current map's dungeon material only.</summary>
        public bool TryUpgradeDungeon(string mapId,
            DungeonUpgradeType type, MaterialSO dungeonMaterial,
            MaterialInventoryManager inventory) =>
            TryUpgradeDungeonBatch(mapId, type, dungeonMaterial, inventory, false) > 0;

        internal int TryUpgradeDungeonBatch(string mapId,
            DungeonUpgradeType type, MaterialSO dungeonMaterial,
            MaterialInventoryManager inventory, bool maximum)
        {
            if (upgradingDungeon || string.IsNullOrWhiteSpace(mapId) ||
                dungeonMaterial == null || inventory == null ||
                string.IsNullOrWhiteSpace(dungeonMaterial.materialId) ||
                DungeonUpgradeBalance.MaxLevel(type) <= 0)
                return 0;

            MapAltarProgressRecord record = GetOrCreateMap(mapId);
            int level = DungeonUpgradeBalance.Level(record, type);
            int count = UpgradeBatchBudget.AffordableLevels(level, DungeonUpgradeBalance.MaxLevel(type),
                inventory.GetAmount(dungeonMaterial), n => DungeonUpgradeBalance.Cost(type, n),
                out long cost, maximum ? int.MaxValue : 1);
            if (count <= 0) return 0;

            var materialSet = new[] { dungeonMaterial };
            upgradingDungeon = true;
            try
            {
                if (!inventory.TryConsumeSet(materialSet, cost)) return 0;
                record.donatedDungeonMaterial = LongMath.SaturatingAdd(record.donatedDungeonMaterial, cost);
                int previouslyApplied = DungeonUpgradeBalance.AppliedLevel(record, type);
                DungeonUpgradeBalance.SetLevel(record, type, level + count);
                if (record.dungeonAppliedLevelsConfigured && previouslyApplied == level)
                    DungeonUpgradeBalance.SetAppliedLevel(record, type, level + count);
                inventory.NotifyConsumedSet(materialSet, cost);
                MapAltarProgressChanged?.Invoke(record);
                return count;
            }
            finally { upgradingDungeon = false; }
        }

        public int GetDungeonUpgradeLevel(string mapId,
            DungeonUpgradeType type)
        {
            return DungeonUpgradeBalance.Level(GetOrCreateMap(mapId), type);
        }

        public int GetDungeonAppliedLevel(string mapId,
            DungeonUpgradeType type)
        {
            return DungeonUpgradeBalance.AppliedLevel(
                GetOrCreateMap(mapId), type);
        }

        /// <summary>
        /// Changes only the applied Lv, not the purchased Lv or owned
        /// materials. All changes are saved via mapAltars in SaveManager.
        /// </summary>
        public bool SetDungeonAppliedLevel(string mapId,
            DungeonUpgradeType type, int targetLevel)
        {
            if (string.IsNullOrWhiteSpace(mapId) ||
                DungeonUpgradeBalance.MaxLevel(type) <= 0)
                return false;

            MapAltarProgressRecord record = GetOrCreateMap(mapId);
            int purchased = DungeonUpgradeBalance.Level(record, type);
            if (targetLevel < 0 || targetLevel > purchased)
                return false;
            if (DungeonUpgradeBalance.AppliedLevel(record, type) ==
                targetLevel)
                return false;

            DungeonUpgradeBalance.SetAppliedLevel(record, type,
                targetLevel);
            MapAltarProgressChanged?.Invoke(record);
            return true;
        }

        /// <summary>
        /// Compatibility wrapper for older call sites.
        /// monsterId is intentionally ignored by the new map-wide rule.
        /// </summary>
        public void SetTitledMonsterRateLevel(
            string mapId,
            string monsterId,
            int level)
        {
            SetMapTitledMonsterRateLevel(mapId, level);
        }

        public float GetMonsterBodyDropRate(
            string mapId,
            MonsterSO monster)
        {
            if (monster == null)
                return 0f;

            AltarProgressRecord record =
                GetOrCreateMonster(
                    mapId,
                    monster.monsterId);

            return AltarBalance.GetMonsterBodyDropRate(monster, record,
                EncyclopediaManager.Instance?.MonsterDropRateBonus ?? 0f);
        }

        /// <summary>Changes only the field respawn setting for this species and map.</summary>
        public bool SetFieldRespawnSetting(string mapId, string monsterId, int setting)
        {
            if (string.IsNullOrWhiteSpace(mapId) || string.IsNullOrWhiteSpace(monsterId)) return false;
            AltarProgressRecord record = GetOrCreateMonster(mapId, monsterId);
            setting = FieldRespawnRules.Clamp(setting);
            if (FieldRespawnRules.Setting(record) == setting) return false;
            record.fieldRespawnSettingConfigured = setting != FieldRespawnRules.Automatic;
            record.fieldRespawnSetting = setting;
            AltarProgressChanged?.Invoke(record);
            return true;
        }

        public void SetPostMaxRespawnControl(
            string mapId,
            string monsterId,
            bool enabled,
            float baseDelayScale)
        {
            AltarProgressRecord record =
                GetOrCreateMonster(mapId, monsterId);

            record.postMaxRespawnEnabled = enabled;
            record.postMaxRespawnDelayScale =
                Mathf.Clamp01(baseDelayScale);

            AltarProgressChanged?.Invoke(record);
        }

        public void SetPostMaxMonsterDropRateScale(
            string mapId,
            string monsterId,
            float scale)
        {
            AltarProgressRecord record =
                GetOrCreateMonster(mapId, monsterId);

            record.postMaxMonsterDropRateScale =
                Mathf.Clamp01(scale);

            AltarProgressChanged?.Invoke(record);
        }
    }
}
