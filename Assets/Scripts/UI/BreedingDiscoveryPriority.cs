using System;
using System.Collections.Generic;

namespace MixMaster.UI
{
    // Non-overlapping, numbered recommendations. A type can contain many
    // interchangeable individuals; an additional candidate with a shared
    // partner is still promoted, but receives no misleading pair number.
    internal sealed class BreedingDiscoveryPriority<T>
    {
        internal const int SharedPartner = int.MaxValue - 1;
        private readonly Dictionary<T, int> matches = new Dictionary<T, int>();
        private readonly HashSet<T> representatives = new HashSet<T>();

        internal IReadOnlyDictionary<T, int> Matches => matches;

        internal IEnumerable<int> Scan(IReadOnlyList<T> ordered,
            Func<T, string> typeKey, Func<T, T, bool> producesNew)
        {
            Clear();
            var groups = new List<List<T>>();
            var byType = new Dictionary<string, List<T>>(StringComparer.OrdinalIgnoreCase);
            foreach (T item in ordered)
            {
                string key = typeKey(item);
                if (!byType.TryGetValue(key, out List<T> group))
                {
                    group = new List<T>();
                    byType.Add(key, group);
                    groups.Add(group);
                }
                group.Add(item);
            }

            var assigned = new int[groups.Count];
            int number = 0;
            for (int i = 0; i < groups.Count; ++i)
            {
                if (assigned[i] != 0) continue;
                List<T> left = groups[i];
                int partner = -1;
                // Prefer an unassigned partner, including a second distinct
                // member of the same type (required by raid lineage).
                for (int j = i; j < groups.Count; ++j)
                {
                    if (assigned[j] != 0 || (i == j && left.Count < 2)) continue;
                    bool newChild = producesNew(left[0], groups[j][i == j ? 1 : 0]);
                    yield return 0;
                    if (!newChild) continue;
                    partner = j;
                    break;
                }

                if (partner >= 0)
                {
                    assigned[i] = assigned[partner] = ++number;
                    representatives.Add(left[0]);
                    representatives.Add(groups[partner][partner == i ? 1 : 0]);
                    foreach (T item in left) matches[item] = number;
                    foreach (T item in groups[partner]) matches[item] = number;
                    continue;
                }

                // If the only partner is in another recommendation, keep the
                // candidate at the top too; selection reveals its actual partner.
                for (int j = 0; j < groups.Count; ++j)
                {
                    if (j == i || assigned[j] == 0) continue;
                    bool newChild = producesNew(left[0], groups[j][0]);
                    yield return 0;
                    if (!newChild) continue;
                    foreach (T item in left) matches[item] = SharedPartner;
                    break;
                }
            }
        }

        internal void SetPartner(T item) => matches[item] = 1;
        internal void Clear()
        {
            matches.Clear();
            representatives.Clear();
        }

        internal void CopyFrom(BreedingDiscoveryPriority<T> source)
        {
            Clear();
            foreach (var entry in source.matches) matches.Add(entry.Key, entry.Value);
            representatives.UnionWith(source.representatives);
        }

        internal void Promote(List<T> ordered)
        {
            // Preserve the original sort within each group and for all ordinary
            // rows. Show both representatives before all interchangeable
            // duplicates, so the pair is visible without paging past copies.
            var promoted = new SortedDictionary<int, List<T>>();
            var remainder = new List<T>();
            foreach (T item in ordered)
            {
                if (!matches.TryGetValue(item, out int group))
                {
                    remainder.Add(item);
                    continue;
                }
                if (!promoted.TryGetValue(group, out List<T> items))
                {
                    items = new List<T>();
                    promoted.Add(group, items);
                }
                items.Add(item);
            }
            ordered.Clear();
            foreach (var group in promoted.Values)
                foreach (T item in group)
                    if (representatives.Contains(item)) ordered.Add(item);
            foreach (var group in promoted.Values)
                foreach (T item in group)
                    if (!representatives.Contains(item)) ordered.Add(item);
            ordered.AddRange(remainder);
        }
    }
}
