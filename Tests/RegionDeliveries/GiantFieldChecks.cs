using System;
using System.Linq;
using MixMaster.Core;

internal static class GiantFieldChecks
{
    internal static void Run()
    {
        Require(Enumerable.Range(0, 100).Count(GiantFieldRules.IsGiantRoll) == 1, "one roll per 100");
        Require(GiantFieldRules.SizeMultiplier == 3f, "3× scale");
        Require(GiantFieldRules.Level(1) == 126 && GiantFieldRules.Level(2) == 128 &&
            GiantFieldRules.Level(100) == 250 && GiantFieldRules.Level(int.MaxValue) == int.MaxValue,
            "level formula, half-up rounding and overflow");
        var random = new Random(12);
        var selected = new int[11];
        for (int trial = 0; trial < 3000; trial++)
        {
            var iv = GiantFieldRules.RollIndividualValues(random.Next);
            int[] values = { iv.hp, iv.mp, iv.attack, iv.magic, iv.defense, iv.magicDefense,
                iv.criticalRate, iv.criticalMultiplier, iv.moveSpeed, iv.attackSpeed, iv.attackRange };
            Require(values.All(v => v >= 0 && v <= 100), "valid IV");
            Require(values.Count(v => v == 100) == 3, "exactly three MAX IVs");
            for (int i = 0; i < values.Length; i++) if (values[i] == 100) selected[i]++;
        }
        Require(selected.All(v => v > 500), "all eleven fields can be MAX");

        var state = new GiantCombatState();
        Require(state.CanBePartyTarget && state.CanFightParty, "ordinary monster unchanged");
        state.Configure();
        Require(!state.CanBePartyTarget && !state.CanFightParty, "giant starts peaceful");
        state.TakeHit(5, MaterialDropSourceType.Player);
        Require(!state.CanBePartyTarget && !state.CanFightParty, "collateral hit cannot provoke neutral giant");
        state.AcceptChallenge();
        Require(state.CanBePartyTarget && !state.CanFightParty, "challenge allows attacks, not retaliation");
        state.TakeHit(0, MaterialDropSourceType.Party2);
        state.TakeHit(5, MaterialDropSourceType.Unknown);
        Require(!state.CanFightParty, "no retaliation from misses or unattributed damage");
        state.TakeHit(1, MaterialDropSourceType.Party3);
        Require(state.CanFightParty, "retaliates only after positive party damage");
        state.Configure();
        state.AcceptChallenge();
        state.TakeHit(1, MaterialDropSourceType.Player);
        Require(state.CanFightParty, "player also provokes");
    }

    private static void Require(bool pass, string check)
    {
        if (!pass) throw new InvalidOperationException("Giant field: " + check);
    }
}
