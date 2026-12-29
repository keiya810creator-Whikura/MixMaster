using System;
using System.Collections.Generic;

namespace MixMaster.Core
{
    // Owned monster order is the append order saved by SaveManager and
    // restored by MonsterManager. Capture a bounded, newest-first snapshot.
    internal static class SelectionNotebookHistory
    {
        internal const int Capacity = 30;
        internal const int PageSize = 5;

        internal static void Capture<T>(IReadOnlyList<T> owned, Func<T, string> getId, List<string> target)
        {
            target.Clear();
            if (owned == null || getId == null) return;
            for (int i = owned.Count - 1; i >= 0 && target.Count < Capacity; i--)
            {
                string id = getId(owned[i]);
                if (!string.IsNullOrEmpty(id) && !target.Contains(id)) target.Add(id);
            }
        }

        internal static int PageCount(int count) => Math.Max(1, (Math.Max(0, count) + PageSize - 1) / PageSize);
    }
}
