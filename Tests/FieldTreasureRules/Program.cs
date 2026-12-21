using System;
using System.Collections.Generic;
using MixMaster.World;

internal static class Program
{
    private static int checks;
    private static void Check(bool value, string detail)
    {
        if (!value) throw new Exception(detail);
        checks++;
    }

    private static void Main()
    {
        long now = new DateTime(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc).Ticks;
        long next = FieldTreasureRules.ReadyAfterClaim(now);
        Check(next - now == TimeSpan.FromMinutes(15).Ticks, "exactly fifteen minutes");
        Check(FieldTreasureRules.IsReady(0, now), "legacy save immediately ready");
        Check(!FieldTreasureRules.IsReady(next, next - 1), "not ready before expiry");
        Check(FieldTreasureRules.IsReady(next, next), "ready at exact expiry");
        Check(FieldTreasureRules.NormalizeSavedDeadline(next, now + 1) == next, "keeps valid deadline after reload");
        Check(FieldTreasureRules.NormalizeSavedDeadline(long.MaxValue, now) == next, "future-corrupt deadline bounded");
        Check(FieldTreasureRules.NormalizeSavedDeadline(-1, now) == 0, "negative legacy/corrupt deadline discarded");

        bool Land(int x, int y) => x >= 0 && x < 10 && y >= 0 && y < 6 && x != 6;
        bool Places(int x, int y) => !(x == 0 && y == 4);
        var allSelections = new HashSet<(int x,int y)>();
        for (int seed = 0; seed < 100; seed++)
        {
            var random = new Random(seed);
            Check(FieldTreasureRules.TryPickCell((0, 0), Land, Places, random.Next, out var spot), "found reachable placement");
            Check(spot.x < 6 && Land(spot.x, spot.y), "never across disconnected obstacle");
            Check(Places(spot.x, spot.y) && spot.x + spot.y >= 4, "prefer distant allowed spot");
            allSelections.Add(spot);
        }
        Check(allSelections.Count > 10, "placement is randomized");
        Check(FieldTreasureRules.TryPickCell((0, 0), (x, y) => y == 0 && x is 0 or 1,
            (_, _) => true, _ => 0, out var tiny) && tiny == (1, 0), "tiny field has nearby fallback");
        Check(!FieldTreasureRules.TryPickCell((0, 0), (x, y) => x == 0 && y == 0,
            (_, _) => true, _ => 0, out _), "never place at the player arrival tile");
        Check(!FieldTreasureRules.TryPickCell((6, 0), Land, Places, _ => 0, out _), "invalid arrival waits");
        Check(!FieldTreasureRules.TryPickCell((0, 0), Land, (_, _) => false, _ => 0, out _), "unplaceable field waits");
        Console.WriteLine($"Field treasure rules: {checks} checks passed.");
    }
}
