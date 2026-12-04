using System;
using System.Collections.Generic;

namespace MixMaster.Core
{
    public enum CollectionGroup { Normal, Special, UltraSpecial, Raid, Equipment }

    public static class CollectionRewards
    {
        public static readonly int[] Milestones = { 10, 25, 50, 75, 100 };
        internal const int DropRatePointsPerMilestone = 1;
        internal const int SpecialTitleTenthsPerMilestone = 1;
        internal const int UltraSpecialTitleTenthsPerMilestone = 2;
        internal const int EquipmentLevelsPerMilestone = 1;

        public static string Name(CollectionGroup group) => group switch
        {
            CollectionGroup.Normal => "通常モンスター",
            CollectionGroup.Special => "特殊配合",
            CollectionGroup.UltraSpecial => "超特殊配合",
            CollectionGroup.Raid => "レイド",
            _ => "装備"
        };
        public static string Key(CollectionGroup group, int percent) => ((int)group) + "/" + percent;

        internal static string RewardLabel(CollectionGroup group) => group switch
        {
            CollectionGroup.Normal or CollectionGroup.Raid => $"モンスタードロップ率 +{DropRatePointsPerMilestone}％",
            CollectionGroup.Special => $"称号付与率 +{SpecialTitleTenthsPerMilestone / 10m:0.0}％",
            CollectionGroup.UltraSpecial => $"称号付与率 +{UltraSpecialTitleTenthsPerMilestone / 10m:0.0}％",
            CollectionGroup.Equipment => $"装備最低レベル +{EquipmentLevelsPerMilestone}",
            _ => string.Empty
        };

        public static bool Matches(MonsterSO species, CollectionGroup group)
        {
            if (species == null || string.IsNullOrEmpty(species.monsterId)) return false;
            string id = species.monsterId;
            int underscore = id.LastIndexOf('_');
            if (!int.TryParse(id.Substring(underscore + 1), out int number)) return false;
            return group switch
            {
                CollectionGroup.Normal => number >= 0 && number < 10000,
                CollectionGroup.Special => number >= 10000 && number < 20000,
                CollectionGroup.UltraSpecial => number >= 20000 && number < 30000,
                CollectionGroup.Raid => number >= 30000 && number < 30020,
                _ => false
            };
        }

        internal static int Remaining(int owned, int total, int percent)
        {
            // Round up to a whole species instead of rounding the displayed percentage.
            int required = (int)(((long)total * percent + 99L) / 100L);
            return Math.Max(0, required - owned);
        }

        public static bool Reached(int owned, int total, int percent) =>
            total > 0 && Remaining(owned, total, percent) == 0;

        public static void Count(CollectionGroup group, MonsterCatalogSO monsters, EquipmentCatalogSO equipment,
            Func<string, bool> hasMonster, Func<string, bool> hasEquipment, out int owned, out int total)
        {
            owned = total = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (group == CollectionGroup.Equipment)
            {
                if (equipment?.Equipment == null) return;
                foreach (var definition in equipment.Equipment)
                    if (definition != null && !string.IsNullOrEmpty(definition.equipmentId) && seen.Add(definition.equipmentId))
                    { total++; if (hasEquipment(definition.equipmentId)) owned++; }
            }
            else
            {
                if (monsters?.Monsters == null) return;
                foreach (var definition in monsters.Monsters)
                    if (Matches(definition, group) && seen.Add(definition.monsterId))
                    { total++; if (hasMonster(definition.monsterId)) owned++; }
            }
        }
    }
}
