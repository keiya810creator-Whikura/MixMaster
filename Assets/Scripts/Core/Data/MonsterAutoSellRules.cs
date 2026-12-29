using System;

namespace MixMaster.Core
{
    // Acquisition-only policy. Bypass and protected-record sale validation
    // remain in MonsterManager's existing ObtainMonster/TrySellMonster paths.
    internal static class MonsterAutoSellRules
    {
        internal const int MaximumTotal = 1100;
        internal static int ClampTotalThreshold(int threshold) => Math.Min(MaximumTotal, Math.Max(0, threshold));

        private static int ClampIv(int value) => Math.Min(100, Math.Max(0, value));

        internal static int Total(MonsterIndividualValues iv)
        {
            if (iv == null) return 0;
            return ClampIv(iv.hp) + ClampIv(iv.mp) + ClampIv(iv.attack) +
                ClampIv(iv.magic) + ClampIv(iv.defense) + ClampIv(iv.magicDefense) +
                ClampIv(iv.criticalRate) + ClampIv(iv.criticalMultiplier) +
                ClampIv(iv.moveSpeed) + ClampIv(iv.attackSpeed) + ClampIv(iv.attackRange);
        }

        internal static bool ShouldSell(bool priorityTarget, bool ordinaryEnabled, bool sellUntitled,
            bool hasTitle, MonsterIndividualValues iv, int ivThreshold, int requiredStats,
            bool totalEnabled, int totalThreshold)
        {
            if (priorityTarget) return true;
            if (!ordinaryEnabled) return false;
            if (sellUntitled && !hasTitle) return true;
            if (iv == null) return false; // Preserve unknown IV data.
            int count = 0;
            if (iv.hp >= ivThreshold) count++;
            if (iv.mp >= ivThreshold) count++;
            if (iv.attack >= ivThreshold) count++;
            if (iv.magic >= ivThreshold) count++;
            if (iv.defense >= ivThreshold) count++;
            if (iv.magicDefense >= ivThreshold) count++;
            if (iv.criticalRate >= ivThreshold) count++;
            if (iv.criticalMultiplier >= ivThreshold) count++;
            if (iv.moveSpeed >= ivThreshold) count++;
            if (iv.attackSpeed >= ivThreshold) count++;
            if (iv.attackRange >= ivThreshold) count++;
            // Additional OR: a record may pass the original retention rule
            // and still be sold by the opt-in inclusive total threshold.
            return count < requiredStats ||
                totalEnabled && Total(iv) <= ClampTotalThreshold(totalThreshold);
        }
    }
}
