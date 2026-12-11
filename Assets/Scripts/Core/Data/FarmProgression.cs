using System;

namespace MixMaster.Core
{
    internal static class FarmProgression
    {
        internal const int DefaultRaidMedalsPerTier = 5;

        // Each upgrade costs this many Lv10 raid wins at the base reward.
        // The costs sum to 1,000 wins from Lv1 to Lv7.
        private static readonly (int ExperiencePercent, int WinsForUpgrade)[] Levels =
        {
            (10, 2),
            (15, 13),
            (20, 55),
            (25, 130),
            (30, 300),
            (40, 500),
            (50, 0)
        };

        internal static int MaxLevel => Levels.Length;

        internal static int ExperiencePercent(int level) =>
            Levels[level - 1].ExperiencePercent;

        internal static long UpgradeCost(int level, int maxTierReward) =>
            (long)Levels[level - 1].WinsForUpgrade * maxTierReward;

        internal static int RaidReward(int tier, int medalsPerTier) =>
            (int)Math.Min(int.MaxValue, (long)Math.Max(1, medalsPerTier) * (tier + 1L));
    }
}
