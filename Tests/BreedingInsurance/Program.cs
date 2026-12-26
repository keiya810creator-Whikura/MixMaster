using System;
using MixMaster.Core;

internal static class Program
{
    private static int checks;
    private static void Equal<T>(T expected, T actual, string name)
    {
        if (!Equals(expected, actual))
            throw new Exception($"{name}: expected {expected}, got {actual}");
        checks++;
    }

    private static void Main()
    {
        Equal(1L, MonsterGoldRules.BaseDropGold("MON_001", 1), "first species");
        Equal(22021L, MonsterGoldRules.BaseDropGold("MON_361", 61), "late normal");
        Equal(140000L, MonsterGoldRules.BaseDropGold("MON_10000", 14), "special");
        Equal(340000L, MonsterGoldRules.BaseDropGold("MON_20000", 17), "super special");
        Equal(1800000L, MonsterGoldRules.BaseDropGold("MON_30000", 60), "raid");
        Equal(17L, MonsterGoldRules.BaseDropGold("17", 0), "stage clamp and bare ID");
        Equal(0L, MonsterGoldRules.BaseDropGold("MON_bad", 100), "invalid species");
        Equal(0L, MonsterGoldRules.BaseDropGold(null, 1), "missing species");
        Equal(0L, MonsterGoldRules.BaseDropGold("MON_000", 1), "zero ID");
        Equal(0L, MonsterGoldRules.BaseDropGold("MON_-1", 1), "negative ID");
        Equal(long.MaxValue, MonsterGoldRules.BaseDropGold("MON_9223372036854775807", 2), "reward saturation");
        Equal(300L, MonsterGoldRules.InsuranceFee(1, 2), "starter parents");
        Equal(1000000L, MonsterGoldRules.InsuranceFee(5000, 5000), "equal gold");
        Equal(48000000L, MonsterGoldRules.InsuranceFee(140000, 340000), "mixed tier");
        Equal(48000000L, MonsterGoldRules.InsuranceFee(340000, 140000), "order independent");
        Equal(0L, MonsterGoldRules.InsuranceFee(0, 5), "invalid parent");
        Equal(0L, MonsterGoldRules.InsuranceFee(5, -1), "negative parent");
        Equal(long.MaxValue, MonsterGoldRules.InsuranceFee(long.MaxValue, 1), "sum saturation");
        Equal(long.MaxValue, MonsterGoldRules.InsuranceFee(long.MaxValue / 100, 1), "fee saturation");
        Equal(true, MonsterGoldRules.InsuranceProtects(0f), "zero roll");
        Equal(true, MonsterGoldRules.InsuranceProtects(0.2999f), "below threshold");
        Equal(false, MonsterGoldRules.InsuranceProtects(0.3f), "threshold");
        Equal(false, MonsterGoldRules.InsuranceProtects(1f), "maximum roll");
        int wins = 0;
        for (int i = 0; i < 10000; i++)
            if (MonsterGoldRules.InsuranceProtects((i + 0.5f) / 10000f)) wins++;
        Equal(3000, wins, "exact 30 percent sampled");
        Console.WriteLine($"Passed {checks} breeding insurance checks.");
    }
}
