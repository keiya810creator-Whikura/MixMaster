using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed class RegionDeliveryManager : MonoBehaviour
    {
        private readonly long[] delivered = new long[RegionDeliveryRules.RegionCount + 1];
        private readonly Dictionary<(int region, string equipmentId), EquipmentRecord> equipmentCollection =
            new Dictionary<(int region, string equipmentId), EquipmentRecord>();
        private int raidWins;
        private bool submitting;

        internal static RegionDeliveryManager Instance { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        internal static bool Has(DeliveryBonus bonus) =>
            Instance != null && Instance.GetDelivered((int)bonus) == RegionDeliveryRules.Target;

        internal static decimal Amount(DeliveryBonus bonus) =>
            Has(bonus) ? RegionDeliveryRules.Amount(bonus) : 0m;

        internal static float PercentFraction(DeliveryBonus bonus) =>
            Has(bonus) ? (float)(RegionDeliveryRules.Amount(bonus) / 100m) : 0f;

        internal static long Add(long amount, DeliveryBonus bonus) =>
            RegionDeliveryRules.AddToPositive(amount, (long)Amount(bonus));

        internal static long Scale(long amount, DeliveryBonus bonus) =>
            RegionDeliveryRules.RoundPercent(amount, Amount(bonus));

        internal static long Cost(long amount, DeliveryBonus bonus) =>
            Has(bonus) ? RegionDeliveryRules.Discount(amount, -RegionDeliveryRules.Amount(bonus)) : amount;

        internal static long MaterialDropAmount(long amount, DungeonEnemyRole role, bool field)
        {
            if (role == DungeonEnemyRole.Normal)
                return Add(amount, DeliveryBonus.DungeonEnemyMaterial);
            if (role == DungeonEnemyRole.None && field)
                return Add(amount, DeliveryBonus.FieldMaterial);
            return amount;
        }

        internal static long PlayerDamage(long damage, DungeonEnemyRole role, bool weakness, bool skill)
        {
            decimal bonus = 0m;
            if (weakness) bonus += Amount(DeliveryBonus.WeaknessDamage);
            if (role == DungeonEnemyRole.MidBoss || role == DungeonEnemyRole.FinalBoss)
                bonus += Amount(DeliveryBonus.DungeonBossDamage);
            if (skill) bonus += Amount(DeliveryBonus.PlayerSkillDamage);
            return RegionDeliveryRules.RoundPercent(damage, bonus);
        }

        internal static long Guard(long damage, DungeonEnemyRole role)
        {
            switch (role)
            {
                case DungeonEnemyRole.MidBoss:
                case DungeonEnemyRole.FinalBoss:
                    return Scale(damage, DeliveryBonus.DungeonBossGuard);
                case DungeonEnemyRole.Danger:
                    return Scale(damage, DeliveryBonus.DangerGuard);
                default:
                    return damage;
            }
        }

        internal static bool IsField =>
            GameManager.Instance != null && GameManager.Instance.CurrentMode == GameMode.Exploration;

        internal long GetDelivered(int region) =>
            RegionDeliveryRules.IsRegion(region) ? delivered[region] : 0L;

        internal static MapSO GetRegion(int region)
        {
            if (!RegionDeliveryRules.IsRegion(region)) return null;
            MapSO map = MapCatalogSO.Load()?.GetMap(RegionDeliveryRules.MapId(region));
            return map != null && !map.isTown ? map : null;
        }

        internal static List<MaterialSO> GetEligibleMaterials(MapSO map)
        {
            var materials = new List<MaterialSO>();
            if (map == null || map.isTown) return materials;

            var ids = new HashSet<string>(StringComparer.Ordinal);
            void AddMaterial(MaterialSO material)
            {
                if (material != null && !string.IsNullOrWhiteSpace(material.materialId) &&
                    ids.Add(material.materialId))
                    materials.Add(material);
            }

            if (map.normalMonsters != null)
                foreach (MonsterSO monster in map.normalMonsters)
                    if (monster != null) AddMaterial(monster.uniqueMaterial);
            if (map.monsters != null)
                foreach (MonsterSO monster in map.monsters)
                    if (monster != null) AddMaterial(monster.uniqueMaterial);
            if (map.bossMonster != null) AddMaterial(map.bossMonster.uniqueMaterial);
            AddMaterial(map.dungeonMaterial);
            return materials;
        }

        internal bool TrySubmit(int region, IReadOnlyDictionary<string, long> amounts, out string error)
        {
            error = "納品できませんでした。投入数と所持数を確認してください。";
            if (submitting || amounts == null || !RegionDeliveryRules.IsRegion(region)) return false;
            var inventory = GetComponent<MaterialInventoryManager>();
            var save = GetComponent<SaveManager>();
            if (inventory == null || save == null || !save.IsInitialized) return false;

            var eligible = new HashSet<string>(StringComparer.Ordinal);
            foreach (MaterialSO material in GetEligibleMaterials(GetRegion(region)))
                eligible.Add(material.materialId);

            var costs = new Dictionary<string, long>(amounts, StringComparer.Ordinal);
            long before = delivered[region];
            if (!RegionDeliveryRules.TryValidate(costs, eligible,
                RegionDeliveryRules.Target - before, out long total))
                return false;

            submitting = true;
            try
            {
                if (!inventory.TryConsumeAmounts(costs)) return false;
                delivered[region] = before + total;
                if (!save.SaveGame())
                {
                    delivered[region] = before;
                    inventory.RestoreConsumedAmounts(costs);
                    error = "保存できなかったため、素材を所持欄に戻しました。";
                    return false;
                }

                error = string.Empty;
                try
                {
                    if (delivered[region] == RegionDeliveryRules.Target)
                        RefreshStats((DeliveryBonus)region);
                    inventory.NotifyConsumedAmounts(costs);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, this);
                }
                return true;
            }
            finally
            {
                submitting = false;
            }
        }

        internal int EquipmentCollectionCount => equipmentCollection.Count;
        internal static double EquipmentMaterialRateBonus =>
            EquipmentDeliveryRules.MaterialRateBonus(Instance != null ? Instance.EquipmentCollectionCount : 0);

        internal static List<EquipmentSO> GetEligibleEquipment(MapSO map)
        {
            var result = new List<EquipmentSO>(EquipmentDeliveryRules.SlotsPerDungeon);
            if (map == null || map.isTown || map.dungeonEquipment == null) return result;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (EquipmentSO item in map.dungeonEquipment)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.equipmentId) || !seen.Add(item.equipmentId))
                    continue;
                result.Add(item);
                if (result.Count == EquipmentDeliveryRules.SlotsPerDungeon) break;
            }
            return result;
        }

        internal EquipmentRecord GetDeliveredEquipment(int region, string equipmentId) =>
            equipmentCollection.TryGetValue((region, equipmentId), out EquipmentRecord item) ? item : null;

        internal bool TrySubmitEquipment(int region, string equipmentId, string uniqueId, out string error)
        {
            error = "納品対象のゴッドレア装備を確認してください。";
            if (submitting || !RegionDeliveryRules.IsRegion(region) || string.IsNullOrEmpty(equipmentId) ||
                !GetEligibleEquipment(GetRegion(region)).Exists(item => item.equipmentId == equipmentId)) return false;
            var inventory = GetComponent<EquipmentManager>();
            var save = GetComponent<SaveManager>();
            if (inventory == null || save == null || !save.IsInitialized) return false;
            EquipmentRecord candidate = inventory.FindEquipment(uniqueId);
            if (candidate == null || candidate.equipmentId != equipmentId || !inventory.CanDeliverEquipment(candidate))
                return false;

            foreach (EquipmentRecord collected in equipmentCollection.Values)
                if (collected.uniqueId == candidate.uniqueId) return false;

            var key = (region, equipmentId);
            equipmentCollection.TryGetValue(key, out EquipmentRecord previous);
            submitting = true;
            try
            {
                bool Persist()
                {
                    equipmentCollection[key] = candidate;
                    bool saved = false;
                    try { return saved = save.SaveGame(); }
                    finally
                    {
                        if (!saved)
                        {
                            if (previous == null) equipmentCollection.Remove(key);
                            else equipmentCollection[key] = previous;
                        }
                    }
                }
                if (!inventory.TryTransferEquipmentDelivery(candidate, previous, Persist))
                {
                    error = "納品を保存できませんでした。装備は元の状態です。";
                    return false;
                }
                error = string.Empty;
                return true;
            }
            finally { submitting = false; }
        }

        private void RefreshStats(DeliveryBonus bonus)
        {
            if (bonus >= DeliveryBonus.PlayerHp && bonus <= DeliveryBonus.PlayerMagicDefense)
                GetComponent<PlayerManager>()?.RecalculateEquipmentStats();
            if (bonus == DeliveryBonus.PartyHp || bonus == DeliveryBonus.PartyMp)
                GetComponent<MixMaster.Monsters.PartyFieldSpawner>()?.HandleEquipmentChanged();
        }

        internal long ApplyRaidVictoryBonus(long medals)
        {
            if (!Has(DeliveryBonus.RaidMedal)) return medals;
            raidWins++;
            if (raidWins < RegionDeliveryRules.RaidWinsPerBonus) return medals;
            raidWins = 0;
            return LongMath.SaturatingAdd(medals, (long)RegionDeliveryRules.Amount(DeliveryBonus.RaidMedal));
        }

        internal void Capture(GameSaveData data)
        {
            data.regionDeliveries.Clear();
            for (int region = 1; region <= RegionDeliveryRules.RegionCount; region++)
                if (delivered[region] > 0)
                    data.regionDeliveries.Add(new RegionDeliveryRecord
                    {
                        region = region,
                        delivered = delivered[region]
                    });
            data.deliveryRaidWins = raidWins;
            data.equipmentDeliveries.Clear();
            foreach (var entry in equipmentCollection)
                data.equipmentDeliveries.Add(new EquipmentDeliveryRecord { region = entry.Key.region, item = entry.Value });
        }

        internal void Restore(GameSaveData data)
        {
            Array.Clear(delivered, 0, delivered.Length);
            if (data.regionDeliveries != null)
                foreach (RegionDeliveryRecord entry in data.regionDeliveries)
                {
                    if (entry == null || !RegionDeliveryRules.IsRegion(entry.region)) continue;
                    delivered[entry.region] = Math.Max(delivered[entry.region],
                        RegionDeliveryRules.NormalizeDelivered(entry.delivered));
                }

            equipmentCollection.Clear();
            if (data.equipmentDeliveries != null)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                if (data.equipment != null)
                    foreach (EquipmentRecord inventoryItem in data.equipment)
                        if (!string.IsNullOrWhiteSpace(inventoryItem?.uniqueId)) seen.Add(inventoryItem.uniqueId);
                foreach (EquipmentDeliveryRecord entry in data.equipmentDeliveries)
                {
                    var item = entry?.item;
                    if (item == null || !RegionDeliveryRules.IsRegion(entry.region) ||
                        string.IsNullOrWhiteSpace(item.uniqueId) || string.IsNullOrWhiteSpace(item.equipmentId)) continue;
                    EquipmentEnhancement.Normalize(item);
                    if (EquipmentEnhancement.Level(item) < EquipmentManager.MaxEnhancedEquipmentLevel) continue;
                    var key = (entry.region, item.equipmentId);
                    if (!equipmentCollection.ContainsKey(key) && seen.Add(item.uniqueId))
                        equipmentCollection.Add(key, item);
                }
            }

            raidWins = Has(DeliveryBonus.RaidMedal)
                ? Math.Max(0, Math.Min(RegionDeliveryRules.RaidWinsPerBonus - 1, data.deliveryRaidWins)) : 0;
        }
    }
}
