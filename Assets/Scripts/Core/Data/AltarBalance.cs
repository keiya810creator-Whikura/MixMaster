using UnityEngine;

namespace MixMaster.Core
{
    public static class AltarBalance
    {
        public const int SpawnEfficiencyMaxLevel = 100;
        public const int MonsterDropRateMaxLevel = 100;
        public const float BaseMonsterBodyDropRate = 0.005f;
        public const float MaxMonsterBodyDropRate = 0.05f;

        public const long UpgradeCostPerLevel = 10L;

        // Map-wide chance that a captured monster receives a title.
        // Lv0 = 1%, Lv100 = 10%, interpolated linearly.
        public const int TitleRateMaxLevel = 100;
        public const float BaseTitleRate = 0.01f;
        public const float MaxTitleRate = 0.10f;

        public static float GetMapTitleRate(int level, float collectionBonus = 0f)
        {
            float progress = Mathf.Clamp(level, 0, TitleRateMaxLevel) /
                (float)TitleRateMaxLevel;
            float deliveryBonus = RegionDeliveryManager.Has(DeliveryBonus.RecruitTitleChance) ? 0.001f : 0f;
            return Mathf.Clamp01(Mathf.Lerp(BaseTitleRate, MaxTitleRate, progress) + collectionBonus + deliveryBonus);
        }

        /// <summary>
        /// Cost to raise from currentLevel to currentLevel + 1.
        /// Lv0 -> Lv1 = 10, Lv1 -> Lv2 = 20, ... Lv99 -> Lv100 = 1000.
        /// </summary>
        public static long GetUpgradeCost(int currentLevel)
        {
            int safeLevel =
                Mathf.Max(0, currentLevel);

            return (safeLevel + 1L) *
                   UpgradeCostPerLevel;
        }

        internal static long GetRecruitmentUpgradeCost(int currentLevel) =>
            RegionDeliveryManager.Cost(GetUpgradeCost(currentLevel), DeliveryBonus.RecruitAltarCost, 0.5m);

        internal static long GetMapTitleUpgradeCost(int currentLevel) =>
            RegionDeliveryManager.Cost(GetUpgradeCost(currentLevel), DeliveryBonus.DungeonUpgradeCost, 0.5m);

        public static float GetMonsterBodyDropRate(
            MonsterSO monster,
            AltarProgressRecord record,
            float collectionBonus = 0f)
        {
            if (monster == null)
                return 0f;

            int level = Mathf.Clamp(record?.dropRateLevel ?? 0, 0, MonsterDropRateMaxLevel);
            float progress = level / (float)MonsterDropRateMaxLevel;
            float rate = Mathf.Clamp01(
                Mathf.Lerp(BaseMonsterBodyDropRate, MaxMonsterBodyDropRate, progress) + collectionBonus);
            if (level == MonsterDropRateMaxLevel)
                rate *= Mathf.Clamp01(record.postMaxMonsterDropRateScale);
            if (rate > 0f && RegionDeliveryManager.IsField && RegionDeliveryManager.Has(DeliveryBonus.FieldRecruitChance))
                rate = Mathf.Clamp01(rate + 0.0002f);
            return rate;
        }
    }
}
