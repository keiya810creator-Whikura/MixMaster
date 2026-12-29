using System;
using MixMaster.Core;

internal static class Program
{
    private static int assertions;
    private static void Assert(bool value)
    {
        assertions++;
        if (!value) throw new Exception("Failed assertion " + assertions);
    }

    private static void Main()
    {
        // Existing altar and representative 1000-level dungeon costs,
        // stepped exactly as individual purchases including discount rounding.
        foreach (int cap in new[] { 1, 5, 20, 49, 50, 100, 1000 })
        foreach (int discount in new[] { 0, 7, 15, 49 })
        foreach (long owned in new[] { 0L, 1L, 9L, 10L, 30L, 100L, 999L, 12345L, 999999L, long.MaxValue })
        for (int level = 0; level <= cap; level++)
        {
            long Price(int rank) => Math.Max(1L, (10L * (rank + 1) * (100L - discount) + 99L) / 100L);
            int expected = 0;
            long left = owned;
            while (level + expected < cap && Price(level + expected) <= left)
                left -= Price(level + expected++);
            int actual = UpgradeBatchBudget.AffordableLevels(level, cap, owned, Price, out long spent);
            Assert(expected == actual);
            Assert(spent == owned - left);
            int single = UpgradeBatchBudget.AffordableLevels(level, cap, owned, Price, out long singleCost, 1);
            Assert(single == Math.Min(1, expected));
            Assert(singleCost == (single > 0 ? Price(level) : 0));
        }

        // Equipment's two independently limiting resources.
        foreach (long gold in new[] { 0L, 5L, 6L, 25L, 1000L, 999999L, long.MaxValue })
        foreach (long material in new[] { 0L, 1L, 5L, 10L, 500L, 999999L, long.MaxValue })
        for (int level = 0; level <= 50; level++)
        {
            (long, long) Prices(int rank)
            {
                long cost = 6;
                for (int n = 0; n < rank; n++) cost += (cost + 4) / 5;
                return (cost, (cost + 5) / 6);
            }
            int expected = 0;
            long a = gold, b = material;
            while (level + expected < 50)
            {
                var pair = Prices(level + expected);
                if (pair.Item1 > a || pair.Item2 > b) break;
                a -= pair.Item1; b -= pair.Item2; expected++;
            }
            int actual = UpgradeBatchBudget.AffordableDualLevels(level, 50, gold, material, Prices,
                out long spentA, out long spentB);
            Assert(actual == expected);
            Assert(spentA == gold - a && spentB == material - b);
        }
        Assert(UpgradeBatchBudget.AffordableLevels(0, 2, long.MaxValue, _ => long.MaxValue,
            out long cost) == 1 && cost == long.MaxValue);
        Assert(UpgradeBatchBudget.AffordableLevels(0, 2, 100, _ => 0, out cost) == 0 && cost == 0);
        Assert(UpgradeBatchBudget.AffordableDualLevels(0, 2, long.MaxValue, long.MaxValue,
            _ => (long.MaxValue, 1L), out long x, out long y) == 1 && x == long.MaxValue && y == 1);
        Console.WriteLine("Passed " + assertions + " assertions.");
    }
}
