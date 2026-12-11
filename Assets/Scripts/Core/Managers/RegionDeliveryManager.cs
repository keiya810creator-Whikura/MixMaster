using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed class RegionDeliveryManager : MonoBehaviour
    {
        private readonly long[] delivered = new long[RegionDeliveryRules.RegionCount + 1];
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

            raidWins = Has(DeliveryBonus.RaidMedal)
                ? Math.Max(0, Math.Min(RegionDeliveryRules.RaidWinsPerBonus - 1, data.deliveryRaidWins)) : 0;
        }
    }
}
