using System;
using MixMaster.Core;

public static class EditorCheatSessionTests
{
    static int checks;
    static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
        checks++;
    }

    public static void Main()
    {
        const EditorCheatCommand oneShots = EditorCheatCommand.MaxAltars | EditorCheatCommand.MaxDungeons |
            EditorCheatCommand.UnlockEncyclopedia | EditorCheatCommand.MaxMaterials;
        for (int mask = 0; mask < 64; mask++)
        {
            var flags = (EditorCheatCommand)mask;
            var session = new EditorCheatSession();
            Check(!session.IsTainted, "New play session clean");
            Check(session.Observe(flags) == (mask != 0), "First flag starts sandbox");
            Check(session.IsTainted == (mask != 0), "Save guard latches before operations");
            Check(session.Poll(flags, false) == EditorCheatCommand.None, "Wait for save restore");
            Check(session.Poll(flags, true) == (flags & oneShots), "Only selected one-shots apply");
            Check(session.Poll(flags, true) == EditorCheatCommand.None, "No repeated bulk operations");
            for (int next = 0; next < 64; next++)
            {
                var state = new EditorCheatSession();
                state.Poll(flags, true);
                var current = (EditorCheatCommand)next;
                Check(state.Poll(current, true) == (current & ~flags & oneShots), "Independent rising edges");
                Check(state.IsTainted == (mask != 0 || next != 0), "No clearing the save guard");
                Check(state.Poll(EditorCheatCommand.None, true) == EditorCheatCommand.None, "Turning off never reapplies");
                Check(state.Poll(current, true) == (current & oneShots), "Turning back on reapplies");
            }
        }
        // The continuous commands enable the sandbox but never enter the bulk queue.
        var continuous = new EditorCheatSession();
        Check(continuous.Poll(EditorCheatCommand.MaxLevelOnKill | EditorCheatCommand.GuaranteedDrops, true) == EditorCheatCommand.None,
            "Continuous commands handled only at the relevant kill/drop");
        Check(continuous.IsTainted, "Continuous commands protect save writes");
        Console.WriteLine($"Editor cheat session checks passed: {checks}");
    }
}
