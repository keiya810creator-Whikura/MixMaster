using System;
using System.Globalization;

namespace MixMaster.Core
{
    /// <summary>Unmodified species reward and per-attempt parent insurance.</summary>
    public static class MonsterGoldRules
    {
        public const int InsurancePercent = 30;
        public const long InsuranceMultiplier = 100L;

        public static long BaseDropGold(string monsterId, int appearanceStage)
        {
            string id = monsterId ?? string.Empty;
            int suffix = id.LastIndexOf('_');
            string number = suffix >= 0 ? id.Substring(suffix + 1) : id;
            return long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture,
                out long value) && value > 0L
                ? MultiplyPositive(value, Math.Max(1, appearanceStage)) : 0L;
        }

        public static long InsuranceFee(long baseGoldA, long baseGoldB)
        {
            if (baseGoldA <= 0L || baseGoldB <= 0L) return 0L;
            long sum = baseGoldA > long.MaxValue - baseGoldB
                ? long.MaxValue : baseGoldA + baseGoldB;
            return MultiplyPositive(sum, InsuranceMultiplier);
        }

        public static bool InsuranceProtects(float roll) => roll < InsurancePercent / 100f;

        private static long MultiplyPositive(long a, long b) =>
            a > long.MaxValue / b ? long.MaxValue : a * b;
    }
}
