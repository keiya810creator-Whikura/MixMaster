using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Rules = MixMaster.Core.EquipmentRecommendationRules;

namespace MixMaster.Core
{
    public sealed partial class EquipmentManager
    {
        private bool recommending;

        public int EquipRecommendedPlayer(out string message) =>
            RecommendEquipment(true, Array.Empty<OwnedMonsterRecord>(), false, out message);

        public int EquipRecommendedMonster(string uniqueId, out string message)
        {
            var record = Monsters?.FindOwnedMonster(uniqueId);
            if (record == null)
            {
                message = "対象のモンスターが見つかりません。";
                return 0;
            }
            return RecommendEquipment(false, new[] { record }, false, out message);
        }

        public int EquipRecommendedParty(out string message)
        {
            var monsters = Monsters;
            if (monsters == null)
            {
                message = "パーティの情報を取得できません。";
                return 0;
            }
            var members = new List<OwnedMonsterRecord>();
            foreach (string id in monsters.PartyMonsterUniqueIds)
            {
                var record = monsters.FindOwnedMonster(id);
                if (record != null) members.Add(record);
            }
            return RecommendEquipment(true, members, false, out message);
        }

        public int EquipRecommendedFarm(int index, out string message)
        {
            var monsters = Monsters;
            if (monsters == null || index != monsters.ActiveFarmIndex ||
                index < 0 || index >= MonsterManager.FarmPresetCount)
            {
                message = "稼働中のファームを選び直してください。";
                return 0;
            }
            return RecommendEquipment(false, monsters.GetFarm(index), true, out message);
        }

        public int UnequipParty(out string message)
        {
            var monsters = Monsters;
            if (monsters == null)
            {
                message = "パーティの情報を取得できません。";
                return 0;
            }
            var members = new List<OwnedMonsterRecord>();
            foreach (string id in monsters.PartyMonsterUniqueIds)
            {
                var record = monsters.FindOwnedMonster(id);
                if (record != null) members.Add(record);
            }
            return UnequipGroup(true, members, out message);
        }

        public int UnequipFarm(int index, out string message)
        {
            var monsters = Monsters;
            if (monsters == null || index != monsters.ActiveFarmIndex ||
                index < 0 || index >= MonsterManager.FarmPresetCount)
            {
                message = "稼働中のファームを選び直してください。";
                return 0;
            }
            return UnequipGroup(false, monsters.GetFarm(index), out message);
        }

        // An explicit unequip operation follows the existing individual
        // unequip rules, including locked/favorited copies. Only the owner
        // slots change; inventory records, protection flags and saved presets
        // remain intact. Shared party/farm individuals have the same slots.
        private int UnequipGroup(bool includePlayer, IEnumerable<OwnedMonsterRecord> members,
            out string message)
        {
            message = "装備を変更できません。";
            if (recommending) return 0;
            SaveManager save = GetComponent<SaveManager>();
            if (save == null || !save.IsInitialized)
            {
                message = "セーブが利用できないため装備は変更していません。";
                return 0;
            }

            recommending = true;
            try
            {
                var targets = new List<RecommendationTarget>();
                int slotsChanged = 0;
                void AddTarget(OwnedMonsterRecord monster, List<string> original)
                {
                    if (original == null) return;
                    int count = 0;
                    foreach (string id in original)
                        if (!string.IsNullOrWhiteSpace(id)) count++;
                    if (count == 0) return;
                    slotsChanged += count;
                    targets.Add(new RecommendationTarget { monster = monster, original = original });
                }

                if (includePlayer)
                    AddTarget(null, new List<string>(playerEquipmentUniqueIds));
                var monsters = Monsters;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                if (members != null && monsters != null)
                    foreach (var record in members)
                    {
                        if (record == null || string.IsNullOrWhiteSpace(record.uniqueId) ||
                            !seen.Add(record.uniqueId) ||
                            monsters.FindOwnedMonster(record.uniqueId) != record) continue;
                        AddTarget(record, record.equippedItemUniqueIds);
                    }

                if (targets.Count == 0)
                {
                    message = "解除する装備はありません。";
                    return 0;
                }

                foreach (var target in targets)
                {
                    var desired = new List<string>(target.original);
                    ClearEquippedSlots(desired);
                    SetRecommendedSlots(target, desired);
                }

                if (!save.SaveGame())
                {
                    foreach (var target in targets)
                        SetRecommendedSlots(target, target.original);
                    message = "保存に失敗したため装備を元に戻しました。";
                    return 0;
                }

                NotifyPresetEquipmentChanged();
                message = $"装備一括解除：{targets.Count}体・{slotsChanged}枠を解除しました。";
                return slotsChanged;
            }
            finally { recommending = false; }
        }

        private sealed class RecommendationTarget
        {
            public OwnedMonsterRecord monster;
            public List<string> original;
            public Rules.Target plan;
        }

        private int RecommendEquipment(bool includePlayer, IEnumerable<OwnedMonsterRecord> members,
            bool raid, out string message)
        {
            message = "装備を変更できません。";
            if (recommending) return 0;
            SaveManager save = GetComponent<SaveManager>();
            if (save == null || !save.IsInitialized)
            {
                message = "セーブが利用できないため装備は変更していません。";
                return 0;
            }

            recommending = true;
            try
            {
                MonsterCatalogSO catalog = MonsterCatalogSO.Load();
                var monsters = Monsters;
                var player = GetComponent<PlayerManager>();
                var skills = GetComponent<SkillProgressionManager>();
                var ownerIds = new HashSet<string>(StringComparer.Ordinal);
                var targets = new List<RecommendationTarget>();
                if (includePlayer && player != null && player.BaseStats != null)
                    targets.Add(BuildRecommendationTarget(null, player, catalog, skills, false));
                if (members != null && monsters != null && catalog != null)
                    foreach (var record in members)
                    {
                        if (record == null || string.IsNullOrWhiteSpace(record.uniqueId) ||
                            !ownerIds.Add(record.uniqueId) ||
                            monsters.FindOwnedMonster(record.uniqueId) != record ||
                            catalog.GetMonster(record.monsterId)?.baseStats == null) continue;
                        targets.Add(BuildRecommendationTarget(record, player, catalog, skills, raid));
                    }

                if (targets.Count == 0)
                {
                    message = "おすすめ装備を付ける対象がいません。";
                    return 0;
                }

                // Snapshot ownership once, including every non-target monster.
                // Even obsolete duplicated entries cannot become free while
                // another owner still holds their ID.
                var occupied = new Dictionary<string,int>(StringComparer.Ordinal);
                foreach (string id in playerEquipmentUniqueIds) Rules.AddOccupied(occupied, id);
                if (monsters != null)
                    foreach (var monster in monsters.OwnedMonsters)
                        if (monster?.equippedItemUniqueIds != null)
                            foreach (string id in monster.equippedItemUniqueIds) Rules.AddOccupied(occupied, id);

                // Existing preset definitions must remain useful. Never
                // automatically equip an item recorded for a different owner.
                var reservations = new Dictionary<string,string>(StringComparer.Ordinal);
                var presets = GetComponent<PartyPresetManager>()?.Capture();
                if (presets != null)
                    foreach (var preset in presets)
                    {
                        ReserveRecommendationActor(reservations, preset.player);
                        if (preset.members != null)
                            foreach (var actor in preset.members)
                                ReserveRecommendationActor(reservations, actor);
                    }

                // Compute each physical item's scaled data (including enhancement,
                // reforge, random options) only once, not per owner/slot comparison.
                var items = new Dictionary<string,Rules.Item>(StringComparer.Ordinal);
                foreach (var item in inventory)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.uniqueId) ||
                        items.ContainsKey(item.uniqueId) || GetEquipmentDefinition(item.equipmentId) == null) continue;
                    items[item.uniqueId] = new Rules.Item
                    {
                        id = item.uniqueId,
                        keepIfEquipped = item.isLocked || item.isFavorite,
                        values = RecommendationValues(item)
                    };
                }

                var plans = new List<Rules.Target>(targets.Count);
                foreach (var target in targets) plans.Add(target.plan);
                if (!Rules.Plan(plans, items, occupied, reservations))
                {
                    message = "現在よりおすすめ度が高い空き装備はありません。";
                    return 0;
                }

                var changedTargets = new List<RecommendationTarget>();
                int slotsChanged = 0;
                foreach (var target in targets)
                {
                    int changed = 0;
                    for (int i = 0; i < MaxEquipmentSlots; i++)
                    {
                        string old = target.original != null && i < target.original.Count
                            ? target.original[i] : string.Empty;
                        if ((old ?? string.Empty) != (target.plan.slots[i] ?? string.Empty)) changed++;
                    }
                    if (changed == 0) continue;
                    slotsChanged += changed;
                    changedTargets.Add(target);
                    var desired = target.original != null
                        ? new List<string>(target.original) : new List<string>();
                    while (desired.Count < MaxEquipmentSlots) desired.Add(string.Empty);
                    for (int i = 0; i < MaxEquipmentSlots; i++)
                        desired[i] = target.plan.slots[i] ?? string.Empty;
                    SetRecommendedSlots(target, desired);
                }

                if (slotsChanged == 0)
                {
                    message = "装備は変更されませんでした。";
                    return 0;
                }

                // Persist the whole assignment atomically before notifying
                // actors, rather than re-calculating equipment one slot at a time.
                if (!save.SaveGame())
                {
                    foreach (var target in changedTargets)
                        SetRecommendedSlots(target, target.original);
                    message = "保存に失敗したため装備を元に戻しました。";
                    return 0;
                }

                NotifyPresetEquipmentChanged();
                message = $"おすすめ装備：{changedTargets.Count}体・{slotsChanged}枠を更新しました。";
                if (changedTargets.Count == 1 && changedTargets[0].monster == null)
                    message = $"主人公のおすすめ装備：{slotsChanged}枠を更新しました。";
                return slotsChanged;
            }
            finally { recommending = false; }
        }

        private void SetRecommendedSlots(RecommendationTarget target, List<string> slots)
        {
            if (target.monster == null)
            {
                playerEquipmentUniqueIds.Clear();
                if (slots != null) playerEquipmentUniqueIds.AddRange(slots);
            }
            else target.monster.equippedItemUniqueIds = slots;
        }

        private static void ReserveRecommendationActor(Dictionary<string,string> reservations, PartyPresetActor actor)
        {
            if (actor?.equipmentIds == null) return;
            foreach (string id in actor.equipmentIds)
                Rules.Reserve(reservations, id, actor.ownerId);
        }

        private RecommendationTarget BuildRecommendationTarget(OwnedMonsterRecord record,
            PlayerManager player, MonsterCatalogSO catalog, SkillProgressionManager skills, bool raid)
        {
            bool isPlayer = record == null;
            MonsterSO species = isPlayer ? player.ReincarnationSpecies : catalog.GetMonster(record.monsterId);
            TitleSO title = isPlayer ? null : catalog.GetTitle(record.titleId);
            CharacterStats raw = isPlayer ? player.BaseStats : species.baseStats;
            CharacterStats basis = isPlayer
                ? StatCalculator.CalculateStats(raw, 1, new MonsterIndividualValues())
                : StatCalculator.CalculateOwnedMonsterStats(species, record, title, null,
                    Monsters.PartyMonsterUniqueIds.Contains(record.uniqueId));
            string owner = isPlayer ? "player" : record.uniqueId;
            double Passive(SkillPassiveType kind) => (skills?.PassiveValue(owner, kind) ?? 0d) / 100d;
            double all = Passive(SkillPassiveType.AllResistance);
            var rawRes = raw.resistances;
            var titleRes = title?.modifiers?.resistanceBonus;
            var profile = new Rules.Profile
            {
                ranged = skills?.Ranged(owner, species != null && species.attackType == MonsterAttackType.Ranged)
                    ?? (species != null && species.attackType == MonsterAttackType.Ranged),
                raid = raid,
                hp = basis.maxHp, mp = basis.maxMp, attack = basis.attack, magic = basis.magic,
                defense = basis.defense, magicDefense = basis.magicDefense,
                criticalRate = basis.criticalRate, criticalMultiplier = basis.criticalMultiplier,
                criticalRatePassive = Passive(SkillPassiveType.CriticalRate),
                criticalMultiplierPassive = Passive(SkillPassiveType.CriticalMultiplier),
                baseResistances = new Rules.Values
                {
                    fire=(rawRes?.fire ?? 0f)+(titleRes?.fire ?? 0f),
                    water=(rawRes?.water ?? 0f)+(titleRes?.water ?? 0f),
                    wind=(rawRes?.wind ?? 0f)+(titleRes?.wind ?? 0f),
                    lightning=(rawRes?.lightning ?? 0f)+(titleRes?.lightning ?? 0f),
                    light=(rawRes?.light ?? 0f)+(titleRes?.light ?? 0f),
                    dark=(rawRes?.dark ?? 0f)+(titleRes?.dark ?? 0f)
                },
                passiveResistances = new Rules.Values
                {
                    fire=all+Passive(SkillPassiveType.FireResistance), water=all+Passive(SkillPassiveType.WaterResistance),
                    wind=all+Passive(SkillPassiveType.WindResistance), lightning=all+Passive(SkillPassiveType.LightningResistance),
                    light=all+Passive(SkillPassiveType.LightResistance), dark=all+Passive(SkillPassiveType.DarkResistance)
                }
            };
            List<string> original = isPlayer ? new List<string>(playerEquipmentUniqueIds) : record.equippedItemUniqueIds;
            var plan = new Rules.Target { owner = owner, profile = profile };
            for (int i = 0; i < MaxEquipmentSlots; i++)
                plan.slots[i] = original != null && i < original.Count ? original[i] : string.Empty;
            return new RecommendationTarget { monster = record, original = original, plan = plan };
        }

        private Rules.Values RecommendationValues(EquipmentRecord item)
        {
            var m = GetScaledModifiers(item);
            var r = m.resistanceBonus;
            var v = new Rules.Values
            {
                hp=m.maxHp, mp=m.maxMp, attack=m.attack, magic=m.magic, defense=m.defense,
                magicDefense=m.magicDefense, criticalRate=m.criticalRate, criticalMultiplier=m.criticalMultiplier,
                move=m.moveSpeed, speed=m.attackSpeed, range=m.attackRange, drop=m.dropRateBonus,
                fire=r?.fire ?? 0f, water=r?.water ?? 0f, wind=r?.wind ?? 0f,
                lightning=r?.lightning ?? 0f, light=r?.light ?? 0f, dark=r?.dark ?? 0f
            };
            if (item.dropOptions != null)
                foreach (var option in item.dropOptions)
                {
                    double p = option.percent / 100d;
                    // HP and resistance options are already contained in GetScaledModifiers.
                    switch (option.kind)
                    {
                        case EquipmentOptionKind.Melee: v.melee += p; break;
                        case EquipmentOptionKind.MagicShot: v.shot += p; break;
                        case EquipmentOptionKind.Weakness: v.weakness += p; break;
                        case EquipmentOptionKind.BossDamage: v.boss += p; break;
                        case EquipmentOptionKind.BossGuard: v.guard += p; break;
                        case EquipmentOptionKind.HealingReceived: v.receivedHealing += p; break;
                        case EquipmentOptionKind.Material: v.material += p; break;
                        case EquipmentOptionKind.DungeonMaterial: v.dungeonMaterial += p; break;
                        case EquipmentOptionKind.Experience: v.experience += p; break;
                        case EquipmentOptionKind.SkillHealing: v.skillHealing += p; break;
                        case EquipmentOptionKind.SkillMp: v.skillMp += p; break;
                    }
                }
            return v;
        }
    }
}
