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
        CheckFrameSearch();
        Console.WriteLine($"Field treasure rules: {checks} checks passed.");
    }

    private static void CheckFrameSearch()
    {
        // Independent pre-change traversal oracle, same seed and callback
        // order. Verify slices do not bias the reservoir or re-visit cells.
        for (int seed = 0; seed < 100; seed++)
        {
            bool Land(int x, int y) => x >= 0 && x < 19 && y >= 0 && y < 13 &&
                x != 8 && (x != 4 || y >= 3);
            bool Places(int x, int y) => (x + 2 * y) % 5 != 0;
            var expectedRandom = new Random(seed);
            var actualRandom = new Random(seed);
            var expectedCalls = new List<int>();
            var actualCalls = new List<int>();
            int ExpectedRoll(int max) { expectedCalls.Add(max); return expectedRandom.Next(max); }
            int ActualRoll(int max) { actualCalls.Add(max); return actualRandom.Next(max); }
            bool expected = LegacyPick((0, 0), Land, Places, ExpectedRoll, out var expectedSpot);
            var search = new FieldTreasureRules.CellSearch((0, 0), Land, Places, ActualRoll);
            int budget = seed % 17 + 1;
            Check(search.Advance(0) == 0 && !search.IsComplete, "zero budget does not consume frontier");
            while (!search.IsComplete)
            {
                Check(!search.TryGetResult(out _), "no partial result");
                int used = search.Advance(budget);
                Check(used > 0 && used <= budget, "slice budget respected");
            }
            bool found = search.TryGetResult(out var actualSpot);
            Check(found == expected && actualSpot == expectedSpot, "sliced result exactly matches legacy");
            Check(expectedCalls.Count == actualCalls.Count, "reservoir call count");
            for (int i = 0; i < expectedCalls.Count; i++)
                Check(expectedCalls[i] == actualCalls[i], "reservoir call order");
            Check(search.Advance(budget) == 0, "completed search stable");
            Check(search.TryGetResult(out var repeated) == found && repeated == actualSpot, "completed choice stable");
        }

        int walkCalls = 0, placeCalls = 0;
        bool LargeLand(int x, int y)
        {
            walkCalls++;
            return x >= 0 && x < 101 && y >= 0 && y < 101;
        }
        bool LargePlace(int _, int __) { placeCalls++; return true; }
        var large = new FieldTreasureRules.CellSearch((0, 0), LargeLand, LargePlace, _ => 0);
        int processed = 0, slices = 0;
        while (!large.IsComplete)
        {
            int used = large.Advance(128);
            Check(used > 0 && used <= 128, "large field bounded per slice");
            processed += used;
            slices++;
        }
        Check(processed == 10201, "all 101 x 101 cells processed exactly once");
        Check(walkCalls == 10201 + 4 * 101, "only walkability check once per discovered cell and boundary");
        Check(placeCalls == 10200, "only non-start cell checked once for placement");
        Check(slices == 80, "large field needs eighty bounded slices, not one");
        Check(large.TryGetResult(out var far) && far == (100, 100), "full reservoir reaches far corner");

        var invalid = new FieldTreasureRules.CellSearch((0, 0), (_, _) => false, (_, _) => true, _ => 0);
        Check(invalid.IsComplete && invalid.Advance(1) == 0 && !invalid.TryGetResult(out _),
            "invalid start completes without search");
        var tiny = new FieldTreasureRules.CellSearch((0, 0), (x, y) => y == 0 && x is 0 or 1, (_, _) => true, _ => 0);
        Check(tiny.Advance(1) == 1 && !tiny.TryGetResult(out _), "tiny result cannot publish early");
        Check(tiny.Advance(1) == 1 && tiny.TryGetResult(out var near) && near == (1, 0), "tiny fallback across slices");

        // Two independent traversals (such as leaving and re-entering a map)
        // share neither frontier nor sampling state.
        var abandoned = new FieldTreasureRules.CellSearch((0, 0),
            (x, y) => x >= 0 && x < 100 && y == 0, (_, _) => true, _ => 0);
        abandoned.Advance(3);
        var fresh = new FieldTreasureRules.CellSearch((50, 0),
            (x, y) => x >= 50 && x <= 51 && y == 0, (_, _) => true, _ => 0);
        fresh.Advance(128);
        Check(!abandoned.IsComplete && fresh.TryGetResult(out var freshSpot) && freshSpot == (51, 0),
            "new map search is isolated from abandoned frontier");
    }

    private static bool LegacyPick((int x, int y) start, Func<int, int, bool> canWalk,
        Func<int, int, bool> canPlace, Func<int, int> random, out (int x, int y) chosen)
    {
        chosen = start;
        if (!canWalk(start.x, start.y)) return false;
        var visited = new HashSet<(int x, int y)> { start };
        var pending = new Queue<(int x, int y)>();
        pending.Enqueue(start);
        int preferredCount = 0, fallbackCount = 0;
        while (pending.Count != 0)
        {
            var cell = pending.Dequeue();
            int distance = Math.Abs(cell.x - start.x) + Math.Abs(cell.y - start.y);
            if (distance > 0 && canPlace(cell.x, cell.y))
            {
                if (distance >= 4)
                {
                    if (random(++preferredCount) == 0) chosen = cell;
                }
                else if (preferredCount == 0 && random(++fallbackCount) == 0)
                    chosen = cell;
            }
            EnqueueIfWalkable(cell.x + 1, cell.y);
            EnqueueIfWalkable(cell.x - 1, cell.y);
            EnqueueIfWalkable(cell.x, cell.y + 1);
            EnqueueIfWalkable(cell.x, cell.y - 1);
        }
        return preferredCount != 0 || fallbackCount != 0;
        void EnqueueIfWalkable(int x, int y)
        {
            if (visited.Add((x, y)) && canWalk(x, y))
                pending.Enqueue((x, y));
        }
    }
}
