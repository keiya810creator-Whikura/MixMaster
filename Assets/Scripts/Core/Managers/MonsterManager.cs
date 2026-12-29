using System;
using System.Collections.Generic;
using MixMaster.World;
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed class MonsterManager : MonoBehaviour
    {
        [SerializeField] private int maxPartySize = 3;
        [SerializeField] private PartyCombatOrder partyCombatOrder =
            PartyCombatOrder.Individual;

        public const int IndividualValueCount = 11;
        private const int StarterMonsterLevel = 3;
        private static readonly string[] StarterMonsterIds = { "MON_001", "MON_002", "MON_003" };

        public bool AutoSellEnabled { get; private set; }
        public bool AutoSellUntitled { get; private set; }
        public bool AutoSellSkipConfirmation { get; private set; }
        public void SetAutoSellSkipConfirmation(bool enabled) => AutoSellSkipConfirmation = enabled;
        public int AutoSellIvThreshold { get; private set; } = 90;
        public int AutoSellRequiredStats { get; private set; } = 1;

        private readonly HashSet<string> autoSellMonsterIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> autoSellTitleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public int AutoSellMonsterCount => autoSellMonsterIds.Count;
        public int AutoSellTitleCount => autoSellTitleIds.Count;
        public bool IsAutoSellMonster(string id) => !string.IsNullOrWhiteSpace(id) && autoSellMonsterIds.Contains(id);
        public bool IsAutoSellTitle(string id) => !string.IsNullOrWhiteSpace(id) && autoSellTitleIds.Contains(id);

        public bool SetAutoSellMonster(string id, bool enabled) => SetAutoSellId(autoSellMonsterIds, id, enabled);
        public bool SetAutoSellTitle(string id, bool enabled) => SetAutoSellId(autoSellTitleIds, id, enabled);

        private static bool SetAutoSellId(HashSet<string> ids, string id, bool enabled)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            return enabled ? ids.Add(id) : ids.Remove(id);
        }

        public List<string> CaptureAutoSellMonsters() => CaptureAutoSellIds(autoSellMonsterIds);
        public List<string> CaptureAutoSellTitles() => CaptureAutoSellIds(autoSellTitleIds);

        private static List<string> CaptureAutoSellIds(HashSet<string> ids)
        {
            var result = new List<string>(ids);
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        public void RestoreAutoSellTargets(IEnumerable<string> monsterIds, IEnumerable<string> titleIds)
        {
            autoSellMonsterIds.Clear();
            autoSellTitleIds.Clear();
            if (monsterIds != null)
                foreach (string id in monsterIds) SetAutoSellMonster(id, true);
            if (titleIds != null)
                foreach (string id in titleIds) SetAutoSellTitle(id, true);
        }

        /// <summary>
        /// Rule changes affect future acquisitions only. A missing title can
        /// optionally override the IV requirement and trigger an immediate sale.
        /// </summary>
        public void SetAutoSellSettings(bool enabled, bool sellUntitled,
            int ivThreshold, int requiredStats)
        {
            AutoSellEnabled = enabled;
            AutoSellUntitled = sellUntitled;
            AutoSellIvThreshold = Mathf.Clamp(ivThreshold, 0, 100);
            AutoSellRequiredStats = Mathf.Clamp(requiredStats, 1,
                IndividualValueCount);
        }

        private bool ShouldAutoSell(OwnedMonsterRecord monster)
        {
            if (monster == null) return false;

            // Encyclopedia targets are independent of the ordinary auto-sale
            // switch. The acquisition bypass and validated sale still apply.
            if (IsAutoSellMonster(monster.monsterId) || IsAutoSellTitle(monster.titleId))
                return true;
            if (!AutoSellEnabled) return false;

            if (AutoSellUntitled &&
                string.IsNullOrWhiteSpace(monster.titleId))
                return true;

            MonsterIndividualValues iv = monster.individualValues;
            if (iv == null) return false; // Preserve unknown data.
            int threshold = AutoSellIvThreshold;
            int count = 0;
            if (iv.hp >= threshold) count++;
            if (iv.mp >= threshold) count++;
            if (iv.attack >= threshold) count++;
            if (iv.magic >= threshold) count++;
            if (iv.defense >= threshold) count++;
            if (iv.magicDefense >= threshold) count++;
            if (iv.criticalRate >= threshold) count++;
            if (iv.criticalMultiplier >= threshold) count++;
            if (iv.moveSpeed >= threshold) count++;
            if (iv.attackSpeed >= threshold) count++;
            if (iv.attackRange >= threshold) count++;
            return count < AutoSellRequiredStats;
        }

        private readonly HashSet<string> acquiredMonsterIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public event Action AcquisitionHistoryChanged;

        public bool HasAcquiredMonster(string monsterId) => acquiredMonsterIds.Contains(monsterId);

#if UNITY_EDITOR
        internal void EditorUnlockAcquisitionHistory(IEnumerable<string> ids)
        {
            bool changed = false;
            foreach (string id in ids)
                if (!string.IsNullOrWhiteSpace(id)) changed |= acquiredMonsterIds.Add(id);
            if (changed) AcquisitionHistoryChanged?.Invoke();
        }

        internal void EditorRaiseExperienceRecipientsToMaxLevel()
        {
            // An individual in both groups reaches the cap on the first visit,
            // so the second visit is a no-op. No per-kill allocation is necessary.
            void Raise(OwnedMonsterRecord monster)
            {
                if (monster == null) return;
                int gained = ExperienceProgression.MaxLevel - monster.level;
                if (gained <= 0) return;
                monster.level = ExperienceProgression.MaxLevel;
                monster.experience = 0L;
                monster.skillPoints = ReincarnationRules.TotalSkillPoints(monster.skillPoints, gained);
                MonsterLeveledUp?.Invoke(monster);
                MonsterExperienceChanged?.Invoke(monster);
            }
            for (int i = 0; i < partyMonsterUniqueIds.Count; i++) Raise(FindOwnedMonster(partyMonsterUniqueIds[i]));
            var farm = FarmMonsters;
            for (int i = 0; i < farm.Count; i++) Raise(farm[i]);
        }
#endif

        public List<string> CaptureAcquiredMonsters()
        {
            var ids = new List<string>(acquiredMonsterIds);
            ids.Sort(StringComparer.OrdinalIgnoreCase);
            return ids;
        }

        private readonly List<OwnedMonsterRecord> ownedMonsters = new List<OwnedMonsterRecord>();
        private readonly Dictionary<string, OwnedMonsterRecord> ownedById =
            new Dictionary<string, OwnedMonsterRecord>(StringComparer.Ordinal);
        private readonly List<string> partyMonsterUniqueIds = new List<string>();

        public const int MaxFarmSize = 20;
        public const int FarmPresetCount = 3;
        private RaidReception farmRaidReception;

        private readonly List<OwnedMonsterRecord>[] farms =
        {
            new List<OwnedMonsterRecord>(MaxFarmSize),
            new List<OwnedMonsterRecord>(MaxFarmSize),
            new List<OwnedMonsterRecord>(MaxFarmSize)
        };

        private bool farmTargetSavePending;
        private float farmTargetSaveAt;
        private void Update()
        {
            if (!farmTargetSavePending || Time.unscaledTime < farmTargetSaveAt) return;
            farmTargetSavePending = GetComponent<SaveManager>()?.SaveGame() != true;
            farmTargetSaveAt = Time.unscaledTime + 1f;
        }

        private readonly int[] farmTargetLevels = { BreedingManager.MinimumParentLevel, BreedingManager.MinimumParentLevel, BreedingManager.MinimumParentLevel };
        public int FarmTargetLevel(int index) => farmTargetLevels[Mathf.Clamp(index, 0, FarmPresetCount - 1)];
        public List<int> CaptureFarmTargets() => new List<int>(farmTargetLevels);

        public bool HasFarmNotification(OwnedMonsterRecord record) => record != null && record.farmStartLevel > 0 &&
            record.level >= FarmTargetLevel(record.farmPresetIndex) &&
            record.acknowledgedFarmTarget != FarmTargetLevel(record.farmPresetIndex);

        public int FarmNotificationCount(int index = -1)
        {
            int count = 0;
            for (int i = 0; i < farms.Length; i++)
            {
                if (index >= 0 && i != index) continue;
                foreach (var record in farms[i]) if (HasFarmNotification(record)) count++;
            }
            return count;
        }

        public bool SetFarmTargetLevel(int index, int level)
        {
            if (index < 0 || index >= FarmPresetCount || level < 1 || level > ExperienceProgression.MaxLevel) return false;
            if (farmTargetLevels[index] == level) return true;
            farmTargetLevels[index] = level;
            farmTargetSavePending = true;
            foreach (var record in farms[index]) record.acknowledgedFarmTarget = 0;
            FarmChanged?.Invoke();
            return true;
        }

        public void AcknowledgeFarmTargets(int index)
        {
            if (index < 0 || index >= FarmPresetCount) return;
            foreach (var record in farms[index])
                if (record.level >= FarmTargetLevel(index)) record.acknowledgedFarmTarget = FarmTargetLevel(index);
            farmTargetSavePending = true;
            FarmChanged?.Invoke();
        }

        public int ActiveFarmIndex { get; private set; }
        public int FarmLevel { get; private set; } = 1;
        public long RaidMaterials { get; private set; }
        public int ClearedRaidTiers { get; private set; }
        public const int RaidTierCount = 10;
        public int FarmExperienceRate => Math.Min(100, FarmProgression.ExperiencePercent(FarmLevel) +
            (int)Math.Min(100d, SkillProgressionManager.PartyBonus(SkillPassiveType.FarmExperience)));
        private int FarmExperienceTenths => Math.Min(1000, FarmExperienceRate * 10 +
            (int)(RegionDeliveryManager.Amount(DeliveryBonus.FarmExperience) * 10m));
        internal float EffectiveFarmExperienceRate => FarmExperienceTenths / 10f;
        public long FarmUpgradeCost
        {
            get
            {
                if (FarmLevel >= FarmProgression.MaxLevel) return 0L;
                if (farmRaidReception == null)
                    farmRaidReception = FindFirstObjectByType<RaidReception>(FindObjectsInactive.Include);

                int maxTier = RaidTierCount - 1;
                int reward = farmRaidReception != null ? farmRaidReception.GetReward(maxTier) :
                    FarmProgression.RaidReward(maxTier, FarmProgression.DefaultRaidMedalsPerTier);
                return FarmProgression.UpgradeCost(FarmLevel, reward);
            }
        }
        public IReadOnlyList<OwnedMonsterRecord> FarmMonsters => farms[ActiveFarmIndex];
        public IReadOnlyList<OwnedMonsterRecord> GetFarm(int index) => farms[index];
        public event Action FarmChanged;

        internal void RestoreFarmProgress(GameSaveData data)
        {
            farmTargetSavePending = false;
            ActiveFarmIndex = Mathf.Clamp(data.activeFarmIndex, 0, FarmPresetCount - 1);
            for (int i = 0; i < FarmPresetCount; i++)
                farmTargetLevels[i] = data.farmTargetLevels != null && i < data.farmTargetLevels.Count
                    ? Mathf.Clamp(data.farmTargetLevels[i], 1, ExperienceProgression.MaxLevel) : BreedingManager.MinimumParentLevel;
            FarmLevel = Mathf.Clamp(data.farmLevel, 1, FarmProgression.MaxLevel);
            RaidMaterials = Math.Max(0L, data.raidMaterials);
            ClearedRaidTiers = Mathf.Clamp(data.clearedRaidTiers, 0, RaidTierCount);
        }

        public bool SetActiveFarm(int index)
        {
            if (index < 0 || index >= FarmPresetCount || index == ActiveFarmIndex) return false;
            ActiveFarmIndex = index;
            FarmChanged?.Invoke();
            return true;
        }

        public bool TryUpgradeFarm()
        {
            long cost = FarmUpgradeCost;
            if (cost == 0 || RaidMaterials < cost) return false;
            RaidMaterials -= cost;
            FarmLevel++;
            FarmChanged?.Invoke();
            return true;
        }

        internal long CompleteRaid(int tier, int reward)
        {
            if (tier < 0 || tier >= RaidTierCount || tier > ClearedRaidTiers || reward <= 0) return 0L;
            long amount = RegionDeliveryManager.Instance?.ApplyRaidVictoryBonus(reward) ?? reward;
            long before = RaidMaterials;
            RaidMaterials = LongMath.SaturatingAdd(RaidMaterials, amount);
            ClearedRaidTiers = Math.Max(ClearedRaidTiers, tier + 1);
            FarmChanged?.Invoke();
            return RaidMaterials - before;
        }

        public bool SetFarmRegistration(string uniqueId, bool registered)
        {
            if (!ApplyFarmRegistration(uniqueId, registered)) return false;
            FarmChanged?.Invoke();
            return true;
        }

        // Use the same rules as individual registration, but notify listeners only
        // after all selected records have been processed.
        public int SetFarmRegistrationBatch(IEnumerable<string> uniqueIds, bool registered)
        {
            if (uniqueIds == null) return 0;
            int changed = 0;
            foreach (string id in uniqueIds)
            {
                if (registered && FarmMonsters.Count >= MaxFarmSize) break;
                if (ApplyFarmRegistration(id, registered)) changed++;
            }
            if (changed > 0) FarmChanged?.Invoke();
            return changed;
        }

        private bool ApplyFarmRegistration(string uniqueId, bool registered)
        {
            OwnedMonsterRecord monster = FindOwnedMonster(uniqueId);
            if (monster == null || registered == (monster.farmStartLevel > 0))
                return false;

            if (registered)
            {
                var farm = farms[ActiveFarmIndex];
                if (farm.Count >= MaxFarmSize) return false;
                monster.farmPresetIndex = ActiveFarmIndex;
                monster.farmStartLevel = monster.level;
                farm.Add(monster);
            }
            else
            {
                farms[monster.farmPresetIndex].Remove(monster);
                monster.farmStartLevel = 0;
            }
            monster.farmExperienceRemainder = 0;
            monster.farmExperienceThousandths = 0;
            monster.acknowledgedFarmTarget = 0;
            return true;
        }

        internal Action CaptureOfflineExperienceRollback()
        {
            var selected = new HashSet<OwnedMonsterRecord>(farms[ActiveFarmIndex]);
            foreach (string id in partyMonsterUniqueIds)
            {
                OwnedMonsterRecord monster = FindOwnedMonster(id);
                if (monster != null) selected.Add(monster);
            }
            var snapshots = new List<(OwnedMonsterRecord record, int level, long experience,
                int skillPoints, int remainder, int thousandths)>();
            foreach (OwnedMonsterRecord monster in selected)
                snapshots.Add((monster, monster.level, monster.experience, monster.skillPoints,
                    monster.farmExperienceRemainder, monster.farmExperienceThousandths));

            return () =>
            {
                foreach (var item in snapshots)
                {
                    bool levelChanged = item.record.level != item.level;
                    item.record.level = item.level;
                    item.record.experience = item.experience;
                    item.record.skillPoints = item.skillPoints;
                    item.record.farmExperienceRemainder = item.remainder;
                    item.record.farmExperienceThousandths = item.thousandths;
                    if (levelChanged) MonsterLeveledUp?.Invoke(item.record);
                    MonsterExperienceChanged?.Invoke(item.record);
                }
            };
        }

        public long AwardFarmExperience(long amount)
        {
            if (amount <= 0) return 0L;

            long awarded = 0L;
            int rate = FarmExperienceTenths;
            var farm = farms[ActiveFarmIndex];
            for (int i = farm.Count - 1; i >= 0; i--)
            {
                OwnedMonsterRecord monster = farm[i];
                if (monster.level >= ExperienceProgression.MaxLevel ||
                    partyMonsterUniqueIds.Contains(monster.uniqueId))
                    continue;

                long share = RegionDeliveryRules.FarmShare(amount, rate,
                    ref monster.farmExperienceRemainder, ref monster.farmExperienceThousandths);
                if (share > 0)
                {
                    AddExperience(monster.uniqueId, share);
                    awarded = Math.Max(awarded, share);
                }
            }
            return awarded;
        }

        public IReadOnlyList<OwnedMonsterRecord> OwnedMonsters => ownedMonsters;
        public IReadOnlyList<string> PartyMonsterUniqueIds => partyMonsterUniqueIds;
        public int MaxPartySize => Mathf.Clamp(maxPartySize, 1, 3);
        public PartyCombatOrder CurrentPartyCombatOrder => partyCombatOrder;
        public event Action<PartyCombatOrder> PartyCombatOrderChanged;

        public void SetPartyCombatOrder(PartyCombatOrder order)
        {
            if (!Enum.IsDefined(typeof(PartyCombatOrder), order) ||
                partyCombatOrder == order)
                return;

            partyCombatOrder = order;
            PartyCombatOrderChanged?.Invoke(order);
        }

        // Called during load, including old saves with no order field.
        public void RestorePartyCombatOrder(PartyCombatOrder order)
        {
            if (!Enum.IsDefined(typeof(PartyCombatOrder), order))
                order = PartyCombatOrder.Individual;

            partyCombatOrder = order;
            PartyCombatOrderChanged?.Invoke(order);
        }

        public MonsterCombatBehavior GetEffectiveCombatBehavior(
            OwnedMonsterRecord record)
        {
            if (partyCombatOrder == PartyCombatOrder.Individual)
                return record != null
                    ? record.combatBehavior
                    : MonsterCombatBehavior.HostileEnemies;

            switch (partyCombatOrder)
            {
                case PartyCombatOrder.HostileEnemies:
                    return MonsterCombatBehavior.HostileEnemies;
                case PartyCombatOrder.AutoHunt:
                    return MonsterCombatBehavior.AutoHunt;
                case PartyCombatOrder.NoAttack:
                    return MonsterCombatBehavior.NoAttack;
                case PartyCombatOrder.OwnAttackRange:
                    return MonsterCombatBehavior.OwnAttackRange;
                default:
                    return MonsterCombatBehavior.PlayerAttackRange;
            }
        }

        public event Action<OwnedMonsterRecord> MonsterObtained;
        public event Action<OwnedMonsterRecord> MonsterExperienceChanged;
        public event Action<OwnedMonsterRecord> MonsterLeveledUp;
        public event Action<OwnedMonsterRecord> MonsterIntimacyChanged;
        public event Action<OwnedMonsterRecord> MonsterIntimacyLeveledUp;
        public event Action<OwnedMonsterRecord> MonsterBehaviorChanged;
        public event Action<OwnedMonsterRecord> MonsterAttackRangeDisplayChanged;
        public event Action PartyChanged;

        internal void ApplyPresetParty(PartyPresetRecord preset)
        {
            foreach (string id in partyMonsterUniqueIds)
                if (!preset.members.Exists(member => member.ownerId == id))
                    StoreReturnedHp(id);

            partyMonsterUniqueIds.Clear();
            foreach (PartyPresetActor actor in preset.members)
            {
                partyMonsterUniqueIds.Add(actor.ownerId);
                FindOwnedMonster(actor.ownerId).combatBehavior = actor.combatBehavior;
            }
            partyCombatOrder = preset.combatOrder;
        }

        internal void NotifyPartyPresetChanged()
        {
            PartyCombatOrderChanged?.Invoke(partyCombatOrder);
            foreach (string id in partyMonsterUniqueIds) MonsterBehaviorChanged?.Invoke(FindOwnedMonster(id));
            PartyChanged?.Invoke();
        }
        public event Action<OwnedMonsterRecord> MonsterProtectionChanged;
        public event Action<string> MonsterSold;
        public event Action MonstersBulkSold;

        /// <summary>
        /// Selling is intentionally restricted for party, favorite and locked
        /// members. Breeding can reuse IsProtectedFromConsumption.
        /// </summary>
        public bool IsProtectedFromConsumption(OwnedMonsterRecord record)
        {
            return record == null || record.isLocked || record.isFavorite ||
                partyMonsterUniqueIds.Contains(record.uniqueId);
        }

        public bool SetFavorite(string uniqueId, bool favorite)
        {
            OwnedMonsterRecord record = FindOwnedMonster(uniqueId);
            if (record == null) return false;
            if (record.isFavorite != favorite)
            {
                record.isFavorite = favorite;
                MonsterProtectionChanged?.Invoke(record);
            }
            return true;
        }

        public event Action<OwnedMonsterRecord> MonsterAppearanceChanged;

        /// <summary>Any previously acquired species with a world sprite may be
        /// selected. No item is consumed and no species/skill/stat is changed.</summary>
        public bool SetMonsterAppearance(string uniqueId, string skinId)
        {
            var record = FindOwnedMonster(uniqueId);
            if (record == null) return false;
            string value = string.Empty;
            if (!string.IsNullOrWhiteSpace(skinId) &&
                !string.Equals(record.monsterId, skinId, StringComparison.OrdinalIgnoreCase))
            {
                var skin = MonsterCatalogSO.Load()?.GetMonster(skinId);
                if (!MonsterAppearance.HasWorldSprite(skin) ||
                    !HasAcquiredMonster(skin.monsterId)) return false;
                value = skin.monsterId;
            }
            if (string.Equals(record.skinMonsterId ?? string.Empty, value, StringComparison.Ordinal))
                return false;
            record.skinMonsterId = value;
            MonsterAppearanceChanged?.Invoke(record);
            return true;
        }

        public event Action<OwnedMonsterRecord> MonsterRenamed;

        public bool SetNickname(string uniqueId, string nickname)
        {
            var record = FindOwnedMonster(uniqueId);
            if (record == null) return false;
            string value = OwnedMonsterRecord.NormalizeNickname(nickname);
            if (value == (record.nickname ?? string.Empty)) return false;
            record.nickname = value;
            MonsterRenamed?.Invoke(record);
            return true;
        }

        public bool SetLocked(string uniqueId, bool locked)
        {
            OwnedMonsterRecord record = FindOwnedMonster(uniqueId);
            if (record == null) return false;
            if (record.isLocked != locked)
            {
                record.isLocked = locked;
                MonsterProtectionChanged?.Invoke(record);
            }
            return true;
        }

        /// <summary>
        /// Gold = numeric suffix of monster ID (MON_025 -> 25) x level.
        /// A titled individual sells for twice the normal value.
        /// Saturating multiplication protects long overflow.
        /// </summary>
        public long GetMonsterSaleGold(OwnedMonsterRecord record)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.monsterId))
                return 0L;

            string id = record.monsterId.Trim();
            int underscore = id.LastIndexOf('_');
            string numeric = underscore >= 0
                ? id.Substring(underscore + 1) : id;
            if (!long.TryParse(numeric,
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out long number) || number <= 0L)
                return 0L;

            long gold = LongMath.SaturatingMultiply(
                number, Math.Max(1, record.level));
            if (!string.IsNullOrWhiteSpace(record.titleId))
                gold = LongMath.SaturatingMultiply(gold, 2L);
            return RegionDeliveryManager.Add(gold, DeliveryBonus.MonsterSale);
        }

        /// <summary>
        /// Sell only eligible monsters from a *snapshot* of filtered IDs.
        /// Party, favorite and locked records are always excluded.
        /// All changes are published once to avoid 500 UI rebuilds.
        /// </summary>
        public int SellMonstersBatch(IReadOnlyList<string> selectedIds,
            out long earnedGold)
        {
            earnedGold = 0L;
            if (selectedIds == null || selectedIds.Count == 0)
                return 0;

            GameManager game = GetComponent<GameManager>() ??
                FindFirstObjectByType<GameManager>();
            if (game == null)
                return 0;

            var unique = new HashSet<string>(StringComparer.Ordinal);
            var toSell = new List<OwnedMonsterRecord>();
            foreach (string id in selectedIds)
            {
                if (string.IsNullOrWhiteSpace(id) || !unique.Add(id))
                    continue;
                OwnedMonsterRecord record = FindOwnedMonster(id);
                if (IsProtectedFromConsumption(record))
                    continue;

                toSell.Add(record);
                earnedGold = LongMath.SaturatingAdd(
                    earnedGold, GetMonsterSaleGold(record));
            }

            if (toSell.Count == 0)
                return 0;

            // Complete the whole sale before publishing notifications. Loose
            // equipment remains owned and farm/gear UI refreshes once.
            EquipmentManager equipment = GetComponent<EquipmentManager>() ??
                FindFirstObjectByType<EquipmentManager>();
            bool equipmentChanged = false, farmChanged = false;
            foreach (OwnedMonsterRecord record in toSell)
            {
                if (equipment != null)
                    equipmentChanged |= equipment.ClearMonsterEquipmentForSale(record);
                else record.equippedItemUniqueIds?.Clear();
                farmChanged |= RemoveOwnedMonster(record, notifyFarm: false);
            }

            long beforeGold = game.Gold;
            game.AddGold(earnedGold);
            earnedGold = game.Gold - beforeGold;
            if (equipmentChanged) equipment.NotifyMonsterSaleEquipmentChanged();
            if (farmChanged) FarmChanged?.Invoke();
            MonstersBulkSold?.Invoke();
            return toSell.Count;
        }

        public bool TrySellMonster(string uniqueId, out long goldGained)
        {
            goldGained = 0L;
            OwnedMonsterRecord record = FindOwnedMonster(uniqueId);
            if (IsProtectedFromConsumption(record)) return false;

            GameManager game = GetComponent<GameManager>() ??
                FindFirstObjectByType<GameManager>();
            if (game == null) return false;

            // Return gear without notifying listeners until ownership and gold
            // are both updated; an automatic sale must not be paid twice.
            EquipmentManager equipment = GetComponent<EquipmentManager>() ??
                FindFirstObjectByType<EquipmentManager>();
            bool equipmentChanged = equipment != null &&
                equipment.ClearMonsterEquipmentForSale(record);
            if (equipment == null) record.equippedItemUniqueIds?.Clear();

            goldGained = GetMonsterSaleGold(record);
            bool farmChanged = RemoveOwnedMonster(record, notifyFarm: false);
            long beforeGold = game.Gold;
            game.AddGold(goldGained);
            goldGained = game.Gold - beforeGold;
            if (equipmentChanged) equipment.NotifyMonsterSaleEquipmentChanged();
            if (farmChanged) FarmChanged?.Invoke();
            MonsterSold?.Invoke(uniqueId);
            return true;
        }

        public OwnedMonsterRecord ObtainMonster(
            string monsterId,
            string titleId = "")
        {
            return ObtainMonster(
                monsterId,
                new MonsterIndividualValues(),
                titleId);
        }

        public OwnedMonsterRecord ObtainMonster(
            MonsterSO definition,
            MonsterIndividualValues individualValues,
            TitleSO title)
        {
            return ObtainMonster(
                definition != null
                    ? definition.monsterId
                    : string.Empty,
                individualValues,
                title != null
                    ? title.titleId
                    : string.Empty);
        }

        public OwnedMonsterRecord ObtainMonster(
            string monsterId,
            MonsterIndividualValues individualValues,
            string titleId = "",
            bool bypassAutoSell = false,
            int initialSkillPoints = 0) =>
            ObtainMonster(monsterId, individualValues, titleId, bypassAutoSell, initialSkillPoints, null);

        private OwnedMonsterRecord ObtainMonster(
            string monsterId, MonsterIndividualValues individualValues, string titleId,
            bool bypassAutoSell, int initialSkillPoints, JournalMonster[] ancestors, int initialLevel = 1)
        {
            var monster = new OwnedMonsterRecord
            {
                uniqueId = Guid.NewGuid().ToString("N"),
                monsterId = monsterId ?? string.Empty,
                level = initialLevel,
                experience = 0,
                skillPoints = Math.Max(0, initialSkillPoints),
                ancestors = ancestors,
                individualValues =
                    MonsterDropRoller.CloneIndividualValues(
                        individualValues),
                titleId = titleId ?? string.Empty
            };

            monster.individualValues.ClampAll();

            AddOwnedMonster(monster);
            bool firstAcquisition = !string.IsNullOrWhiteSpace(monster.monsterId) &&
                acquiredMonsterIds.Add(monster.monsterId);

            // Newly obtained monsters are not in a party, but use the
            // existing validated sale operation to preserve the same rules
            // for lock/favorite/party safety and gold accounting.
            bool sold = !bypassAutoSell && ShouldAutoSell(monster) &&
                TrySellMonster(monster.uniqueId, out _);
            if (!sold)
                (GetComponent<SkillProgressionManager>() ?? SkillProgressionManager.Instance)?.AssignInnateSkillCandidates(monster);
            if (firstAcquisition) AcquisitionHistoryChanged?.Invoke();
            if (sold) return null;

            GameAudio.Play(SoundCue.RareReward);
            MonsterObtained?.Invoke(monster);
            return monster;
        }

        internal void GrantStarterParty()
        {
            int previousCount = partyMonsterUniqueIds.Count;
            foreach (string speciesId in StarterMonsterIds)
            {
                OwnedMonsterRecord starter = ownedMonsters.Find(monster => monster.monsterId == speciesId)
                    ?? ObtainMonster(speciesId, new MonsterIndividualValues(), string.Empty,
                        true, StarterMonsterLevel - 1, null, StarterMonsterLevel);
                AddToParty(starter.uniqueId, notify: false);
            }

            if (partyMonsterUniqueIds.Count != previousCount)
                PartyChanged?.Invoke();
        }

        /// <summary>
        /// By default both parents are consumed and their equipment returns
        /// to the inventory. Protection keeps both parents and their equipment.
        /// Success inherits each of the 11 IVs from either parent, then applies
        /// the parent-level bonus. Either parent's title can be inherited.
        /// A child without an inherited title has a 10% base chance to roll its own.
        /// </summary>
        public bool TryCompleteBreedingAttempt(
            string parentUniqueIdA, string parentUniqueIdB, MonsterSO childSpecies,
            bool succeeded, bool preserveParentsOnFailure,
            out OwnedMonsterRecord child, bool preserveParentsOnSuccess = false)
        {
            child = null;
            if (childSpecies == null ||
                string.IsNullOrWhiteSpace(childSpecies.monsterId) ||
                string.IsNullOrWhiteSpace(parentUniqueIdA) ||
                string.IsNullOrWhiteSpace(parentUniqueIdB) ||
                string.Equals(parentUniqueIdA, parentUniqueIdB, StringComparison.Ordinal))
                return false;

            OwnedMonsterRecord parentA = FindOwnedMonster(parentUniqueIdA);
            OwnedMonsterRecord parentB = FindOwnedMonster(parentUniqueIdB);
            if (IsProtectedFromConsumption(parentA) ||
                IsProtectedFromConsumption(parentB) ||
                parentA.level < BreedingManager.MinimumParentLevel ||
                parentB.level < BreedingManager.MinimumParentLevel ||
                BreedingManager.IsRaidBoss(parentA.monsterId) ||
                BreedingManager.IsRaidBoss(parentB.monsterId))
                return false;

            if (BreedingManager.IsRaidBoss(childSpecies.monsterId) &&
                (!BreedingManager.HasRaidLineage(parentA, parentB, out string bossId) ||
                 !string.Equals(childSpecies.monsterId, bossId, StringComparison.OrdinalIgnoreCase)))
                return false;

            var skills=GetComponent<SkillProgressionManager>() ?? SkillProgressionManager.Instance;
            var inheritedSkills=succeeded&&skills!=null?skills.InheritanceCandidates(parentUniqueIdA,parentUniqueIdB):null;
            MonsterIndividualValues inheritedIvs = null;
            string inheritedTitleId = string.Empty;
            int inheritedSkillPoints = ReincarnationRules.TotalSkillPoints(
                parentA.skillPoints, parentA.spentSkillPoints,
                parentB.skillPoints, parentB.spentSkillPoints);
            if (succeeded)
            {
                MonsterIndividualValues ivA = parentA.individualValues ??
                    new MonsterIndividualValues();
                MonsterIndividualValues ivB = parentB.individualValues ??
                    new MonsterIndividualValues();
                inheritedIvs = InheritIndividualValues(ivA, ivB);
                inheritedTitleId = UnityEngine.Random.Range(0, 2) == 0
                    ? (parentA.titleId ?? string.Empty)
                    : (parentB.titleId ?? string.Empty);
                if (string.IsNullOrWhiteSpace(inheritedTitleId))
                {
                    float titleChance = 0.10f + (EncyclopediaManager.Instance?.TitleRateBonus ?? 0f);
                    titleChance += RegionDeliveryManager.PercentFraction(DeliveryBonus.BreedingTitle);
                    inheritedTitleId = MonsterDropRoller.RollTitle(childSpecies.titlePool, titleChance)?.titleId ?? string.Empty;
                }
                BreedingIndividualValueBonus.Apply(inheritedIvs, parentA, parentB);
                inheritedSkillPoints = (int)Math.Min(int.MaxValue, (long)inheritedSkillPoints +
                    (int)RegionDeliveryManager.Amount(DeliveryBonus.BreedingSkillPoint));
            }

            JournalMonster[] ancestors = null;
            if (succeeded)
            {
                ancestors = new[]
                {
                    GameJournalManager.Snapshot(parentA, null), GameJournalManager.Snapshot(parentB, null),
                    parentA.GetAncestor(0), parentA.GetAncestor(1),
                    parentB.GetAncestor(0), parentB.GetAncestor(1)
                };
            }

            bool preserveParents = succeeded ? preserveParentsOnSuccess : preserveParentsOnFailure;
            if (!preserveParents)
            {
                EquipmentManager equipment = GetComponent<EquipmentManager>() ??
                    FindFirstObjectByType<EquipmentManager>();
                if (equipment != null)
                {
                    equipment.UnequipAllFromMonster(parentA);
                    equipment.UnequipAllFromMonster(parentB);
                }

                RemoveOwnedMonster(parentA);
                RemoveOwnedMonster(parentB);
            }

            if (succeeded)
            {
                // SP was already captured for the child above, including spent
                // points. Retained parents transfer that balance only once.
                // Clear both counters before the acquisition callbacks can
                // observe/save the new child. Keep level, XP, learned skills,
                // enhancement ranks, equipment and all other parent data.
                // A protected failure has no child and never clears SP.
                if (preserveParents)
                {
                    parentA.skillPoints = 0;
                    parentA.spentSkillPoints = 0;
                    parentB.skillPoints = 0;
                    parentB.spentSkillPoints = 0;
                }
                child = ObtainMonster(childSpecies.monsterId,
                    inheritedIvs, inheritedTitleId, true, inheritedSkillPoints, ancestors);
                if(inheritedSkills!=null)skills.Inherit(child,inheritedSkills);
            }

            // Let listeners remove consumed parents from their lists.
            if (!preserveParents)
                MonstersBulkSold?.Invoke();
            return true;
        }

        /// <summary>
        /// Legacy guaranteed-success breeding entry point.
        /// </summary>
        public bool TryCompleteBreeding(
            string parentUniqueIdA, string parentUniqueIdB, MonsterSO childSpecies,
            out OwnedMonsterRecord child)
        {
            return TryCompleteBreedingAttempt(
                parentUniqueIdA, parentUniqueIdB, childSpecies,
                true, false, out child);
        }

        private static MonsterIndividualValues InheritIndividualValues(
            MonsterIndividualValues a, MonsterIndividualValues b)
        {
            return new MonsterIndividualValues
            {
                hp = UnityEngine.Random.Range(0, 2) == 0 ? a.hp : b.hp,
                mp = UnityEngine.Random.Range(0, 2) == 0 ? a.mp : b.mp,
                attack = UnityEngine.Random.Range(0, 2) == 0 ? a.attack : b.attack,
                magic = UnityEngine.Random.Range(0, 2) == 0 ? a.magic : b.magic,
                defense = UnityEngine.Random.Range(0, 2) == 0 ? a.defense : b.defense,
                magicDefense = UnityEngine.Random.Range(0, 2) == 0
                    ? a.magicDefense : b.magicDefense,
                criticalRate = UnityEngine.Random.Range(0, 2) == 0
                    ? a.criticalRate : b.criticalRate,
                criticalMultiplier = UnityEngine.Random.Range(0, 2) == 0
                    ? a.criticalMultiplier : b.criticalMultiplier,
                moveSpeed = UnityEngine.Random.Range(0, 2) == 0
                    ? a.moveSpeed : b.moveSpeed,
                attackSpeed = UnityEngine.Random.Range(0, 2) == 0
                    ? a.attackSpeed : b.attackSpeed,
                attackRange = UnityEngine.Random.Range(0, 2) == 0
                    ? a.attackRange : b.attackRange
            };
        }

        public void RestoreMonsters(
            IReadOnlyList<OwnedMonsterRecord> savedMonsters,
            IReadOnlyList<string> savedPartyIds,
            IReadOnlyList<string> savedAcquiredMonsterIds = null)
        {
            acquiredMonsterIds.Clear();
            if (savedAcquiredMonsterIds != null)
                foreach (string id in savedAcquiredMonsterIds)
                    if (!string.IsNullOrWhiteSpace(id)) acquiredMonsterIds.Add(id);
            foreach (var farm in farms) farm.Clear();
            ownedMonsters.Clear();
            ownedById.Clear();
            partyMonsterUniqueIds.Clear();

            HashSet<string> uniqueIds =
                new HashSet<string>(StringComparer.Ordinal);

            if (savedMonsters != null)
            {
                for (int i = 0; i < savedMonsters.Count; i++)
                {
                    OwnedMonsterRecord record = savedMonsters[i];
                    if (record == null)
                        continue;

                    if (string.IsNullOrWhiteSpace(record.uniqueId))
                        record.uniqueId = Guid.NewGuid().ToString("N");

                    if (!uniqueIds.Add(record.uniqueId))
                        continue;

                    if (record.individualValues == null)
                        record.individualValues = new MonsterIndividualValues();

                    record.nickname = OwnedMonsterRecord.NormalizeNickname(record.nickname);
                    record.individualValues.ClampAll();
                    record.intimacyKills = Math.Max(0, record.intimacyKills);
                    record.skillPoints = Math.Max(0, record.skillPoints);
                    record.spentSkillPoints = Math.Max(0, record.spentSkillPoints);
                    if (!Enum.IsDefined(typeof(MonsterCombatBehavior), record.combatBehavior))
                        record.combatBehavior = MonsterCombatBehavior.HostileEnemies;
                    record.level = Mathf.Clamp(record.level, 1, ExperienceProgression.MaxLevel);
                    record.experience = Math.Max(0L, record.experience);
                    // Normalize experience from older saves without altering
                    // the stored monster's individual values or title.
                    int restoredLevel = record.level;
                    long restoredExp = record.experience;
                    ExperienceProgression.ApplyExperience(
                        ref restoredLevel, ref restoredExp, 0L,
                        out int restoredLevels, true);
                    record.level = restoredLevel;
                    record.experience = restoredExp;
                    if (restoredLevels > 0)
                        record.skillPoints = (int)Math.Min(
                            int.MaxValue,
                            (long)Math.Max(0, record.skillPoints) + restoredLevels);
                    record.learnedSkillIds ??= new List<string>();
                    record.inheritedSkillIds = SkillProgressionManager.CopyInheritedSkills(record.inheritedSkillIds);
                    record.equippedItemUniqueIds ??= new List<string>();
                    record.farmPresetIndex = Mathf.Clamp(record.farmPresetIndex, 0, FarmPresetCount - 1);
                    var farm = farms[record.farmPresetIndex];
                    if (record.farmStartLevel > 0 && farm.Count < MaxFarmSize)
                    {
                        record.farmStartLevel = Math.Min(record.farmStartLevel, record.level);
                        farm.Add(record);
                        record.farmExperienceRemainder = Mathf.Clamp(
                            record.farmExperienceRemainder + (record.farmHalfExperiencePending ? 50 : 0), 0, 99);
                        record.farmExperienceThousandths = Mathf.Clamp(record.farmExperienceThousandths, 0, 9);
                    }
                    else
                    {
                        record.farmStartLevel = 0;
                        record.farmExperienceRemainder = 0;
                        record.farmExperienceThousandths = 0;
                    }
                    record.farmHalfExperiencePending = false;
                    AddOwnedMonster(record);
                    if (!string.IsNullOrWhiteSpace(record.monsterId)) acquiredMonsterIds.Add(record.monsterId);
                }
            }

            // Resolve after reconstructing acquisition history, including
            // species present in legacy saves. Old/missing skins fall back.
            if (ownedMonsters.Count > 0)
            {
                MonsterCatalogSO appearances = null;
                foreach (var record in ownedMonsters)
                {
                    if (string.IsNullOrWhiteSpace(record.skinMonsterId)) continue;
                    if (appearances == null) appearances = MonsterCatalogSO.Load();
                    var skin = appearances?.GetMonster(record.skinMonsterId);
                    if (!MonsterAppearance.HasWorldSprite(skin) || !HasAcquiredMonster(skin.monsterId) ||
                        string.Equals(record.monsterId, skin.monsterId, StringComparison.OrdinalIgnoreCase))
                        record.skinMonsterId = string.Empty;
                }
            }

            if (savedPartyIds != null)
            {
                for (int i = 0; i < savedPartyIds.Count; i++)
                {
                    string id = savedPartyIds[i];
                    if (partyMonsterUniqueIds.Count >= MaxPartySize)
                        break;

                    if (!string.IsNullOrWhiteSpace(id) &&
                        !partyMonsterUniqueIds.Contains(id) &&
                        FindOwnedMonster(id) != null)
                    {
                        partyMonsterUniqueIds.Add(id);
                    }
                }
            }

            PartyChanged?.Invoke();
            FarmChanged?.Invoke();
        }

        public bool AddToParty(string monsterUniqueId) => AddToParty(monsterUniqueId, notify: true);

        private bool AddToParty(string monsterUniqueId, bool notify)
        {
            if (string.IsNullOrEmpty(monsterUniqueId)) return false;
            if (partyMonsterUniqueIds.Contains(monsterUniqueId)) return true;
            if (partyMonsterUniqueIds.Count >= MaxPartySize) return false;
            if (FindOwnedMonster(monsterUniqueId) == null) return false;

            partyMonsterUniqueIds.Add(monsterUniqueId);
            if (notify) PartyChanged?.Invoke();
            return true;
        }

        public bool RemoveFromParty(string monsterUniqueId)
        {
            bool removed = partyMonsterUniqueIds.Remove(monsterUniqueId);
            if (removed)
            {
                StoreReturnedHp(monsterUniqueId);
                PartyChanged?.Invoke();
            }
            return removed;
        }

        private void StoreReturnedHp(string id)
        {
            var spawner = GetComponent<MixMaster.Monsters.PartyFieldSpawner>() ??
                FindFirstObjectByType<MixMaster.Monsters.PartyFieldSpawner>();
            var actor = spawner?.GetActiveMember(id);
            var record = FindOwnedMonster(id);
            if (actor != null && record != null)
                record.storedFieldHp = Math.Max(1L, actor.CurrentHp);
        }

        public OwnedMonsterRecord FindOwnedMonster(string monsterUniqueId)
        {
            if (string.IsNullOrEmpty(monsterUniqueId)) return null;
            return ownedById.TryGetValue(monsterUniqueId, out var record) ? record : null;
        }

        private void AddOwnedMonster(OwnedMonsterRecord record)
        {
            ownedMonsters.Add(record);
            ownedById.Add(record.uniqueId, record);
        }

        private bool RemoveOwnedMonster(OwnedMonsterRecord record, bool notifyFarm = true)
        {
            ownedMonsters.Remove(record);
            ownedById.Remove(record.uniqueId);
            GetComponent<SkillProgressionManager>()?.ForgetRemovedOwner(record.uniqueId);
            if (record.farmStartLevel <= 0 || !farms[record.farmPresetIndex].Remove(record))
                return false;

            record.farmStartLevel = 0;
            record.farmExperienceRemainder = 0;
            record.farmExperienceThousandths = 0;
            if (notifyFarm) FarmChanged?.Invoke();
            return true;
        }

        public bool SetMonsterCombatBehavior(
            string monsterUniqueId, MonsterCombatBehavior behavior)
        {
            if (!Enum.IsDefined(typeof(MonsterCombatBehavior), behavior))
                return false;

            OwnedMonsterRecord record = FindOwnedMonster(monsterUniqueId);
            if (record == null)
                return false;

            if (record.combatBehavior != behavior)
            {
                record.combatBehavior = behavior;
                MonsterBehaviorChanged?.Invoke(record);
            }

            return true;
        }

        public bool SetMonsterAttackRangeVisible(string monsterUniqueId, bool visible)
        {
            OwnedMonsterRecord record = FindOwnedMonster(monsterUniqueId);
            if (record == null) return false;
            if (record.hideAttackRange == visible)
            {
                record.hideAttackRange = !visible;
                MonsterAttackRangeDisplayChanged?.Invoke(record);
            }
            return true;
        }

        public void ClearParty()
        {
            if (partyMonsterUniqueIds.Count == 0)
                return;

            foreach (string id in partyMonsterUniqueIds)
                StoreReturnedHp(id);
            partyMonsterUniqueIds.Clear();
            PartyChanged?.Invoke();
        }

        /// <summary>
        /// Only credited to the owned monster that delivered a killing blow.
        /// Separate from shared normal EXP and capped at intimacy Lv.10.
        /// </summary>
        public bool AddPersonalKill(string uniqueId)
        {
            OwnedMonsterRecord monster = FindOwnedMonster(uniqueId);
            if (monster == null ||
                MonsterIntimacyBalance.GetLevelFromTotalKills(
                    monster.intimacyKills) >= MonsterIntimacyBalance.MaxLevel)
                return false;

            int oldLevel = MonsterIntimacyBalance.GetLevelFromTotalKills(
                monster.intimacyKills);
            monster.intimacyKills = Math.Min(int.MaxValue,
                monster.intimacyKills + 1);
            int newLevel = MonsterIntimacyBalance.GetLevelFromTotalKills(
                monster.intimacyKills);
            if (newLevel > oldLevel)
                MonsterIntimacyLeveledUp?.Invoke(monster);

            MonsterIntimacyChanged?.Invoke(monster);
            return true;
        }

        public void AddExperience(string monsterUniqueId, long amount)
        {
            if (amount <= 0) return;

            var monster = FindOwnedMonster(monsterUniqueId);
            if (monster == null) return;

            int nextLevel = monster.level;
            long nextExp = monster.experience;

            ExperienceProgression.ApplyExperience(
                ref nextLevel, ref nextExp, amount, out int gainedLevels, true);

            monster.level = nextLevel;
            monster.experience = nextExp;

            if (gainedLevels > 0)
            {
                monster.skillPoints = (int)Math.Min(int.MaxValue,
                    (long)monster.skillPoints + gainedLevels);
                GameAudio.Play(SoundCue.LevelUp);
                MonsterLeveledUp?.Invoke(monster);
            }

            MonsterExperienceChanged?.Invoke(monster);
        }
    }
}
