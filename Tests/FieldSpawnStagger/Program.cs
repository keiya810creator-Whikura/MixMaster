using System;
using System.Linq;
using MixMaster.World;

internal static class Program
{
    private static int assertions;
    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
        assertions++;
    }

    public static void Main() => Run();

    public static int Run()
    {
        assertions = 0;
        var budget = new FieldEnemySpawnBudget<object>(5);
        var owners = Enumerable.Range(0, 11).Select(_ => new object()).ToArray();
        var remaining = Enumerable.Repeat(5, owners.Length).ToArray();
        // MAP_001 has 11 spawners with maxAlive=5 and spawnImmediately=true.
        for (int frame = 0; frame < 11; frame++)
        {
            int total = 0;
            for (int i = 0; i < owners.Length; i++)
            {
                int grant = budget.Take(owners[i], remaining[i], frame);
                Check(grant >= 0 && grant <= remaining[i], "no excess spawn");
                remaining[i] -= grant;
                total += grant;
            }
            Check(total == 5, "fill five slots per frame");
        }
        Check(remaining.All(x => x == 0), "all original 55 slots filled");

        // Use a partially consumed budget; a queue head cannot be skipped,
        // and it rotates behind another active request on partial service.
        budget.Reset();
        object a = new object(), b = new object(), c = new object();
        Check(budget.Take(a, 3, 10) == 3, "initial request");
        Check(budget.Take(b, 5, 10) == 2, "partial request");
        Check(budget.Take(c, 5, 10) == 0, "same frame exhausted");
        Check(budget.Take(a, 5, 11) == 0, "new request cannot skip queue");
        Check(budget.Take(b, 3, 11) == 3, "pending vacancies");
        Check(budget.Take(c, 5, 11) == 2, "next owner shares remaining budget");
        Check(budget.Take(c, 3, 12) == 0, "partial owner rotated to tail");
        Check(budget.Take(a, 5, 12) == 5, "earlier waiting owner served");
        budget.Cancel(c); // map exit / altar change / missing prefab
        Check(budget.Take(b, 5, 12) == 0, "cancel does not refund this frame");
        Check(budget.Take(b, 5, 13) == 5, "cancelled owner cannot block");
        budget.Reset();
        Check(budget.Take(a, 5, 13) == 5, "play session reset");
        Check(budget.Take(null, 5, 13) == 0, "invalid request");
        Check(budget.Take(b, 0, 13) == 0, "no vacancies");

        var random = new Random(205);
        for (int trial = 0; trial < 500; trial++)
        {
            budget.Reset();
            var count = Enumerable.Range(0, owners.Length).Select(_ => random.Next(1, 12)).ToArray();
            for (int frame = 0; frame < 500 && count.Any(x => x > 0); frame++)
            {
                int granted = 0;
                foreach (int i in Enumerable.Range(0, owners.Length).OrderBy(_ => random.Next()))
                {
                    int n = budget.Take(owners[i], count[i], frame);
                    Check(n >= 0 && n <= count[i], "random vacancy bounds");
                    count[i] -= n;
                    granted += n;
                }
                Check(granted <= 5, "global cap in arbitrary Update order");
            }
            Check(count.All(x => x == 0), "all pending owners eventually served");
        }

        // First point requests a new batch every frame (e.g. instant altar
        // respawn). Other points still receive their full first batch.
        budget.Reset();
        remaining = Enumerable.Repeat(5, owners.Length).ToArray();
        for (int frame = 0; frame < 100 && remaining.Skip(1).Any(n => n > 0); frame++)
        {
            int total = budget.Take(owners[0], 5, frame);
            for (int i = 1; i < owners.Length; i++)
            {
                int grant = budget.Take(owners[i], remaining[i], frame);
                remaining[i] -= grant;
                total += grant;
            }
            Check(total <= 5, "instant respawn still capped");
        }
        Check(remaining.Skip(1).All(n => n == 0), "instant respawn cannot starve others");
        Console.WriteLine($"Field spawn budget: {assertions} checks passed.");
        return assertions;
    }
}
