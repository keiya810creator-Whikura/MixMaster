using System;

namespace MixMaster.Core
{
    // The caller supplies the original per-level (including discounted/rounded) price.
    // No multiplier approximation and no overflow when checking a cumulative budget.
    internal static class UpgradeBatchBudget
    {
        internal static int AffordableLevels(int level, int maximum, long owned,
            Func<int, long> costAtLevel, out long cost, int requested = int.MaxValue)
        {
            cost = 0L;
            if (owned < 0L || costAtLevel == null || requested <= 0 ||
                level < 0 || maximum <= level) return 0;
            int count = 0;
            int limit = Math.Min(maximum - level, requested);
            while (count < limit)
            {
                long next = costAtLevel(level + count);
                if (next <= 0L || next > owned - cost) break;
                cost += next;
                count++;
            }
            return count;
        }

        internal static int AffordableDualLevels(int level, int maximum, long budgetA, long budgetB,
            Func<int, (long A, long B)> prices, out long costA, out long costB)
        {
            costA = costB = 0L;
            if (level < 0 || maximum <= level || budgetA < 0L || budgetB < 0L || prices == null) return 0;
            int count = 0;
            for (int rank = level; rank < maximum; rank++)
            {
                var next = prices(rank);
                if (next.A <= 0L || next.B <= 0L || next.A > budgetA - costA ||
                    next.B > budgetB - costB) break;
                costA += next.A;
                costB += next.B;
                count++;
            }
            return count;
        }
    }
}
