using System;
using System.Collections.Generic;

namespace MixMaster.World
{
    // Shared by automatic field spawn points. Requests that cannot be
    // served this frame keep their FIFO position; a partially served owner
    // moves to the tail so that an immediate-respawn altar cannot starve
    // the other spawn points.
    internal sealed class FieldEnemySpawnBudget<T> where T : class
    {
        private readonly int perFrame;
        private readonly List<T> waiting = new List<T>();
        private int frame;
        private int used;
        private bool hasFrame;

        internal FieldEnemySpawnBudget(int perFrame)
        {
            this.perFrame = Math.Max(1, perFrame);
        }

        internal int Take(T owner, int requested, int frameCount)
        {
            if (owner == null || requested <= 0)
            {
                Cancel(owner);
                return 0;
            }
            if (!hasFrame || frame != frameCount)
            {
                hasFrame = true;
                frame = frameCount;
                used = 0;
            }

            int index = IndexOf(owner);
            if (index < 0)
            {
                index = waiting.Count;
                waiting.Add(owner);
            }

            if (index != 0 || used >= perFrame)
                return 0;

            int granted = Math.Min(requested, perFrame - used);
            used += granted;
            waiting.RemoveAt(0);
            if (granted < requested)
                waiting.Add(owner);
            return granted;
        }

        internal void Cancel(T owner)
        {
            int index = IndexOf(owner);
            if (index >= 0)
                waiting.RemoveAt(index);
        }

        internal void Reset()
        {
            waiting.Clear();
            hasFrame = false;
            frame = used = 0;
        }

        private int IndexOf(T owner)
        {
            for (int i = 0; i < waiting.Count; i++)
                if (ReferenceEquals(waiting[i], owner))
                    return i;
            return -1;
        }
    }
}
