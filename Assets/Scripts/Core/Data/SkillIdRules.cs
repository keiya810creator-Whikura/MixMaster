using System;
using System.Collections.Generic;
using System.Globalization;

namespace MixMaster.Core
{
    public static class SkillIdRules
    {
        public const int LegacyGenericFirst = 10200;
        public const int ExpandedGenericFirst = 100000;
        public const int GenericCount = 2000;
        private const int GenericIdOffset = ExpandedGenericFirst - LegacyGenericFirst;

        public static bool IsLegacyGenericId(string id) => InRange(id, LegacyGenericFirst);
        public static bool IsExpandedGenericId(string id) => InRange(id, ExpandedGenericFirst);

        private static bool InRange(string id, int first) =>
            int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int number) &&
            number >= first && number < first + GenericCount;

        public static string ExpandLegacyGenericId(string id) => IsLegacyGenericId(id)
            ? (int.Parse(id, CultureInfo.InvariantCulture) + GenericIdOffset).ToString(CultureInfo.InvariantCulture)
            : id;

        public static string SignaturePassiveId(int speciesNumber)
        {
            int offset;
            if (speciesNumber >= 1 && speciesNumber <= 366) offset = 366;
            else if (speciesNumber >= 10000 && speciesNumber <= 10199) offset = 200;
            else if (speciesNumber >= 20000 && speciesNumber <= 20199) offset = 200;
            else if (speciesNumber >= 30000 && speciesNumber <= 30019) offset = 20;
            else return null;
            return (speciesNumber + offset).ToString(CultureInfo.InvariantCulture);
        }

        // Run before monsters and preset/loadout owners are restored. Once migrated, IDs
        // 10200–10399 may legitimately denote new signature passives and must not move.
        internal static bool UpgradeSavedGenericIds(GameSaveData save)
        {
            if (save == null || save.skills?.usesExpandedGenericIds == true) return false;
            var skills = save.skills ??= new SkillSaveData();
            UpgradeIds(skills.playerLearned);
            UpgradeIds(skills.favoriteSkillIds);
            if (skills.loadouts != null)
                foreach (var loadout in skills.loadouts) UpgradeSlots(loadout?.slots);
            if (skills.enhancements != null)
                foreach (var entry in skills.enhancements)
                    if (entry != null) entry.skillId = ExpandLegacyGenericId(entry.skillId);
            if (save.monsters != null)
                foreach (var monster in save.monsters)
                {
                    if (monster == null) continue;
                    UpgradeIds(monster.learnedSkillIds);
                    UpgradeIds(monster.inheritedSkillIds);
                    UpgradeIds(monster.innateGenericSkillIds);
                }
            if (save.partyPresets != null)
                foreach (var preset in save.partyPresets)
                    foreach (var actor in PartyPresetData.Actors(preset))
                        UpgradeSlots(actor.skills);
            skills.usesExpandedGenericIds = true;
            return true;
        }

        private static void UpgradeIds(List<string> ids)
        {
            if (ids == null) return;
            // Keep the original order; avoid creating duplicates if a list already
            // contains both old and new representations of a generic ID.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int kept = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                string id = ExpandLegacyGenericId(ids[i]);
                if (seen.Add(id)) ids[kept++] = id;
            }
            if (kept < ids.Count) ids.RemoveRange(kept, ids.Count - kept);
        }

        private static void UpgradeSlots(List<SkillSlot> slots)
        {
            if (slots == null) return;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                if (slot == null || string.IsNullOrEmpty(slot.skillId)) continue;
                slot.skillId = ExpandLegacyGenericId(slot.skillId);
                if (!seen.Add(slot.skillId)) slots[i] = new SkillSlot();
            }
        }
    }
}
