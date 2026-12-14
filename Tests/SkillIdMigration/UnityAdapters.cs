using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public class ScriptableObject { }
    public static class Resources { public static T Load<T>(string path) => default; }

    [AttributeUsage(AttributeTargets.Class)]
    public class CreateAssetMenuAttribute : Attribute
    {
        public string menuName;
    }
}

namespace MixMaster.Core
{
    public enum MonsterCombatBehavior { }
    public enum PartyCombatOrder { }
    public enum SkillCategory { Active, Passive }
    public enum SkillDistribution { Unspecified, MonsterSignature, MonsterGeneric }

    public sealed class SkillSO
    {
        public string skillId;
        public bool executable;
        public SkillCategory category;
        public SkillDistribution distribution;
    }

    public sealed class TestMonsterSave
    {
        public List<string> learnedSkillIds, inheritedSkillIds, innateGenericSkillIds;
    }

    public sealed class GameSaveData
    {
        public SkillSaveData skills;
        public List<TestMonsterSave> monsters;
        public List<PartyPresetRecord> partyPresets;
    }
}
