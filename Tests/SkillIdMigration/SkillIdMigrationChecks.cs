using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MixMaster.Core;

static class SkillIdMigrationChecks
{
    static int passed;

    static void Assert(bool test, string context)
    {
        if (!test) throw new InvalidOperationException(context);
        passed++;
    }

    static SkillSO MakeSkill(string id, SkillDistribution distribution, SkillCategory category = SkillCategory.Active) =>
        new SkillSO { skillId = id, category = category, distribution = distribution, executable = true };

    static void Main()
    {
        Assert(SkillMath.RollPercent(100f, 1f), "Guaranteed status even at the inclusive random endpoint");
        Assert(!SkillMath.RollPercent(0f, 0f), "Zero-chance status never applies");
        Assert(SkillMath.RollPercent(30f, .299f) && !SkillMath.RollPercent(30f, .3f), "Status chance boundary");
        Assert(SkillMath.RemainingAreaTargets(5, 1) == 4 && SkillMath.RemainingAreaTargets(8, 1) == 7,
            "An impact consumes one slot of the shared blast limit");
        Assert(SkillMath.RemainingAreaTargets(1, 1) == 0 && SkillMath.RemainingAreaTargets(5, 0) == 5 &&
            SkillMath.RemainingAreaTargets(0, 1) == int.MaxValue, "One target, stop explosion, and unlimited cases");
        foreach (var pair in new (int species, string passive)[]
        {
            (0, null), (1, "367"), (366, "732"), (367, null),
            (9999, null), (10000, "10200"), (10199, "10399"), (10200, null),
            (19999, null), (20000, "20200"), (20199, "20399"), (20200, null),
            (29999, null), (30000, "30020"), (30019, "30039"), (30020, null)
        })
            Assert(SkillIdRules.SignaturePassiveId(pair.species) == pair.passive, "Species boundary " + pair.species);
        for (int i = 0; i < SkillIdRules.GenericCount; i++)
            Assert(SkillIdRules.ExpandLegacyGenericId((10200 + i).ToString(CultureInfo.InvariantCulture)) ==
                (100000 + i).ToString(CultureInfo.InvariantCulture), "Generic ID offset " + i);
        Assert(SkillIdRules.ExpandLegacyGenericId("10199") == "10199" &&
            SkillIdRules.ExpandLegacyGenericId("12200") == "12200", "Outside legacy generic window");
        Assert(SkillIdRules.ExpandLegacyGenericId("100000") == "100000" &&
            SkillIdRules.ExpandLegacyGenericId(null) == null, "Null and new IDs are stable");

        var catalog = new SkillCatalogSO();
        var active = MakeSkill("10000", SkillDistribution.MonsterSignature);
        var legacy = MakeSkill("10200", SkillDistribution.MonsterGeneric, SkillCategory.Passive);
        var passive = MakeSkill("10200", SkillDistribution.MonsterSignature, SkillCategory.Passive);
        catalog.skills.AddRange(new[] { active, legacy });
        Assert(catalog.GetMonsterSignature("MON_10000") == active, "Original signature active");
        Assert(catalog.GetMonsterSignaturePassive("MON_10000") == null, "Don't treat an old generic as a native passive");
        Assert(!catalog.UsesExpandedGenericIds, "Do not migrate against a pre-import catalogue");
        catalog.skills.Remove(legacy);
        catalog.skills.Add(passive);
        foreach (int i in Enumerable.Range(100000, 1999))
            catalog.skills.Add(MakeSkill(i.ToString(CultureInfo.InvariantCulture), SkillDistribution.MonsterGeneric));
        Assert(!catalog.UsesExpandedGenericIds, "Do not migrate with a partially imported generic bank");
        catalog.skills.Add(MakeSkill("101999", SkillDistribution.MonsterGeneric));
        Assert(catalog.UsesExpandedGenericIds, "Full generic bank enables migration");
        Assert(catalog.GetMonsterSignaturePassive("MON_10000") == passive &&
            catalog.GetMonsterSignature("MON_10000") == active, "Both native skills with collision ID");
        Assert(catalog.GetMonsterSignature("MON_10200") == null &&
            catalog.GetMonsterSignaturePassive("MON_10200") == null, "The overlapping ID isn't itself a species");
        Assert(catalog.GenericMonsterSkills.Count == 2000 &&
            !catalog.GenericMonsterSkills.Contains(passive), "Native passives excluded from random generic pool");
        catalog.skills.Add(MakeSkill("10400", SkillDistribution.MonsterGeneric));
        Assert(!catalog.UsesExpandedGenericIds, "Refuse a mixed old/new generic bank");

        var loadoutSlot = new SkillSlot { skillId = "10208", trigger = SkillTrigger.TargetHpBelow, threshold = 25 };
        var presetSlot = new SkillSlot { skillId = "10200", priority = 5 };
        var enhancement = new SkillEnhancement { ownerId = "player", skillId = "10225", rank = 42 };
        var monster = new TestMonsterSave
        {
            learnedSkillIds = new List<string> { "10208", "10000" },
            inheritedSkillIds = new List<string> { "12199", "30019" },
            innateGenericSkillIds = new List<string> { "10201", "10203" }
        };
        var save = new GameSaveData
        {
            skills = new SkillSaveData
            {
                playerLearned = new List<string> { "10200", "100000", "10225" },
                loadouts = new List<SkillLoadout> { new SkillLoadout { slots = new List<SkillSlot> { loadoutSlot } } },
                enhancements = new List<SkillEnhancement> { enhancement }
            },
            monsters = new List<TestMonsterSave> { monster },
            partyPresets = new List<PartyPresetRecord>
            {
                new PartyPresetRecord
                {
                    player = new PartyPresetActor { skills = new List<SkillSlot> { presetSlot } },
                    members = new List<PartyPresetActor>
                    {
                        new PartyPresetActor { skills = new List<SkillSlot> { new SkillSlot { skillId = "12199" } } }
                    }
                }
            }
        };
        Assert(SkillIdRules.UpgradeSavedGenericIds(save), "Migration runs once");
        Assert(save.skills.playerLearned.SequenceEqual(new[] { "100000", "100025" }), "Player learnables remapped and deduplicated");
        Assert(loadoutSlot.skillId == "100008" && loadoutSlot.trigger == SkillTrigger.TargetHpBelow &&
            loadoutSlot.threshold == 25, "Loadout remap preserves settings");
        Assert(enhancement.skillId == "100025" && enhancement.rank == 42, "Enhancement rank preserved");
        Assert(monster.learnedSkillIds.SequenceEqual(new[] { "100008", "10000" }), "Monster learnables remapped");
        Assert(monster.inheritedSkillIds.SequenceEqual(new[] { "101999", "30019" }), "Monster inherited remapped");
        Assert(monster.innateGenericSkillIds.SequenceEqual(new[] { "100001", "100003" }), "Monster innate remapped");
        Assert(presetSlot.skillId == "100000" && presetSlot.priority == 5 &&
            save.partyPresets[0].members[0].skills[0].skillId == "101999", "Player and monster presets preserved");
        save.skills.playerLearned.Add("10200");
        Assert(!SkillIdRules.UpgradeSavedGenericIds(save) && save.skills.playerLearned.Contains("10200"),
            "On future loads, ID 10200 remains the newly learned native passive");
        Assert(SkillIdRules.UpgradeSavedGenericIds(new GameSaveData()), "Null sections in older saves are supported");

        Console.WriteLine($"Skill ID migration checks passed: {passed}");
    }
}
