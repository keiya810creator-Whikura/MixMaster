using System;
using System.Collections.Generic;

namespace MixMaster.Core
{
    // Per-save, shared by all owners. A bookmark is only a skill ID, never a learned skill or loadout.
    internal sealed class SkillFavorites
    {
        private readonly HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);

        public bool Contains(string id) => !string.IsNullOrWhiteSpace(id) && ids.Contains(id);

        public bool Toggle(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            if (!ids.Add(id)) ids.Remove(id);
            return true;
        }

        public void Restore(IEnumerable<string> saved)
        {
            ids.Clear();
            if (saved == null) return;
            foreach (var id in saved)
                if (!string.IsNullOrWhiteSpace(id)) ids.Add(id);
        }

        public List<string> Capture()
        {
            var result = new List<string>(ids);
            result.Sort(StringComparer.Ordinal);
            return result;
        }

        // Both filters are optional and combine by intersection.
        public static bool Matches(bool learnedOnly, bool favoriteOnly, bool learned, bool favorite) =>
            (!learnedOnly || learned) && (!favoriteOnly || favorite);
    }
}
