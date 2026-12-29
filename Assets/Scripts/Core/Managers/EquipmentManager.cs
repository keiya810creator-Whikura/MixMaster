using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed partial class EquipmentManager : MonoBehaviour
    {
        public const int MaxEquipmentSlots = 3;
        public const int MinEquipmentLevel = 1;
        public const int MaxEquipmentLevel = 100;
        public const int MaxEnhancedEquipmentLevel =
            MaxEquipmentLevel + EquipmentEnhancement.MaxEnhancements;

        private readonly List<EquipmentRecord> inventory = new List<EquipmentRecord>();
        private readonly List<string> playerEquipmentUniqueIds = new List<string>();
        private readonly HashSet<string> acquiredEquipmentIds =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private MonsterManager monsterManager;
        private bool enhancing;
        // Ordered list stays the save representation; hot-path lookup is O(1).
        private Dictionary<string, EquipmentRecord> inventoryById;
        private int rewardBatchDepth;
        private bool rewardInventoryChanged;
        private bool rewardSoundPending;
        private GameManager rewardGoldChanged;
        private bool deferRewardGold;

        public IReadOnlyList<EquipmentRecord> Inventory => inventory;
        public IReadOnlyList<string> PlayerEquipmentUniqueIds => playerEquipmentUniqueIds;
        public event Action InventoryChanged;
        public event Action EquipmentChanged;

        public bool AutoSellEnabled { get; private set; }
        public int AutoSellKeepLevel { get; private set; } = 50;
        public int AutoSellKeepOptionCount { get; private set; }
        public bool AutoSellSkipConfirmation { get; private set; }
        public void SetAutoSellSkipConfirmation(bool enabled) => AutoSellSkipConfirmation = enabled;

        private readonly HashSet<string> autoSellEquipmentIds =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public int AutoSellEquipmentCount => autoSellEquipmentIds.Count;
        public bool IsAutoSellEquipment(string id) =>
            !string.IsNullOrWhiteSpace(id) && autoSellEquipmentIds.Contains(id);

        public bool SetAutoSellEquipment(string id, bool enabled)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            return enabled ? autoSellEquipmentIds.Add(id) : autoSellEquipmentIds.Remove(id);
        }

        public List<string> CaptureAutoSellEquipment()
        {
            var result = new List<string>(autoSellEquipmentIds);
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        public void RestoreAutoSellEquipment(IEnumerable<string> ids)
        {
            autoSellEquipmentIds.Clear();
            if (ids != null)
                foreach (string id in ids) SetAutoSellEquipment(id, true);
        }

        private bool ShouldAutoSell(EquipmentRecord item)
        {
            if (item == null) return false;
            // Explicit encyclopedia targets are independent of the ordinary
            // switch and the keep thresholds. The acquisition bypass and
            // validated sale still apply.
            if (IsAutoSellEquipment(item.equipmentId)) return true;
            return AutoSellEnabled &&
                (item.level < AutoSellKeepLevel || item.OptionCount < AutoSellKeepOptionCount);
        }

        /// <summary>
        /// Changing the rule never sells items already in the inventory.
        /// </summary>
        public void SetAutoSellSettings(bool enabled, int minimumLevelToKeep,
            int minimumOptionCountToKeep = 0)
        {
            AutoSellEnabled = enabled;
            AutoSellKeepLevel = Mathf.Clamp(minimumLevelToKeep,
                MinEquipmentLevel, MaxEquipmentLevel);
            AutoSellKeepOptionCount = Mathf.Clamp(minimumOptionCountToKeep,
                0, EquipmentDropOptions.MaxRollCount);
        }

        private MonsterManager Monsters
        {
            get
            {
                if (monsterManager == null)
                    monsterManager = GetComponent<MonsterManager>() ??
                        FindFirstObjectByType<MonsterManager>();
                return monsterManager;
            }
        }

        public void GrantStarterEquipmentIfMissing() => GrantStarterEquipmentIfMissing(false);

        internal void GrantStarterEquipmentIfMissing(bool equipToPlayer)
        {
            GrantStarterEquipment("EQP_001", equipToPlayer);
            GrantStarterEquipment("EQP_002", equipToPlayer);
        }

        private void GrantStarterEquipment(string equipmentId, bool equipToPlayer)
        {
            EquipmentRecord item = inventory.Find(x => x != null && x.equipmentId == equipmentId);
            item ??= CreateEquipment(equipmentId, 50, 1L, false);
            if (equipToPlayer && !playerEquipmentUniqueIds.Contains(item.uniqueId))
                EquipToPlayer(item.uniqueId);
        }

        public bool HasAcquiredEquipment(string equipmentId) => acquiredEquipmentIds.Contains(equipmentId);

#if UNITY_EDITOR
        internal void EditorUnlockAcquisitionHistory(IEnumerable<string> ids)
        {
            bool changed = false;
            foreach (string id in ids)
                if (!string.IsNullOrWhiteSpace(id)) changed |= acquiredEquipmentIds.Add(id);
            if (changed) InventoryChanged?.Invoke();
        }
#endif

        public List<string> CaptureAcquiredEquipment()
        {
            var ids = new List<string>(acquiredEquipmentIds);
            ids.Sort(StringComparer.OrdinalIgnoreCase);
            return ids;
        }

        public void RestoreEquipment(
            IReadOnlyList<EquipmentRecord> savedInventory,
            IReadOnlyList<string> savedPlayerEquippedIds,
            IReadOnlyList<string> savedAcquiredEquipmentIds = null)
        {
            acquiredEquipmentIds.Clear();
            if (savedAcquiredEquipmentIds != null)
                foreach (string id in savedAcquiredEquipmentIds)
                    if (!string.IsNullOrWhiteSpace(id)) acquiredEquipmentIds.Add(id);

            inventory.Clear();
            inventoryById = null;
            playerEquipmentUniqueIds.Clear();
            var uniqueIds = new HashSet<string>(StringComparer.Ordinal);

            if (savedInventory != null)
                foreach (EquipmentRecord item in savedInventory)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.uniqueId) ||
                        !uniqueIds.Add(item.uniqueId)) continue;

                    EquipmentEnhancement.Normalize(item);
                    item.baseValue = Math.Max(0L, item.baseValue);
                    inventory.Add(item);
                    if (!string.IsNullOrWhiteSpace(item.equipmentId)) acquiredEquipmentIds.Add(item.equipmentId);
                }

            if (savedPlayerEquippedIds != null)
                foreach (string id in savedPlayerEquippedIds)
                {
                    if (playerEquipmentUniqueIds.Count >= MaxEquipmentSlots) break;
                    bool valid = !string.IsNullOrWhiteSpace(id) &&
                        !playerEquipmentUniqueIds.Contains(id) &&
                        FindEquipment(id) != null;
                    // Empty strings preserve the original slot positions.
                    playerEquipmentUniqueIds.Add(valid ? id : string.Empty);
                }

            InventoryChanged?.Invoke();
            EquipmentChanged?.Invoke();
        }

        public EquipmentRecord CreateEquipment(string equipmentId, int level,
            long baseValue, bool allowAutoSell = true, string sourceMapId = null,
            bool fromDangerRoute = false)
        {
            var item = new EquipmentRecord
            {
                uniqueId = Guid.NewGuid().ToString("N"),
                equipmentId = equipmentId ?? string.Empty,
                level = Mathf.Clamp(level, MinEquipmentLevel, MaxEquipmentLevel),
                originalLevel = Mathf.Clamp(level, MinEquipmentLevel, MaxEquipmentLevel),
                sourceMapId = sourceMapId,
                baseValue = Math.Max(0L, baseValue)
            };
            if (string.IsNullOrWhiteSpace(item.sourceMapId))
            {
                MapSO origin = ResolveEnhancementMap(item);
                if (origin != null) item.sourceMapId = origin.mapId;
            }
            if (allowAutoSell)
            {
                var definition = GetEquipmentDefinition(item.equipmentId);
                if (definition != null)
                    item.dropOptions = EquipmentDropOptions.Roll(definition.category, fromDangerRoute);
            }
            if (!string.IsNullOrWhiteSpace(item.equipmentId)) acquiredEquipmentIds.Add(item.equipmentId);

            // A newly generated copy has no owner, lock or favorite flag.
            // Sell before adding it to avoid a full inventory/monster scan.
            // If there is no game manager, keep it as the old sale path did.
            if (allowAutoSell && ShouldAutoSell(item))
            {
                GameManager game = GetComponent<GameManager>() ??
                    FindFirstObjectByType<GameManager>();
                if (game != null)
                {
                    bool deferGold = rewardBatchDepth > 0 && deferRewardGold;
                    game.AddGold(GetEquipmentSaleGold(item), !deferGold);
                    if (deferGold) rewardGoldChanged = game;
                    NotifyRewardInventoryChanged(false);
                    return item;
                }
            }

            inventory.Add(item);
            if (inventoryById != null) inventoryById[item.uniqueId] = item;
            NotifyRewardInventoryChanged(allowAutoSell);
            return item;
        }

        // Synchronous dungeon awards batch presentation notifications only.
        // Each reward retains its original independent rolls and sale price.
        internal void BeginRewardBatch()
        {
            if (rewardBatchDepth++ != 0) return;
            // Preserve the per-gain timing of an active offline-reward sample.
            var offline = GetComponent<OfflineRewardManager>() ??
                FindFirstObjectByType<OfflineRewardManager>();
            deferRewardGold = offline == null || !offline.IsRecording;
        }

        internal void EndRewardBatch()
        {
            if (rewardBatchDepth <= 0 || --rewardBatchDepth != 0) return;
            bool changed = rewardInventoryChanged;
            bool sound = rewardSoundPending;
            GameManager gold = rewardGoldChanged;
            rewardInventoryChanged = rewardSoundPending = false;
            rewardGoldChanged = null;
            deferRewardGold = false;
            if (gold != null) gold.NotifyGoldChanged();
            if (sound) GameAudio.Play(SoundCue.RareReward);
            if (changed) InventoryChanged?.Invoke();
        }

        private void NotifyRewardInventoryChanged(bool playSound)
        {
            if (rewardBatchDepth > 0)
            {
                rewardInventoryChanged = true;
                rewardSoundPending |= playSound;
                return;
            }
            if (playSound) GameAudio.Play(SoundCue.RareReward);
            InventoryChanged?.Invoke();
        }

        public long GetScaledValue(EquipmentRecord equipment)
        {
            if (equipment == null) return 0L;
            return LongMath.SaturatingMultiply(
                equipment.baseValue,
                EquipmentEnhancement.Level(equipment));
        }

        public MapSO ResolveEnhancementMap(EquipmentRecord record)
        {
            if (record == null) return null;
            MapCatalogSO catalog = MapCatalogSO.Load();
            if (catalog == null) return null;
            if (!string.IsNullOrWhiteSpace(record.sourceMapId))
                return catalog.GetMap(record.sourceMapId);
            MapSO found = catalog.FindEquipmentMap(record.equipmentId);
            if (found != null) return found;
            // The two guaranteed training items belong to the first field.
            return record.equipmentId == "EQP_001" || record.equipmentId == "EQP_002"
                ? catalog.GetMap("MAP_001") : null;
        }

        public bool CanEnhanceEquipment(string uniqueId,
            out EquipmentEnhancementCost cost, out string error)
        {
            EquipmentRecord record = FindEquipment(uniqueId);
            if (!EquipmentEnhancement.TryBuildCost(record,
                    ResolveEnhancementMap(record), out cost, out error))
                return false;
            GameManager game = GetComponent<GameManager>() ??
                FindFirstObjectByType<GameManager>();
            MaterialInventoryManager materials = GetComponent<MaterialInventoryManager>() ??
                FindFirstObjectByType<MaterialInventoryManager>();
            if (game == null || materials == null)
            { error = "所持金・素材管理を確認してください。"; return false; }
            if (game.Gold < cost.gold)
            { error = "ゴールドが不足しています。"; return false; }
            foreach (MaterialSO material in cost.materials)
                if (materials.GetAmount(material) < cost.amountPerMaterial)
                { error = "素材が不足しています。"; return false; }
            return true;
        }

        public bool TryEnhanceEquipment(string uniqueId, out string error)
        {
            error = string.Empty;
            if (enhancing) return false;
            if (!CanEnhanceEquipment(uniqueId, out EquipmentEnhancementCost cost, out error))
                return false;
            return CommitEnhancement(uniqueId, cost, 1, out error);
        }

        internal int GetMaximumEnhancement(string uniqueId, out EquipmentEnhancementCost cost, out string error)
        {
            if (!CanEnhanceEquipment(uniqueId, out cost, out error)) return 0;
            var record = FindEquipment(uniqueId);
            var game = GetComponent<GameManager>() ?? FindFirstObjectByType<GameManager>();
            var materials = GetComponent<MaterialInventoryManager>() ?? FindFirstObjectByType<MaterialInventoryManager>();
            if (record == null || game == null || materials == null) return 0;
            long minMaterial = long.MaxValue;
            foreach (var material in cost.materials)
                minMaterial = Math.Min(minMaterial, materials.GetAmount(material));
            return EquipmentEnhancement.MaximumAffordable(record, cost, game.Gold, minMaterial);
        }

        internal int TryEnhanceMaximum(string uniqueId, out string error)
        {
            error = string.Empty;
            if (enhancing) return 0;
            int count = GetMaximumEnhancement(uniqueId, out EquipmentEnhancementCost cost, out error);
            if (count <= 0 || !CommitEnhancement(uniqueId, cost, count, out error)) return 0;
            return count;
        }

        private bool CommitEnhancement(string uniqueId, EquipmentEnhancementCost cost, int count, out string error)
        {
            error = string.Empty;
            EquipmentRecord record = FindEquipment(uniqueId);
            GameManager game = GetComponent<GameManager>() ??
                FindFirstObjectByType<GameManager>();
            MaterialInventoryManager materials = GetComponent<MaterialInventoryManager>() ??
                FindFirstObjectByType<MaterialInventoryManager>();
            if (enhancing || record == null || game == null || materials == null ||
                cost == null || count <= 0 || count > EquipmentEnhancement.MaxEnhancements - EquipmentEnhancement.Count(record))
                return false;

            // No callbacks run while resources/level are being committed.
            // Guard the subsequent notifications against recursive purchases.
            enhancing = true;
            try
            {
                if (!game.TrySpendGold(cost.gold, false))
                { error = "ゴールドが不足しています。"; return false; }
                if (!materials.TryConsumeSet(cost.materials, cost.amountPerMaterial))
                {
                    game.AddGold(cost.gold);
                    error = "素材が不足しています。";
                    return false;
                }
                EquipmentEnhancement.Normalize(record);
                record.enhancementCount += count;
                record.level = record.originalLevel + record.enhancementCount;
                record.sourceMapId = cost.map.mapId;

                game.NotifyGoldChanged();
                materials.NotifyConsumedSet(cost.materials, cost.amountPerMaterial);
                InventoryChanged?.Invoke();
                EquipmentChanged?.Invoke();
                return true;
            }
            finally { enhancing = false; }
        }

        public bool CanReforgeEquipment(string uniqueId,
            out EquipmentEnhancementCost cost, out string error)
        {
            cost = null;
            error = string.Empty;
            EquipmentRecord record = FindEquipment(uniqueId);
            if (record == null || GetEquipmentDefinition(record.equipmentId) == null)
            { error = "装備が見つかりません。"; return false; }
            MapSO map = ResolveEnhancementMap(record);
            if (!EquipmentEnhancement.TryGetMaterials(map, out List<MaterialSO> required,
                out error)) return false;
            cost = new EquipmentEnhancementCost
            {
                map = map,
                amountPerMaterial = RegionDeliveryManager.Cost(
                    EquipmentReforging.MaterialCost, DeliveryBonus.ReforgeMaterial)
            };
            cost.materials.AddRange(required);
            MaterialInventoryManager materials = GetComponent<MaterialInventoryManager>() ??
                FindFirstObjectByType<MaterialInventoryManager>();
            if (materials == null)
            { error = "素材管理を確認してください。"; return false; }
            foreach (MaterialSO material in cost.materials)
                if (materials.GetAmount(material) < cost.amountPerMaterial)
                { error = $"再錬成素材が不足しています（6種を各{cost.amountPerMaterial:N0}個）。"; return false; }
            return true;
        }

        public int GetReforgeMinimumPercent(EquipmentRecord record)
        {
            MapSO map = ResolveEnhancementMap(record);
            AltarManager altar = GetComponent<AltarManager>() ?? FindFirstObjectByType<AltarManager>();
            int research = map != null && altar != null
                ? altar.GetDungeonAppliedLevel(map.mapId, DungeonUpgradeType.ReforgeResearch) : 0;
            return Math.Min(100, 1 + research +
                (int)RegionDeliveryManager.Amount(DeliveryBonus.ReforgeMinimum));
        }

        public bool TryReforgeEquipment(string uniqueId, out string error)
        {
            error = string.Empty;
            if (enhancing) { error = "装備の更新中です。"; return false; }
            if (!CanReforgeEquipment(uniqueId, out EquipmentEnhancementCost cost, out error)) return false;
            EquipmentRecord record = FindEquipment(uniqueId);
            MaterialInventoryManager materials = GetComponent<MaterialInventoryManager>() ??
                FindFirstObjectByType<MaterialInventoryManager>();
            int nextOriginalLevel = UnityEngine.Random.Range(
                EquipmentReforging.MinimumLevel(record), EquipmentReforging.MaximumLevel(record) + 1);
            int nextDropRatePercent = UnityEngine.Random.Range(GetReforgeMinimumPercent(record), 101);
            enhancing = true;
            try
            {
                // Commit resource and equipment before any listeners can run.
                if (!materials.TryConsumeSet(cost.materials, cost.amountPerMaterial))
                { error = "再錬成素材が不足しています。"; return false; }
                EquipmentEnhancement.Normalize(record);
                record.originalLevel = nextOriginalLevel;
                record.level = record.originalLevel + record.enhancementCount;
                record.reforgeDropRatePercent = nextDropRatePercent;
                materials.NotifyConsumedSet(cost.materials, cost.amountPerMaterial);
                InventoryChanged?.Invoke();
                EquipmentChanged?.Invoke();
                return true;
            }
            finally { enhancing = false; }
        }

        public bool SetFavorite(string uniqueId, bool favorite)
        {
            EquipmentRecord record = FindEquipment(uniqueId);
            if (record == null) return false;
            if (record.isFavorite != favorite)
            {
                record.isFavorite = favorite;
                InventoryChanged?.Invoke();
            }
            return true;
        }

        public bool SetLocked(string uniqueId, bool locked)
        {
            EquipmentRecord record = FindEquipment(uniqueId);
            if (record == null) return false;
            if (record.isLocked != locked)
            {
                record.isLocked = locked;
                InventoryChanged?.Invoke();
            }
            return true;
        }

        /// <summary>Update the requested protection flag without one inventory refresh per item.</summary>
        internal int SetEquipmentProtectionBatch(ISet<string> uniqueIds, bool locked, bool value)
        {
            if (uniqueIds == null || uniqueIds.Count == 0) return 0;
            int changed = 0;
            foreach (EquipmentRecord record in inventory)
            {
                if (record == null || !uniqueIds.Contains(record.uniqueId)) continue;
                if (locked)
                {
                    if (record.isLocked == value) continue;
                    record.isLocked = value;
                }
                else
                {
                    if (record.isFavorite == value) continue;
                    record.isFavorite = value;
                }
                changed++;
            }
            if (changed > 0) InventoryChanged?.Invoke();
            return changed;
        }

        public bool CanSell(EquipmentRecord record)
        {
            return record != null && !record.isLocked && !record.isFavorite &&
                string.IsNullOrEmpty(GetEquippedOwner(record.uniqueId));
        }

        internal bool CanDeliverEquipment(EquipmentRecord record) =>
            record != null && EquipmentEnhancement.Level(record) >= MaxEnhancedEquipmentLevel &&
            CanSell(record);

        // A single inventory scan and one equipped-ID snapshot avoid rescanning
        // the entire owned-monster list for every matching God Rare item.
        // TryTransferEquipmentDelivery still validates the selected live item.
        internal List<EquipmentRecord> GetDeliveryCandidates(string equipmentId)
        {
            var results = new List<EquipmentRecord>();
            var equipped = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in playerEquipmentUniqueIds)
                if (!string.IsNullOrWhiteSpace(id)) equipped.Add(id);
            var monsters = Monsters;
            if (monsters != null)
                foreach (OwnedMonsterRecord monster in monsters.OwnedMonsters)
                {
                    if (monster?.equippedItemUniqueIds == null || string.IsNullOrEmpty(monster.uniqueId))
                        continue;
                    foreach (string id in monster.equippedItemUniqueIds)
                        if (!string.IsNullOrWhiteSpace(id)) equipped.Add(id);
                }
            foreach (EquipmentRecord record in inventory)
                if (record != null && record.equipmentId == equipmentId &&
                    EquipmentEnhancement.Level(record) >= MaxEnhancedEquipmentLevel &&
                    !record.isLocked && !record.isFavorite &&
                    (string.IsNullOrWhiteSpace(record.uniqueId) || !equipped.Contains(record.uniqueId)))
                    results.Add(record);
            return results;
        }

        internal bool TryTransferEquipmentDelivery(EquipmentRecord item, EquipmentRecord previous, Func<bool> persist)
        {
            if (!CanDeliverEquipment(item)) return false;
            // Delivery can replace a record in-place and roll back on save
            // failure. Rebuild on demand during persistence and after rollback.
            inventoryById = null;
            bool transferred;
            try { transferred = EquipmentDeliveryRules.TryTransfer(inventory, item, previous, persist); }
            finally { inventoryById = null; }
            if (!transferred) return false;

            try { InventoryChanged?.Invoke(); }
            catch (Exception exception) { Debug.LogException(exception, this); }
            return true;
        }

        /// <summary>
        /// Existing equipment baseValue x level is reused as its sale price.
        /// Does not remove or alter any equipped items.
        /// </summary>
        public long GetEquipmentSaleGold(EquipmentRecord record)
        {
            return record == null ? 0L : LongMath.SaturatingAdd(Math.Max(0L, GetScaledValue(record)),
                (long)RegionDeliveryManager.Amount(DeliveryBonus.EquipmentSale));
        }

        public bool TrySellEquipment(string uniqueId, out long earnedGold)
        {
            earnedGold = 0L;
            EquipmentRecord record = FindEquipment(uniqueId);
            if (!CanSell(record)) return false;

            GameManager game = GetComponent<GameManager>() ??
                FindFirstObjectByType<GameManager>();
            if (game == null) return false;

            earnedGold = GetEquipmentSaleGold(record);
            inventory.Remove(record);
            inventoryById?.Remove(record.uniqueId);
            long beforeGold = game.Gold;
            game.AddGold(earnedGold);
            earnedGold = game.Gold - beforeGold;
            InventoryChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// A snapshot of filtered unique IDs is passed in by the UI.
        /// Revalidate protection/equipment on the manager side so nothing
        /// protected can be sold between preview and confirmation.
        /// </summary>
        public int SellEquipmentBatch(IReadOnlyList<string> uniqueIds,
            out long earnedGold)
        {
            earnedGold = 0L;
            if (uniqueIds == null || uniqueIds.Count == 0) return 0;

            GameManager game = GetComponent<GameManager>() ??
                FindFirstObjectByType<GameManager>();
            if (game == null) return 0;

            var distinct = new HashSet<string>(StringComparer.Ordinal);
            var sold = new List<EquipmentRecord>();
            foreach (string id in uniqueIds)
            {
                if (string.IsNullOrWhiteSpace(id) || !distinct.Add(id))
                    continue;
                EquipmentRecord record = FindEquipment(id);
                if (!CanSell(record)) continue;
                earnedGold = LongMath.SaturatingAdd(
                    earnedGold, GetEquipmentSaleGold(record));
                sold.Add(record);
            }

            if (sold.Count == 0) return 0;
            foreach (EquipmentRecord record in sold)
            {
                inventory.Remove(record);
                inventoryById?.Remove(record.uniqueId);
            }
            long beforeGold = game.Gold;
            game.AddGold(earnedGold);
            earnedGold = game.Gold - beforeGold;
            InventoryChanged?.Invoke(); // once rather than once per row
            return sold.Count;
        }

        public EquipmentRecord FindEquipment(string uniqueId)
        {
            if (string.IsNullOrWhiteSpace(uniqueId)) return null;
            if (inventoryById == null)
            {
                inventoryById = new Dictionary<string, EquipmentRecord>(inventory.Count, StringComparer.Ordinal);
                foreach (EquipmentRecord record in inventory)
                    if (record != null && !string.IsNullOrWhiteSpace(record.uniqueId))
                        inventoryById[record.uniqueId] = record;
            }
            return inventoryById.TryGetValue(uniqueId, out EquipmentRecord found) ? found : null;
        }

        public EquipmentSO GetEquipmentDefinition(string equipmentId)
        {
            EquipmentCatalogSO catalog = EquipmentCatalogSO.Load();
            return catalog != null ? catalog.GetEquipment(equipmentId) : null;
        }

        /// <summary>
        /// CSV values define the boost at Lv1. Each stat/elemental resistance
        /// and drop rate scales linearly with the instance's equipment level.
        /// Original SO modifiers are never mutated.
        /// </summary>
        public StatPercentageModifiers GetScaledModifiers(EquipmentRecord record)
        {
            return GetScaledModifiers(record, EquipmentEnhancement.Level(record));
        }

        public StatPercentageModifiers GetScaledModifiers(EquipmentRecord record,
            int effectiveLevel, bool includeDropOptions = true)
        {
            EquipmentSO def = record != null
                ? GetEquipmentDefinition(record.equipmentId) : null;
            if (def == null)
                return StatPercentageModifiers.CreateZero();

            float scale = Mathf.Clamp(effectiveLevel,
                MinEquipmentLevel, MaxEnhancedEquipmentLevel);
            StatPercentageModifiers src = def.modifiers ?? StatPercentageModifiers.CreateZero();
            ElementResistanceSet r = src.resistanceBonus;
            var result = new StatPercentageModifiers
            {
                maxHp = src.maxHp * scale,
                maxMp = src.maxMp * scale,
                attack = src.attack * scale,
                magic = src.magic * scale,
                defense = src.defense * scale,
                magicDefense = src.magicDefense * scale,
                criticalRate = src.criticalRate * scale,
                criticalMultiplier = src.criticalMultiplier * scale,
                moveSpeed = src.moveSpeed * scale,
                attackSpeed = src.attackSpeed * scale,
                attackRange = src.attackRange * scale,
                dropRateBonus = src.dropRateBonus * scale + EquipmentReforging.DropRateBonus(record),
                resistanceBonus = new ElementResistanceSet
                {
                    fire = r != null ? r.fire * scale : 0f,
                    water = r != null ? r.water * scale : 0f,
                    wind = r != null ? r.wind * scale : 0f,
                    lightning = r != null ? r.lightning * scale : 0f,
                    light = r != null ? r.light * scale : 0f,
                    dark = r != null ? r.dark * scale : 0f
                }
            };
            if (includeDropOptions && record.dropOptions != null)
            {
                foreach (var option in record.dropOptions)
                {
                    float value = option.percent / 100f;
                    switch (option.kind)
                    {
                        case EquipmentOptionKind.MaxHp: result.maxHp += value; break;
                        case EquipmentOptionKind.Fire: result.resistanceBonus.fire += value; break;
                        case EquipmentOptionKind.Water: result.resistanceBonus.water += value; break;
                        case EquipmentOptionKind.Wind: result.resistanceBonus.wind += value; break;
                        case EquipmentOptionKind.Lightning: result.resistanceBonus.lightning += value; break;
                        case EquipmentOptionKind.Light: result.resistanceBonus.light += value; break;
                        case EquipmentOptionKind.Dark: result.resistanceBonus.dark += value; break;
                    }
                }
            }
            return result;
        }

        internal double OptionBonus(string owner, EquipmentOptionKind kind)
        {
            if (string.IsNullOrEmpty(owner)) return 0d;
            IReadOnlyList<string> ids = owner == "player" ? playerEquipmentUniqueIds :
                Monsters?.FindOwnedMonster(owner)?.equippedItemUniqueIds;
            if (ids == null) return 0d;

            double total = 0d;
            foreach (string id in ids)
            {
                if (string.IsNullOrEmpty(id)) continue;
                var options = FindEquipment(id)?.dropOptions;
                if (options == null) continue;

                foreach (var option in options)
                    if (option.kind == kind) total += option.percent;
            }
            return total;
        }

        internal int[] GetOptionTotals(IReadOnlyList<string> equippedIds)
        {
            var totals = new int[EquipmentDropOptions.KindCount];
            foreach (string id in equippedIds)
            {
                if (string.IsNullOrEmpty(id)) continue;
                var options = FindEquipment(id)?.dropOptions;
                if (options == null) continue;

                foreach (var option in options)
                    if ((uint)option.kind < (uint)totals.Length)
                        totals[(int)option.kind] += option.percent;
            }
            return totals;
        }

        public List<StatPercentageModifiers> GetEquippedModifiers(
            IReadOnlyList<string> equippedIds)
        {
            var results = new List<StatPercentageModifiers>(MaxEquipmentSlots);
            if (equippedIds == null) return results;
            foreach (string id in equippedIds)
            {
                EquipmentRecord record = FindEquipment(id);
                if (record != null)
                    results.Add(GetScaledModifiers(record));
            }
            return results;
        }

        public string GetEquippedOwner(string uniqueId)
        {
            if (string.IsNullOrWhiteSpace(uniqueId)) return "";
            if (playerEquipmentUniqueIds.Contains(uniqueId)) return "プレイヤー";

            MonsterManager monsters = Monsters;
            if (monsters == null) return "";
            foreach (OwnedMonsterRecord monster in monsters.OwnedMonsters)
                if (monster?.equippedItemUniqueIds != null &&
                    monster.equippedItemUniqueIds.Contains(uniqueId))
                    return monster.uniqueId;
            return "";
        }

        // Assign an item to a chosen slot. A replaced item remains in inventory.
        // One physical equipment instance cannot be worn by multiple owners.
        public bool EquipToPlayer(string uniqueId, int slot) =>
            EquipInternal(null, uniqueId, slot);

        public bool EquipToPlayer(string uniqueId) =>
            EquipToPlayer(uniqueId, FirstEmptySlot(playerEquipmentUniqueIds));

        public bool EquipToMonster(OwnedMonsterRecord monster, string uniqueId, int slot) =>
            monster != null && EquipInternal(monster, uniqueId, slot);

        public bool EquipToMonster(OwnedMonsterRecord monster, string uniqueId) =>
            monster != null && EquipToMonster(monster, uniqueId,
                FirstEmptySlot(monster.equippedItemUniqueIds));

        private static int FirstEmptySlot(IReadOnlyList<string> slots)
        {
            if (slots == null) return 0;
            for (int i = 0; i < MaxEquipmentSlots; i++)
                if (i >= slots.Count || string.IsNullOrWhiteSpace(slots[i]))
                    return i;
            return -1;
        }

        private bool EquipInternal(OwnedMonsterRecord monster, string uniqueId, int slot)
        {
            if (FindEquipment(uniqueId) == null ||
                slot < 0 || slot >= MaxEquipmentSlots)
                return false;

            List<string> slots = monster == null
                ? playerEquipmentUniqueIds : monster.equippedItemUniqueIds;
            if (slots == null)
            {
                slots = new List<string>(MaxEquipmentSlots);
                monster.equippedItemUniqueIds = slots;
            }

            string owner = GetEquippedOwner(uniqueId);
            string intendedOwner = monster == null ? "プレイヤー" : monster.uniqueId;
            if (!string.IsNullOrEmpty(owner) && owner != intendedOwner)
                return false;

            while (slots.Count < MaxEquipmentSlots)
                slots.Add(string.Empty);

            if (slots[slot] == uniqueId)
                return true;

            int oldIndex = slots.IndexOf(uniqueId);
            if (oldIndex >= 0)
                slots[oldIndex] = slots[slot]; // Swap slots if already worn.

            slots[slot] = uniqueId;
            InventoryChanged?.Invoke();
            EquipmentChanged?.Invoke();
            return true;
        }

        public bool UnequipFromPlayer(string uniqueId)
        {
            int index = playerEquipmentUniqueIds.IndexOf(uniqueId);
            if (index < 0) return false;
            playerEquipmentUniqueIds[index] = string.Empty;
            InventoryChanged?.Invoke();
            EquipmentChanged?.Invoke();
            return true;
        }

        public bool UnequipFromMonster(OwnedMonsterRecord monster, string uniqueId)
        {
            if (monster == null || monster.equippedItemUniqueIds == null)
                return false;
            int index = monster.equippedItemUniqueIds.IndexOf(uniqueId);
            if (index < 0) return false;
            monster.equippedItemUniqueIds[index] = string.Empty;
            InventoryChanged?.Invoke();
            EquipmentChanged?.Invoke();
            return true;
        }

        public bool UnequipCurrentOwner(string uniqueId)
        {
            if (UnequipFromPlayer(uniqueId)) return true;
            MonsterManager monsters = Monsters;
            if (monsters == null) return false;
            foreach (OwnedMonsterRecord record in monsters.OwnedMonsters)
                if (UnequipFromMonster(record, uniqueId)) return true;
            return false;
        }

        /// <summary>
        /// Remove all three equipped items from the player, preserving their
        /// ownership in inventory and preserving fixed slot positions.
        /// One notification pair ensures stats/UI are recalculated only once.
        /// </summary>
        public bool UnequipAllFromPlayer()
        {
            if (!ClearEquippedSlots(playerEquipmentUniqueIds))
                return false;

            InventoryChanged?.Invoke();
            EquipmentChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Remove all equipment from only this owned monster. Other party
        /// members and player equipment are not affected.
        /// </summary>
        public bool UnequipAllFromMonster(OwnedMonsterRecord monster)
        {
            if (monster == null ||
                !ClearEquippedSlots(monster.equippedItemUniqueIds))
                return false;

            InventoryChanged?.Invoke();
            EquipmentChanged?.Invoke();
            return true;
        }

        internal bool ApplyPresetEquipment(IReadOnlyList<PartyPresetActor> actors)
        {
            var taken = new HashSet<string>(StringComparer.Ordinal);
            var targets = new HashSet<string>(StringComparer.Ordinal);
            bool changed = false;
            foreach (PartyPresetActor actor in actors)
            {
                targets.Add(actor.ownerId);
                IReadOnlyList<string> current = actor.ownerId == "player"
                    ? playerEquipmentUniqueIds : Monsters.FindOwnedMonster(actor.ownerId).equippedItemUniqueIds;
                for (int i = 0; i < MaxEquipmentSlots; i++)
                {
                    string a = current != null && i < current.Count ? current[i] : string.Empty;
                    if ((a ?? string.Empty) != (actor.equipmentIds[i] ?? string.Empty)) changed = true;
                }
                foreach (string id in actor.equipmentIds)
                    if (!string.IsNullOrWhiteSpace(id)) taken.Add(id);
            }
            for (int i = 0; i < playerEquipmentUniqueIds.Count; i++)
                if (targets.Contains("player") || taken.Contains(playerEquipmentUniqueIds[i])) playerEquipmentUniqueIds[i] = string.Empty;
            if (Monsters != null) foreach (OwnedMonsterRecord record in Monsters.OwnedMonsters)
            {
                if (record?.equippedItemUniqueIds == null) continue;
                for (int i = 0; i < record.equippedItemUniqueIds.Count; i++)
                    if (targets.Contains(record.uniqueId) || taken.Contains(record.equippedItemUniqueIds[i]))
                    {
                        if (!targets.Contains(record.uniqueId) && !string.IsNullOrWhiteSpace(record.equippedItemUniqueIds[i])) changed = true;
                        record.equippedItemUniqueIds[i] = string.Empty;
                    }
            }
            foreach (PartyPresetActor actor in actors)
            {
                if (actor.ownerId == "player")
                {
                    playerEquipmentUniqueIds.Clear();
                    playerEquipmentUniqueIds.AddRange(actor.equipmentIds);
                }
                else Monsters.FindOwnedMonster(actor.ownerId).equippedItemUniqueIds = new List<string>(actor.equipmentIds);
            }
            return changed;
        }

        // Monster sales clear slot ownership silently before the sale is
        // committed, then refresh equipment listeners once for the whole batch.
        internal bool ClearMonsterEquipmentForSale(OwnedMonsterRecord monster) =>
            monster != null && ClearEquippedSlots(monster.equippedItemUniqueIds);

        internal void NotifyMonsterSaleEquipmentChanged() =>
            NotifyPresetEquipmentChanged();

        internal void NotifyPresetEquipmentChanged()
        {
            InventoryChanged?.Invoke();
            EquipmentChanged?.Invoke();
        }

        private static bool ClearEquippedSlots(List<string> slots)
        {
            if (slots == null) return false;

            bool changed = false;
            for (int i = 0; i < slots.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(slots[i]))
                    continue;

                slots[i] = string.Empty;
                changed = true;
            }

            return changed;
        }

        /// <summary>
        /// Repair obsolete saves where an item could be worn simultaneously
        /// by player and multiple monsters. Player assignment wins.
        /// </summary>
        public void NormalizeMonsterEquipment()
        {
            MonsterManager monsters = Monsters;
            if (monsters == null) return;

            var taken = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < playerEquipmentUniqueIds.Count; i++)
            {
                string id = playerEquipmentUniqueIds[i];
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (FindEquipment(id) == null || !taken.Add(id))
                    playerEquipmentUniqueIds[i] = string.Empty;
            }

            foreach (OwnedMonsterRecord monster in monsters.OwnedMonsters)
            {
                if (monster == null) continue;
                monster.equippedItemUniqueIds ??= new List<string>();
                List<string> slots = monster.equippedItemUniqueIds;
                for (int i = 0; i < slots.Count; i++)
                {
                    string id = slots[i];
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    if (i >= MaxEquipmentSlots ||
                        FindEquipment(id) == null || !taken.Add(id))
                        slots[i] = string.Empty;
                }
                if (slots.Count > MaxEquipmentSlots)
                    slots.RemoveRange(MaxEquipmentSlots,
                        slots.Count - MaxEquipmentSlots);
            }

            InventoryChanged?.Invoke();
            EquipmentChanged?.Invoke();
        }
    }
}
