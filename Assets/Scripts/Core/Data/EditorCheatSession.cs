#if UNITY_EDITOR
using System;

namespace MixMaster.Core
{
    [Flags]
    internal enum EditorCheatCommand
    {
        None = 0,
        MaxAltars = 1,
        MaxLevelOnKill = 2,
        MaxDungeons = 4,
        GuaranteedDrops = 8,
        UnlockEncyclopedia = 16,
        MaxMaterials = 32
    }

    internal sealed class EditorCheatSession
    {
        private const EditorCheatCommand BulkCommands = EditorCheatCommand.MaxAltars |
            EditorCheatCommand.MaxDungeons | EditorCheatCommand.UnlockEncyclopedia | EditorCheatCommand.MaxMaterials;
        private EditorCheatCommand applied;
        public bool IsTainted { get; private set; }

        // A Play session stays sandboxed after changing any flag, even if all are turned off.
        public bool Observe(EditorCheatCommand commands)
        {
            if (IsTainted || commands == EditorCheatCommand.None) return false;
            IsTainted = true;
            return true;
        }

        public EditorCheatCommand Poll(EditorCheatCommand commands, bool ready)
        {
            Observe(commands);
            EditorCheatCommand bulk = commands & BulkCommands;
            applied &= bulk;
            if (!ready) return EditorCheatCommand.None;
            EditorCheatCommand next = bulk & ~applied;
            applied |= next;
            return next;
        }
    }
}
#endif
