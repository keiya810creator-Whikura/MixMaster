using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed class SkillProgressionManager : MonoBehaviour
    {
        public static SkillProgressionManager Instance { get; private set; }
        public const int SlotCount = 5;
        private static readonly string[] StartingPlayerSkills = { "100008", "100000", "100025" };
        private static readonly string[] LegacyStartingPlayerSkills = { "10208", "10200", "10225" };
        private SkillSaveData data = new SkillSaveData();
        private readonly SkillFavorites favorites = new SkillFavorites();
        // The serialized list keeps its existing save format; gameplay lookups use the first entry per owner.
        private readonly Dictionary<string, SkillLoadout> loadoutsByOwner =
            new Dictionary<string, SkillLoadout>(StringComparer.Ordinal);
        private readonly Dictionary<(string owner, string skill), SkillEnhancement> enhancements =
            new Dictionary<(string owner, string skill), SkillEnhancement>();
        private readonly Dictionary<string, Dictionary<string,float>> runtimeCooldowns = new Dictionary<string,Dictionary<string,float>>();
        public Dictionary<string,float> Cooldowns(string owner)
        {
            if (!runtimeCooldowns.TryGetValue(owner,out var times)) { times=new Dictionary<string,float>();runtimeCooldowns[owner]=times; }
            return times;
        }
        public SkillCatalogSO Catalog { get; private set; }
        public event Action Changed;
        private bool pending;
        private bool saveMigratedSkills;
        private float saveAt;
        public int Revision { get; private set; }
        private static readonly int PassiveTypeCount = ((SkillPassiveType[])Enum.GetValues(typeof(SkillPassiveType))).Length;
        private sealed class PassiveSummary
        {
            public int frame = -1, revision = -1, attackStyle = -1;
            public bool affectsStats;
            public readonly double[] values = new double[PassiveTypeCount];
            public readonly HashSet<string> seen = new HashSet<string>();
        }
        private readonly Dictionary<string, PassiveSummary> passiveSummaries = new Dictionary<string, PassiveSummary>();
        // Do not create an empty five-slot loadout or per-owner summary merely to read an unconfigured passive.
        private readonly PassiveSummary emptyPassiveSummary = new PassiveSummary();
        private void Awake() { Instance = this; Catalog = SkillCatalogSO.Load(); }
        private void OnDestroy() { if (Instance == this) Instance = null; }
        private void Update()
        {
            if (!pending || Time.unscaledTime < saveAt) return;
            var save = GetComponent<SaveManager>();
            pending = save != null && !save.SaveGame(); saveAt = Time.unscaledTime + 1;
        }
        public void NotifyChanged() { Revision++; pending = true; saveAt = Time.unscaledTime + 0.35f; Changed?.Invoke(); }
        private OwnedMonsterRecord Record(string owner) => GetComponent<MonsterManager>()?.FindOwnedMonster(owner);
        public IReadOnlyList<SkillSO> Available(string owner)
        {
            if (Catalog == null) return Array.Empty<SkillSO>();
            if (owner == "player")
            {
                var p = GetComponent<PlayerManager>();
                if (p == null) return Array.Empty<SkillSO>();
                var playerSkills = new List<SkillSO>(ReincarnationSkills(p.ReincarnationSpecies, Catalog));
                foreach (string id in data.playerLearned)
                {
                    var skill = Catalog.Get(id);
                    if (skill != null && !playerSkills.Contains(skill)) playerSkills.Add(skill);
                }
                return playerSkills;
            }
            var record = Record(owner);
            var monster = record != null ? MonsterCatalogSO.Load()?.GetMonster(record.monsterId) : null;
            var available = new List<SkillSO>();
            if (monster != null)
                available.AddRange(ReincarnationSkills(monster, Catalog));
            if (record?.innateGenericSkillIds != null)
                foreach (string id in record.innateGenericSkillIds)
                {
                    var skill = Catalog.Get(id);
                    if (skill != null && !available.Contains(skill)) available.Add(skill);
                }
            if(record?.inheritedSkillIds!=null)foreach(var id in record.inheritedSkillIds){var s=Catalog.Get(id);if(s!=null&&!available.Contains(s))available.Add(s);}
            if(record?.learnedSkillIds!=null)foreach(var id in record.learnedSkillIds){var s=Catalog.Get(id);if(s!=null&&!available.Contains(s))available.Add(s);}
            return available;
        }
        // Previewing a book and learning after reincarnation share the same pool.
        // Enemy-only skills are intentionally outside this list.
        public static IReadOnlyList<SkillSO> ReincarnationSkills(MonsterSO species, SkillCatalogSO catalog)
        {
            if (catalog == null) return Array.Empty<SkillSO>();
            if (species != null && catalog.UsesMonsterSkillDistribution)
            {
                var signature = catalog.GetMonsterSignature(species.monsterId);
                var signaturePassive = catalog.GetMonsterSignaturePassive(species.monsterId);
                if (signature != null && signaturePassive != null) return new[] { signature, signaturePassive };
                if (signature != null) return new[] { signature };
                if (signaturePassive != null) return new[] { signaturePassive };
            }
            return (IReadOnlyList<SkillSO>)(species != null ? species.availableSkills : catalog.humanSkills)
                ?? Array.Empty<SkillSO>();
        }
        internal void InitializeStartingPlayerSkills()
        {
            // This code can ship ahead of the optional table import.
            var startingSkills = Catalog?.UsesExpandedGenericIds == true ? StartingPlayerSkills : LegacyStartingPlayerSkills;
            for (int slotIndex = 0; slotIndex < startingSkills.Length; slotIndex++)
            {
                string id = startingSkills[slotIndex];
                var skill = Catalog?.Get(id);
                if (skill == null || !skill.executable || skill.distribution != SkillDistribution.MonsterGeneric ||
                    data.playerLearned.Contains(id)) continue;
                data.playerLearned.Add(id);
                SetSlot("player", slotIndex, new SkillSlot { skillId = id, trigger = SkillTrigger.Manual });
            }
        }

        internal void AssignInnateSkillCandidates(OwnedMonsterRecord monster)
        {
            if (Catalog == null || !Catalog.UsesMonsterSkillDistribution ||
                Catalog.GetMonsterSignature(monster.monsterId) == null ||
                monster.innateGenericSkillIds?.Count > 0) return;

            var pool = Catalog.GenericMonsterSkills;
            int first = UnityEngine.Random.Range(0, pool.Count);
            int second = UnityEngine.Random.Range(0, pool.Count - 1);
            if (second >= first) second++;
            monster.innateGenericSkillIds = new List<string> { pool[first].skillId, pool[second].skillId };
        }

        internal void UpgradeMonsterSkillDistribution(GameSaveData save)
        {
            Catalog ??= SkillCatalogSO.Load();
            if (Catalog == null || !Catalog.UsesMonsterSkillDistribution ||
                save.skills?.usesMonsterSkillDistribution == true) return;

            // The replacement sheet reuses numeric IDs, so the previous
            // learned IDs and equipped slots cannot identify the old effects.
            save.skills = new SkillSaveData { usesMonsterSkillDistribution = true };
            saveMigratedSkills = true;
            save.playerSkillPoints = ReincarnationRules.TotalSkillPoints(save.playerSkillPoints, save.playerSpentSkillPoints);
            save.playerSpentSkillPoints = 0;
            if (save.monsters != null)
                foreach (var monster in save.monsters)
                {
                    if (monster == null) continue;
                    monster.skillPoints = ReincarnationRules.TotalSkillPoints(monster.skillPoints, monster.spentSkillPoints);
                    monster.spentSkillPoints = 0;
                    monster.learnedSkillIds = new List<string>();
                    monster.inheritedSkillIds = new List<string>();
                    AssignInnateSkillCandidates(monster);
                }
            if (save.partyPresets != null)
                foreach (var preset in save.partyPresets)
                    foreach (var actor in PartyPresetData.Actors(preset))
                    {
                        actor.skills = new List<SkillSlot>(SlotCount);
                        for (int i = 0; i < SlotCount; i++) actor.skills.Add(new SkillSlot());
                    }
        }

        internal void UpgradeSavedGenericSkillIds(GameSaveData save)
        {
            if (Catalog?.UsesExpandedGenericIds == true && SkillIdRules.UpgradeSavedGenericIds(save))
                saveMigratedSkills = true;
        }

        // Run on the saved snapshot after legacy skill-ID migration and before
        // restoring the player/monsters. Clamping a rank and transferring its
        // refundable spent SP happen in the same save, so reloading cannot pay
        // the refund again. Invalid/orphan/duplicate ranks are not refundable.
        internal void NormalizeSavedEnhancementCaps(GameSaveData save)
        {
            Catalog ??= SkillCatalogSO.Load();
            if (Catalog == null || save?.skills?.enhancements == null) return;
            var owners = new Dictionary<string, OwnedMonsterRecord>(StringComparer.Ordinal);
            if (save.monsters != null)
                foreach (var monster in save.monsters)
                    if (monster != null && !string.IsNullOrEmpty(monster.uniqueId))
                        owners.TryAdd(monster.uniqueId, monster);
            var seen = new HashSet<(string owner, string skill)>();
            foreach (var entry in save.skills.enhancements)
            {
                if (entry == null || entry.rank <= 0 ||
                    string.IsNullOrEmpty(entry.ownerId) || string.IsNullOrEmpty(entry.skillId)) continue;
                bool isPlayer = entry.ownerId == "player";
                OwnedMonsterRecord monster = null;
                if (isPlayer)
                {
                    if (save.skills.playerLearned?.Contains(entry.skillId) != true) continue;
                }
                else if (!owners.TryGetValue(entry.ownerId, out monster) ||
                    monster.learnedSkillIds?.Contains(entry.skillId) != true) continue;
                if (!seen.Add((entry.ownerId, entry.skillId))) continue;

                SkillSO skill = Catalog.Get(entry.skillId);
                if (skill == null) continue;
                int maximum = SkillEnhancementRules.MaximumRank(skill);
                if (entry.rank <= maximum) continue;

                long excess = SkillUpgradeBatchRules.TotalCost(skill.skillPointCost, maximum,
                    entry.rank - maximum);
                int available = isPlayer ? save.playerSkillPoints : monster.skillPoints;
                int spent = isPlayer ? save.playerSpentSkillPoints : monster.spentSkillPoints;
                int refund = SkillUpgradeBatchRules.RefundExcess(available, spent, excess);
                if (refund > 0)
                {
                    if (isPlayer)
                    {
                        save.playerSkillPoints = Math.Max(0, available) + refund;
                        save.playerSpentSkillPoints = spent - refund;
                    }
                    else
                    {
                        monster.skillPoints = Math.Max(0, available) + refund;
                        monster.spentSkillPoints = spent - refund;
                    }
                }
                entry.rank = maximum;
                saveMigratedSkills = true;
            }
        }

        public bool IsFavorite(string id) => favorites.Contains(id);

        // UI-only state: do not invalidate combat caches or rebuild loadouts when a bookmark changes.
        public bool ToggleFavorite(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || Catalog?.Get(id)?.executable != true || !favorites.Toggle(id)) return false;
            pending = true;
            saveAt = Time.unscaledTime + .35f;
            return true;
        }

        public bool Learned(string owner, string id) => owner == "player" ? data.playerLearned.Contains(id) : Record(owner)?.learnedSkillIds?.Contains(id) == true;
        public int Points(string owner) => owner == "player" ? GetComponent<PlayerManager>().SkillPoints : Record(owner)?.skillPoints ?? 0;
        public bool Learn(string owner, string id, out string message)
        {
            message = "習得できません。";
            var skill = Catalog != null ? Catalog.Get(id) : null;
            bool available = false;
            foreach (var s in Available(owner)) if (s == skill) available = true;
            if (skill == null || !skill.executable || !available || Learned(owner, id)) return false;
            var record = Record(owner); var p = GetComponent<PlayerManager>();
            int level = owner == "player" ? p.Level : record?.level ?? 0;
            if (level < skill.requiredLevel) { message = "必要レベルに達していません。"; return false; }
            if (Points(owner) < skill.skillPointCost) { message = "スキルポイントが足りません。"; return false; }
            if (owner == "player") { if (!p.TrySpendSkillPoints(skill.skillPointCost)) return false; data.playerLearned.Add(id); }
            else { record.skillPoints -= skill.skillPointCost; record.spentSkillPoints = ReincarnationRules.TotalSkillPoints(record.spentSkillPoints, skill.skillPointCost); record.learnedSkillIds ??= new List<string>(); record.learnedSkillIds.Add(id); }
            NotifyChanged(); message = skill.displayName + "を習得しました。"; return true;
        }
        public int EnhancementRank(string owner, string skillId)
        {
            if (string.IsNullOrEmpty(owner) || string.IsNullOrEmpty(skillId) ||
                !enhancements.TryGetValue((owner, skillId), out var enhancement)) return 0;
            // All ranks through the passive cap are already safe: avoid a
            // catalog lookup on the common combat hot path.
            return enhancement.rank <= SkillUpgradeBatchRules.PassiveMaximumRank
                ? Math.Max(0, enhancement.rank)
                : SkillEnhancementRules.ClampRank(Catalog?.Get(skillId), enhancement.rank);
        }

        public bool Enhance(string owner, string id, out string message) =>
            Enhance(owner, id, 1, out message);

        public bool Enhance(string owner, string id, int requested, out string message, bool saveImmediately = true)
        {
            var skill = Catalog?.Get(id);
            if (skill == null || !Learned(owner, id))
            {
                message = "習得済みのスキルだけ強化できます。";
                return false;
            }
            if (!SkillEnhancementRules.CanEnhance(skill))
            {
                message = "強化できる効果値がありません。";
                return false;
            }

            int rank = EnhancementRank(owner, id);
            int maximum = SkillEnhancementRules.MaximumRank(skill);
            if (rank >= maximum)
            {
                message = $"強化上限（+{maximum}）に達しています。";
                return false;
            }
            int count = SkillUpgradeBatchRules.AffordableCount(skill.skillPointCost, rank, Points(owner), requested, maximum, out int points);
            if (count <= 0)
            {
                message = "スキルポイントが足りません。";
                return false;
            }

            if (owner == "player")
            {
                if (!GetComponent<PlayerManager>().TrySpendSkillPoints(points))
                {
                    message = "スキルポイントが足りません。";
                    return false;
                }
            }
            else
            {
                var record = Record(owner);
                record.skillPoints -= points;
                record.spentSkillPoints = ReincarnationRules.TotalSkillPoints(record.spentSkillPoints, points);
            }

            if (!enhancements.TryGetValue((owner, id), out var enhancement))
            {
                enhancement = new SkillEnhancement { ownerId = owner, skillId = id };
                enhancements.Add((owner, id), enhancement);
                data.enhancements.Add(enhancement);
            }
            enhancement.rank = rank + count;

            NotifyChanged();
            if (saveImmediately) FlushEnhancementSave();
            message = $"{skill.displayName}を +{enhancement.rank:N0} に強化しました。";
            return true;
        }

        internal void FlushEnhancementSave()
        {
            var save = GetComponent<SaveManager>();
            if (pending && save != null && save.SaveGame()) pending = false;
        }

        internal bool TryGetExistingLoadout(string owner, out SkillLoadout result)
        {
            result = null;
            return !string.IsNullOrEmpty(owner) && loadoutsByOwner.TryGetValue(owner, out result);
        }

        public SkillLoadout Loadout(string owner)
        {
            if (string.IsNullOrEmpty(owner))
            {
                var empty = new SkillLoadout { ownerId = owner };
                for (int i = 0; i < SlotCount; i++) empty.slots.Add(new SkillSlot());
                return empty;
            }
            if (!loadoutsByOwner.TryGetValue(owner, out var result))
            {
                result = new SkillLoadout { ownerId = owner };
                loadoutsByOwner.Add(owner, result);
                data.loadouts.Add(result);
            }
            result.slots ??= new List<SkillSlot>();
            while (result.slots.Count < SlotCount) result.slots.Add(new SkillSlot());
            return result;
        }
        public void SetSlot(string owner, int index, SkillSlot slot)
        {
            if (index < 0 || index >= SlotCount || slot == null || (!string.IsNullOrEmpty(slot.skillId) && !Learned(owner, slot.skillId))) return;
            if(owner!="player"&&slot.trigger==SkillTrigger.Manual)slot.trigger=SkillTrigger.Ready;
            var l = Loadout(owner);
            for (int i = 0; i < l.slots.Count; i++) if (i != index && l.slots[i].skillId == slot.skillId) l.slots[i] = new SkillSlot();
            l.slots[index] = slot; l.revision++; NotifyChanged();
        }

        public List<SkillSlot> PreviewAutoSetup(string owner, SkillSetupProfile profile)
        {
            var learned = new List<SkillSO>();
            foreach (var skill in Available(owner))
                if (skill != null && Learned(owner, skill.skillId)) learned.Add(skill);
            return SkillAutoSetup.Build(learned, profile);
        }

        public bool ApplyAutoSetup(string owner, IReadOnlyList<SkillSlot> slots, out string message)
        {
            if ((owner != "player" && Record(owner) == null) ||
                !ValidatePresetSkills(owner, slots, out message))
            { message = "設定対象または習得済みスキルを確認してください。"; return false; }
            var replacement = new List<SkillSlot>(SlotCount);
            foreach (var slot in slots)
            {
                var copy = PartyPresetData.CopySkill(slot);
                if (owner != "player" && copy.trigger == SkillTrigger.Manual) copy.trigger = SkillTrigger.Ready;
                replacement.Add(copy);
            }
            var loadout = Loadout(owner);
            loadout.slots = replacement;
            loadout.revision++;
            foreach (var actor in MixMaster.Combat.SkillActor.Active)
                if (actor != null && actor.OwnerId == owner) actor.CancelPresetCast();
            NotifyChanged();
            message = "スキルを一括設定しました。";
            return true;
        }

        internal bool ValidatePresetSkills(string owner, IReadOnlyList<SkillSlot> slots, out string error)
        {
            error = "スキル設定が不正です。";
            if (slots == null || slots.Count != SlotCount) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (SkillSlot slot in slots)
            {
                if (slot == null) return false;
                if (!Enum.IsDefined(typeof(SkillTrigger), slot.trigger) ||
                    !Enum.IsDefined(typeof(SkillTrigger), slot.andCondition) ||
                    float.IsNaN(slot.threshold) || float.IsInfinity(slot.threshold) || slot.threshold < 0f ||
                    float.IsNaN(slot.andThreshold) || float.IsInfinity(slot.andThreshold) || slot.andThreshold < 0f) return false;
                if (string.IsNullOrWhiteSpace(slot.skillId)) continue;
                SkillSO skill = Catalog != null ? Catalog.Get(slot.skillId) : null;
                if (skill == null || !skill.executable) { error = "スキルが見つかりません：" + slot.skillId; return false; }
                if (!Learned(owner, slot.skillId)) { error = "未習得のスキル：" + skill.displayName; return false; }
                if (!seen.Add(slot.skillId)) { error = "同じスキルが複数の枠に設定されています。"; return false; }
            }
            error = string.Empty;
            return true;
        }

        // Caller validates every owner before any of these silent mutations.
        // Keep learned skills, points and all runtime cooldown timestamps.
        internal bool ApplyPresetSkills(IReadOnlyList<PartyPresetActor> actors)
        {
            var changedOwners = new HashSet<string>(StringComparer.Ordinal);
            foreach (PartyPresetActor actor in actors)
            {
                SkillLoadout loadout = Loadout(actor.ownerId);
                var slots = new List<SkillSlot>(SlotCount);
                foreach (SkillSlot saved in actor.skills)
                {
                    SkillSlot slot = PartyPresetData.CopySkill(saved);
                    if (actor.ownerId != "player" && slot.trigger == SkillTrigger.Manual) slot.trigger = SkillTrigger.Ready;
                    slots.Add(slot);
                }
                bool changed = loadout.slots.Count != slots.Count;
                for (int i = 0; !changed && i < slots.Count; i++)
                {
                    SkillSlot a = loadout.slots[i], b = slots[i];
                    changed = a == null || a.skillId != b.skillId || a.trigger != b.trigger || a.threshold != b.threshold ||
                        a.andCondition != b.andCondition || a.andThreshold != b.andThreshold || a.priority != b.priority;
                }
                if (!changed) continue;
                loadout.slots = slots;
                loadout.revision++;
                changedOwners.Add(actor.ownerId);
            }
            foreach (var actor in MixMaster.Combat.SkillActor.Active)
                if (actor != null && changedOwners.Contains(actor.OwnerId)) actor.CancelPresetCast();
            return changedOwners.Count > 0;
        }
        public double PassiveValue(string owner, SkillPassiveType type)
        {
            if(string.IsNullOrEmpty(owner))return 0;
            int index = (int)type;
            var summary = GetPassiveSummary(owner);
            return index >= 0 && index < summary.values.Length ? summary.values[index] : 0;
        }
        public bool HasStatPassives(string owner) => !string.IsNullOrEmpty(owner) && GetPassiveSummary(owner).affectsStats;
        private PassiveSummary GetPassiveSummary(string owner)
        {
            if (!loadoutsByOwner.TryGetValue(owner, out var loadout))
                return emptyPassiveSummary;
            if (!passiveSummaries.TryGetValue(owner, out var result))
                passiveSummaries[owner] = result = new PassiveSummary();
            if (result.frame == Time.frameCount && result.revision == Revision) return result;
            result.frame = Time.frameCount; result.revision = Revision;
            result.attackStyle = -1; result.affectsStats = false;
            Array.Clear(result.values, 0, result.values.Length); result.seen.Clear();
            foreach(var slot in loadout.slots)
            {
                if(slot==null||string.IsNullOrEmpty(slot.skillId)||!Learned(owner,slot.skillId))continue;
                var skill=Catalog?.Get(slot.skillId);
                if(skill==null||skill.category!=SkillCategory.Passive||skill.passives==null)continue;
                bool first = result.seen.Add(slot.skillId);
                double multiplier = first ? SkillEnhancementRules.Multiplier(EnhancementRank(owner, slot.skillId)) : 1d;
                foreach(var p in skill.passives)
                {
                    if (p == null) continue;
                    int index = (int)p.type;
                    if (first && index >= 0 && index < result.values.Length) result.values[index] += SkillEnhancementRules.PassiveAmount(p, multiplier);
                    if (p.type == SkillPassiveType.Melee) result.attackStyle = 0;
                    if (p.type == SkillPassiveType.Ranged) result.attackStyle = 1;
                }
            }
            for (int i = (int)SkillPassiveType.MaxHp; i <= (int)SkillPassiveType.AllResistance; i++)
                if (i != (int)SkillPassiveType.EquipmentDrop && result.values[i] != 0) result.affectsStats = true;
            return result;
        }
        public static double PartyBonus(SkillPassiveType type)
        {
            var m=Instance;if(m==null)return 0;
            double total=m.PassiveValue("player",type);
            var monsters=m.GetComponent<MonsterManager>();
            if(monsters!=null)foreach(var id in monsters.PartyMonsterUniqueIds)total+=m.PassiveValue(id,type);
            return total;
        }
        // Last occupied slot wins if melee and ranged are both equipped.
        public bool Ranged(string owner,bool fallback)
        {
            if(string.IsNullOrEmpty(owner))return fallback;
            int style = GetPassiveSummary(owner).attackStyle;
            return style < 0 ? fallback : style == 1;
        }
        public List<string> InheritanceCandidates(string a,string b)
        {
            var result = new List<string>();
            foreach (string owner in new[] { a, b })
            {
                if (string.IsNullOrEmpty(owner)) continue;
                if (!loadoutsByOwner.TryGetValue(owner, out var loadout) || loadout.slots == null) continue;
                foreach (var slot in loadout.slots)
                    if (slot != null && !string.IsNullOrEmpty(slot.skillId) &&
                        Learned(owner, slot.skillId) && Catalog?.Get(slot.skillId) != null &&
                        !result.Contains(slot.skillId))
                        result.Add(slot.skillId);
            }
            return result;
        }
        public void Inherit(OwnedMonsterRecord child,List<string> candidates)
        {
            if (child == null || candidates == null || Catalog == null) return;
            child.inheritedSkillIds = CopyInheritedSkills(child.inheritedSkillIds);
            var pool = new List<string>();
            foreach (string id in candidates)
            {
                var skill = string.IsNullOrWhiteSpace(id) ? null : Catalog.Get(id);
                if (skill != null && skill.executable && !pool.Contains(id) && !child.inheritedSkillIds.Contains(id) &&
                    child.learnedSkillIds?.Contains(id) != true && child.innateGenericSkillIds?.Contains(id) != true &&
                    Catalog.GetMonsterSignature(child.monsterId) != skill &&
                    Catalog.GetMonsterSignaturePassive(child.monsterId) != skill)
                    pool.Add(id);
            }
            while (child.inheritedSkillIds.Count < 3 && pool.Count > 0)
            {
                int index = UnityEngine.Random.Range(0, pool.Count);
                child.inheritedSkillIds.Add(pool[index]); pool.RemoveAt(index);
            }
            NotifyChanged();
        }
        internal static List<string> CopyInheritedSkills(IReadOnlyList<string> source)
        {
            var result = new List<string>();
            if (source != null) foreach (string id in source)
            {
                if (!string.IsNullOrWhiteSpace(id) && !result.Contains(id)) result.Add(id);
                if (result.Count == 3) break;
            }
            return result;
        }
        internal void OnPlayerReincarnated()
        {
            runtimeCooldowns.Remove("player");
            MixMaster.Combat.SkillActor.PlayerActor?.ResetTransient();
            NotifyChanged();
        }
        // Called only after MonsterManager has permanently removed the owned record
        // (sale or consumed parent). Party/farm changes and preserved parents never come here.
        internal void ForgetRemovedOwner(string owner)
        {
            if (string.IsNullOrEmpty(owner) || owner == "player" || Record(owner) != null) return;
            if (loadoutsByOwner.Remove(owner))
                data.loadouts.RemoveAll(item => item != null && item.ownerId == owner);
            runtimeCooldowns.Remove(owner);
            passiveSummaries.Remove(owner);
        }

        // Ownership is authoritative once the game restores its monsters. If the manager
        // is absent (e.g. isolated preview/test), retain all owner data rather than guessing.
        private static bool MissingOwner(MonsterManager monsters, string owner) =>
            monsters != null && owner != "player" && monsters.FindOwnedMonster(owner) == null;

        public SkillSaveData Capture()
        {
            // Clean old saves with orphaned loadouts from sold/consumed monsters. The live
            // save's protagonist and every still-owned monster (inventory, party, farm) stay intact.
            var monsters = GetComponent<MonsterManager>();
            data.loadouts.RemoveAll(item =>
            {
                if (item == null || string.IsNullOrEmpty(item.ownerId)) return true;
                if (!MissingOwner(monsters, item.ownerId)) return false;
                loadoutsByOwner.Remove(item.ownerId);
                runtimeCooldowns.Remove(item.ownerId);
                passiveSummaries.Remove(item.ownerId);
                return true;
            });
            if (Catalog != null && Catalog.UsesMonsterSkillDistribution)
                data.usesMonsterSkillDistribution = true;
            if (Catalog?.UsesExpandedGenericIds == true)
                data.usesExpandedGenericIds = true;
            data.enhancements.RemoveAll(entry =>
            {
                if (entry.ownerId == "player" || Record(entry.ownerId) != null) return false;
                enhancements.Remove((entry.ownerId, entry.skillId));
                return true;
            });
            data.favoriteSkillIds = favorites.Capture();
            return JsonUtility.FromJson<SkillSaveData>(JsonUtility.ToJson(data));
        }
        public void Restore(SkillSaveData saved)
        {
            Revision++; passiveSummaries.Clear();
            foreach(var actor in MixMaster.Combat.SkillActor.Active)if(actor!=null)actor.ResetTransient();
            data = saved == null ? new SkillSaveData() : JsonUtility.FromJson<SkillSaveData>(JsonUtility.ToJson(saved));
            data.playerLearned ??= new List<string>(); data.loadouts ??= new List<SkillLoadout>();
            favorites.Restore(data.favoriteSkillIds);
            enhancements.Clear();
            data.enhancements ??= new List<SkillEnhancement>();
            data.enhancements.RemoveAll(entry =>
            {
                if (entry == null || entry.rank <= 0 || string.IsNullOrEmpty(entry.ownerId) ||
                    string.IsNullOrEmpty(entry.skillId) || !Learned(entry.ownerId, entry.skillId)) return true;
                return !enhancements.TryAdd((entry.ownerId, entry.skillId), entry);
            });
            runtimeCooldowns.Clear();
            loadoutsByOwner.Clear();
            var monsters = GetComponent<MonsterManager>();
            // Keep first-match semantics for any historical duplicate entries.
            data.loadouts.RemoveAll(l => l == null || string.IsNullOrEmpty(l.ownerId) || MissingOwner(monsters, l.ownerId));
            foreach (var l in data.loadouts)
            {
                loadoutsByOwner.TryAdd(l.ownerId, l);
                l.slots ??= new List<SkillSlot>();
                if (l.slots.Count > SlotCount) l.slots.RemoveRange(SlotCount, l.slots.Count - SlotCount);
                for (int i = 0; i < l.slots.Count; i++)
                    if (l.slots[i] == null || !Learned(l.ownerId, l.slots[i].skillId)) l.slots[i] = new SkillSlot();
                foreach (var slot in l.slots)
                {
                    var skill=Catalog!=null?Catalog.Get(slot.skillId):null;
                    if(skill!=null)Cooldowns(l.ownerId)[slot.skillId]=Time.time+skill.cooldown;
                }
            }
            pending = saveMigratedSkills;
            saveMigratedSkills = false;
            if (pending) saveAt = Time.unscaledTime + .35f;
            Changed?.Invoke();
        }
    }
}
