using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace MixMaster.Core
{
    [CreateAssetMenu(menuName = "MixMaster/Data/スキル一覧")]
    public sealed class SkillCatalogSO : ScriptableObject
    {
        internal const string ResourcesPath = "Skills/SkillCatalog";

        public List<SkillSO> skills = new List<SkillSO>();
        public List<SkillSO> humanSkills = new List<SkillSO>();
        private readonly Dictionary<string, SkillSO> byId = new Dictionary<string, SkillSO>(StringComparer.Ordinal);
        private readonly List<SkillSO> genericMonsterSkills = new List<SkillSO>();
        private List<SkillSO> indexedSkills;
        private int indexedCount = -1;
        private bool hasSignatures;
        private int expandedGenericCount, legacyGenericCount;

        public void InvalidateIndex() => indexedCount = -1;

        internal bool UsesMonsterSkillDistribution
        {
            get
            {
                EnsureIndex();
                return hasSignatures && genericMonsterSkills.Count >= 2;
            }
        }

        internal bool UsesExpandedGenericIds
        {
            get
            {
                EnsureIndex();
                return expandedGenericCount == SkillIdRules.GenericCount && legacyGenericCount == 0;
            }
        }

        internal IReadOnlyList<SkillSO> GenericMonsterSkills
        {
            get
            {
                EnsureIndex();
                return genericMonsterSkills;
            }
        }

        public SkillSO Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            EnsureIndex();
            return byId.TryGetValue(id, out var result) ? result : null;
        }

        internal SkillSO GetMonsterSignature(string monsterId) =>
            TrySpeciesNumber(monsterId, out int number)
                ? GetSignature(number.ToString(CultureInfo.InvariantCulture), SkillCategory.Active) : null;

        internal SkillSO GetMonsterSignaturePassive(string monsterId) =>
            TrySpeciesNumber(monsterId, out int number)
                ? GetSignature(SkillIdRules.SignaturePassiveId(number), SkillCategory.Passive) : null;

        private SkillSO GetSignature(string skillId, SkillCategory category)
        {
            var skill = Get(skillId);
            return skill != null && skill.executable && skill.distribution == SkillDistribution.MonsterSignature &&
                skill.category == category ? skill : null;
        }

        private static bool TrySpeciesNumber(string monsterId, out int number)
        {
            number = 0;
            return !string.IsNullOrEmpty(monsterId) && monsterId.StartsWith("MON_", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(monsterId.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }

        private void EnsureIndex()
        {
            int count = skills?.Count ?? 0;
            if (indexedSkills == skills && indexedCount == count) return;
            indexedSkills = skills;
            indexedCount = count;
            byId.Clear();
            genericMonsterSkills.Clear();
            hasSignatures = false;
            expandedGenericCount = legacyGenericCount = 0;
            if (skills == null) return;
            foreach (var skill in skills)
            {
                if (skill == null || string.IsNullOrEmpty(skill.skillId) || !byId.TryAdd(skill.skillId, skill)) continue;
                if (skill.executable && skill.distribution == SkillDistribution.MonsterGeneric)
                {
                    genericMonsterSkills.Add(skill);
                    if (SkillIdRules.IsExpandedGenericId(skill.skillId)) expandedGenericCount++;
                    if (SkillIdRules.IsLegacyGenericId(skill.skillId)) legacyGenericCount++;
                }
                hasSignatures |= skill.executable && skill.distribution == SkillDistribution.MonsterSignature;
            }
        }

#if UNITY_EDITOR
        private void OnValidate() => InvalidateIndex();
#endif

        public static SkillCatalogSO Load() => Resources.Load<SkillCatalogSO>(ResourcesPath);
    }
}
