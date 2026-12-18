using System;

namespace MixMaster.Core
{
    /// <summary>Default state belongs to an ordinary monster; giants require opt-in and an actual hit.</summary>
    internal struct GiantCombatState
    {
        internal bool IsGiant { get; private set; }
        private bool challengeAccepted, provoked;

        internal bool CanBePartyTarget => !IsGiant || challengeAccepted;
        internal bool CanFightParty => !IsGiant || provoked;

        internal void Configure() => this = new GiantCombatState { IsGiant = true };
        internal void AcceptChallenge() { if (IsGiant) challengeAccepted = true; }

        internal void TakeHit(long actualDamage, MaterialDropSourceType source)
        {
            if (IsGiant && challengeAccepted && actualDamage > 0 &&
                source >= MaterialDropSourceType.Player && source <= MaterialDropSourceType.Party3)
                provoked = true;
        }
    }

    internal static class GiantFieldRules
    {
        internal const float SizeMultiplier = 3f;
        internal const float ChallengeDistance = 3f;

        internal static bool IsGiantRoll(int roll) => roll == 0; // 1% of eligible slots (0–99).

        internal static int Level(int ordinaryLevel)
        {
            long level = Math.Max(1, ordinaryLevel) + 100L;
            // Nearest integer, half up; long intermediates also protect modded level data.
            return (int)Math.Min(int.MaxValue, (level * 5L + 2L) / 4L);
        }

        internal static MonsterIndividualValues RollIndividualValues(Func<int, int, int> randomRange)
        {
            const int fieldCount = 11;
            var fields = new int[fieldCount];
            var values = new int[fieldCount];
            for (int i = 0; i < fieldCount; i++)
            {
                fields[i] = i;
                values[i] = randomRange(0, 100); // 0–99 for the eight non-perfect stats.
            }

            // Uniformly select three distinct fields.
            for (int i = 0; i < 3; i++)
            {
                int j = randomRange(i, fieldCount);
                (fields[i], fields[j]) = (fields[j], fields[i]);
                values[fields[i]] = 100;
            }

            return new MonsterIndividualValues
            {
                hp = values[0], mp = values[1], attack = values[2],
                magic = values[3], defense = values[4], magicDefense = values[5],
                criticalRate = values[6], criticalMultiplier = values[7],
                moveSpeed = values[8], attackSpeed = values[9], attackRange = values[10]
            };
        }
    }
}
