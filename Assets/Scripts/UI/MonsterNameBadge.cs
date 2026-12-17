using System.Globalization;
using MixMaster.Core;

namespace MixMaster.UI
{
    /// <summary>Formats the visible name of an individual without changing its stored name.</summary>
    internal static class MonsterNameBadge
    {
        private const int MaxIv = 100;

        internal static int CountMax(MonsterIndividualValues values)
        {
            if (values == null) return 0;
            return Count(values.hp) + Count(values.mp) + Count(values.attack)
                + Count(values.magic) + Count(values.defense) + Count(values.magicDefense)
                + Count(values.criticalRate) + Count(values.criticalMultiplier)
                + Count(values.moveSpeed) + Count(values.attackSpeed) + Count(values.attackRange);
        }

        // Treat out-of-range legacy values the same as the clamped detail display.
        private static int Count(int value) => MonsterIndividualValues.Clamp(value) == MaxIv ? 1 : 0;

        internal static string Append(string displayName, OwnedMonsterRecord monster)
        {
            int count = CountMax(monster?.individualValues);
            return count == 0 ? displayName
                : displayName + " <size=88%><color=#FFD700>◆" + count.ToString(CultureInfo.InvariantCulture) + "</color></size>";
        }

        internal static string Format(OwnedMonsterRecord monster, string speciesName) =>
            monster == null ? speciesName : Append(monster.DisplayName(speciesName), monster);
    }
}
