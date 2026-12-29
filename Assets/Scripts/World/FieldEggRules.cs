using System;
using System.Collections.Generic;
using System.Globalization;
using MixMaster.Core;

namespace MixMaster.World
{
    /// <summary>Eggs use the current map number and catalog appearance stages, not rolled combat levels.</summary>
    internal static class FieldEggRules
    {
        internal const long CooldownTicks = 30L * TimeSpan.TicksPerMinute;
        internal const int StageRadius = 2;
        internal const int SpecialChancePercent = 5;

        internal static long ReadyAfterClaim(long now) =>
            now >= DateTime.MaxValue.Ticks - CooldownTicks ? DateTime.MaxValue.Ticks : now + CooldownTicks;

        internal static long NormalizeSavedDeadline(long savedTicks, long now) =>
            Math.Max(0L, Math.Min(savedTicks, ReadyAfterClaim(now)));

        internal static bool TryGetStage(string mapId, out int stage)
        {
            stage = 0;
            return !string.IsNullOrEmpty(mapId) &&
                mapId.StartsWith("MAP_", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(mapId.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture, out stage) &&
                stage > 0;
        }

        // Existing ID bands: normal 1–9999, special 10000–19999.
        // Exclude super-special, raid and any other nonmatching IDs.
        internal static int CandidateKind(string monsterId, int appearanceStage, int fieldStage)
        {
            if (string.IsNullOrEmpty(monsterId) || appearanceStage < 1 || fieldStage < 1 ||
                Math.Abs((long)appearanceStage - fieldStage) > StageRadius ||
                !monsterId.StartsWith("MON_", StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(monsterId.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                return 0;
            if (id >= 1 && id < 10000) return 1;
            if (id >= 10000 && id < 20000) return 2;
            return 0;
        }

        internal static MonsterSO PickMonster(IReadOnlyList<MonsterSO> catalog, int stage, Random random)
        {
            if (catalog == null || random == null || stage < 1) return null;
            var normal = new List<MonsterSO>();
            var special = new List<MonsterSO>();
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var species in catalog)
            {
                if (species == null) continue;
                int kind = CandidateKind(species.monsterId, species.appearanceStage, stage);
                if (kind == 0 || !unique.Add(species.monsterId)) continue;
                (kind == 1 ? normal : special).Add(species);
            }

            // The special roll is intentionally rare and never diluted by the
            // number of normal species. When the stage range has no specials,
            // use normal instead; never fall back to an off-range species.
            var selected = special.Count != 0 &&
                (normal.Count == 0 || random.Next(100) < SpecialChancePercent) ? special : normal;
            return selected.Count == 0 ? null : selected[random.Next(selected.Count)];
        }
    }
}
