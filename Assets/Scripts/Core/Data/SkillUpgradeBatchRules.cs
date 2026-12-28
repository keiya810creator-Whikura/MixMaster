using System;

namespace MixMaster.Core
{
    /// <summary>Exact arithmetic for purchasing consecutive skill ranks with an int SP balance.</summary>
    public static class SkillUpgradeBatchRules
    {
        public const int ActiveMaximumRank = 200;
        public const int PassiveMaximumRank = 100;

        public static int MaximumRank(bool passive) => passive ? PassiveMaximumRank : ActiveMaximumRank;

        // Only refund real, still-accounted-for spent SP. Protected parents
        // may already have transferred their historical SP to a child.
        public static int RefundExcess(int available, int spent, long excess)
        {
            if (excess <= 0L || spent <= 0) return 0;
            return (int)Math.Min(excess, Math.Min((long)spent, int.MaxValue - (long)Math.Max(0, available)));
        }

        public static long TotalCost(int initialCost, int rank, int count)
        {
            if (count <= 0) return 0L;
            long n = count;
            long sumFactor = 2L * (Math.Max(1, initialCost) + (long)Math.Max(0, rank)) + n - 1L;
            // Divide first so intermediate multiplication stays within long.
            long a = (n & 1L) == 0L ? n / 2L : n;
            long b = (n & 1L) == 0L ? sumFactor : sumFactor / 2L;
            return a > long.MaxValue / b ? long.MaxValue : a * b;
        }

        // A request of int.MaxValue spends the maximum affordable amount, not
        // the entire balance indiscriminately. At most 31 binary search steps.
        public static int AffordableCount(int initialCost, int rank, int points, int requested, int maximumRank, out int cost)
        {
            cost = 0;
            rank = Math.Max(0, rank);
            if (points <= 0 || requested <= 0 || rank >= maximumRank) return 0;
            int low = 0;
            int high = Math.Min(Math.Min(requested, points), maximumRank - rank);
            while (low < high)
            {
                int candidate = low + (int)(((long)high - low + 1L) / 2L);
                if (TotalCost(initialCost, rank, candidate) <= points) low = candidate;
                else high = candidate - 1;
            }
            cost = (int)TotalCost(initialCost, rank, low);
            return low;
        }
    }
}
