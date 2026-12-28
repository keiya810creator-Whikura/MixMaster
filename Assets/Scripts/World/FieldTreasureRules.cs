using System;
using System.Collections.Generic;

namespace MixMaster.World
{
    internal static class FieldTreasureRules
    {
        internal const long CooldownTicks = 15L * TimeSpan.TicksPerMinute;
        internal static long ReadyAfterClaim(long now) => now + CooldownTicks;
        internal static bool IsReady(long readyUtcTicks, long now) => now >= readyUtcTicks;

        internal static long NormalizeSavedDeadline(long savedTicks, long now) =>
            Math.Max(0L, Math.Min(savedTicks, ReadyAfterClaim(now)));

        // A single resumable traversal: preserve breadth-first order and the
        // reservoir sample between slices. Disconnected ground islands cannot win.
        internal sealed class CellSearch
        {
            private readonly (int x, int y) start;
            private readonly Func<int, int, bool> canWalk;
            private readonly Func<int, int, bool> canPlace;
            private readonly Func<int, int> random;
            private readonly HashSet<(int x, int y)> visited = new HashSet<(int x, int y)>();
            private readonly Queue<(int x, int y)> pending = new Queue<(int x, int y)>();
            private (int x, int y) chosen;
            private int preferredCount, fallbackCount;

            internal CellSearch((int x, int y) start, Func<int, int, bool> canWalk,
                Func<int, int, bool> canPlace, Func<int, int> random)
            {
                this.start = chosen = start;
                this.canWalk = canWalk;
                this.canPlace = canPlace;
                this.random = random;
                if (canWalk(start.x, start.y))
                {
                    visited.Add(start);
                    pending.Enqueue(start);
                }
            }

            internal bool IsComplete => pending.Count == 0;

            // Returns actual number of processed cells. Never truncate the
            // search or publish a partial result when the frame budget expires.
            internal int Advance(int maxCells)
            {
                int processed = 0;
                while (processed < maxCells && pending.Count != 0)
                {
                    var cell = pending.Dequeue();
                    processed++;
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
                return processed;
            }

            internal bool TryGetResult(out (int x, int y) result)
            {
                result = IsComplete ? chosen : start;
                return IsComplete && (preferredCount != 0 || fallbackCount != 0);
            }

            private void EnqueueIfWalkable(int x, int y)
            {
                if (visited.Add((x, y)) && canWalk(x, y))
                    pending.Enqueue((x, y));
            }
        }

        // Keep the synchronous entry point for callers/tests; both entry
        // points perform exactly the same selection.
        internal static bool TryPickCell(
            (int x, int y) start, Func<int, int, bool> canWalk,
            Func<int, int, bool> canPlace, Func<int, int> random,
            out (int x, int y) chosen)
        {
            var search = new CellSearch(start, canWalk, canPlace, random);
            while (!search.IsComplete) search.Advance(int.MaxValue);
            return search.TryGetResult(out chosen);
        }
    }
}
