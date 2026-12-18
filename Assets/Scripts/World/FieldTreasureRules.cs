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

        // Select uniformly among reachable legal cells, preferring cells away
        // from the arrival point. Disconnected ground islands cannot win.
        internal static bool TryPickCell(
            (int x, int y) start, Func<int, int, bool> canWalk,
            Func<int, int, bool> canPlace, Func<int, int> random,
            out (int x, int y) chosen)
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
}
