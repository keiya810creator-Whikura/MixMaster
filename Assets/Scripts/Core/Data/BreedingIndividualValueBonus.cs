using System;
using Random = UnityEngine.Random;

namespace MixMaster.Core
{
    internal static class BreedingIndividualValueBonus
    {
        private const int LevelsPerPoint = 100;
        private const int MaximumBonus = 11;
        private const int IndividualValueLimit = 100;

        internal static long TotalLevel(OwnedMonsterRecord parentA, OwnedMonsterRecord parentB) =>
            (long)parentA.level + parentB.level;

        internal static int GetPoints(long totalLevel) =>
            (int)Math.Min(MaximumBonus, Math.Max(0L, totalLevel) / LevelsPerPoint);

        internal static int GetMaxTargetCount(OwnedMonsterRecord parentA, OwnedMonsterRecord parentB, int points)
        {
            // Missing IVs use default values during inheritance.
            var a = parentA.individualValues;
            var b = parentB.individualValues;
            if (points == 0 || a == null || b == null) return points;

            int eligible = 0;
            for (int i = 0; i < MonsterManager.IndividualValueCount; i++)
            {
                if (GetField(a, i) < IndividualValueLimit || GetField(b, i) < IndividualValueLimit)
                    eligible++;
            }
            return Math.Min(points, eligible);
        }

        internal static void Apply(MonsterIndividualValues inheritedValues, OwnedMonsterRecord parentA, OwnedMonsterRecord parentB)
        {
            int points = GetPoints(TotalLevel(parentA, parentB));
            if (points == 0) return;

            var candidates = new int[MonsterManager.IndividualValueCount];
            int remaining = 0;
            for (int i = 0; i < candidates.Length; i++)
            {
                if (GetField(inheritedValues, i) < IndividualValueLimit)
                    candidates[remaining++] = i;
            }

            int targetCount = Math.Min(points, remaining);
            for (int i = 0; i < targetCount; i++)
            {
                int selected = Random.Range(0, remaining);
                ref int value = ref GetField(inheritedValues, candidates[selected]);
                value = MonsterIndividualValues.Clamp(value + points);
                remaining--;
                candidates[selected] = candidates[remaining];
            }
        }

        private static ref int GetField(MonsterIndividualValues values, int index)
        {
            switch (index)
            {
                case 0: return ref values.hp;
                case 1: return ref values.mp;
                case 2: return ref values.attack;
                case 3: return ref values.magic;
                case 4: return ref values.defense;
                case 5: return ref values.magicDefense;
                case 6: return ref values.criticalRate;
                case 7: return ref values.criticalMultiplier;
                case 8: return ref values.moveSpeed;
                case 9: return ref values.attackSpeed;
                case 10: return ref values.attackRange;
                default: throw new ArgumentOutOfRangeException(nameof(index));
            }
        }
    }
}
