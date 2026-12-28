using System;
using System.Collections;
using System.Collections.Generic;
using MixMaster.Core;
using MixMaster.Player;
using MixMaster.UI;
using UnityEngine;

namespace MixMaster.World
{
    public sealed class DungeonEquipmentAward
    {
        public EquipmentSO definition;
        public int level;
        public bool wasAutoSold;
        public bool fromDangerRoute;
        // Cached when awarded so auto-sold items remain inspectable.
        public StatPercentageModifiers scaledModifiers;
        public EquipmentDropOption[] dropOptions;
    }

    public sealed class DungeonRewardReport
    {
        public string mapName;
        public MaterialSO dungeonMaterial;
        public long actualMaterialAmount;
        public int defeatedMidBosses;
        public long actualDangerMaterialAmount;
        public readonly List<DungeonEquipmentAward> equipment =
            new List<DungeonEquipmentAward>();
    }

    /// <summary>
    /// Session-bound reward ledger. Roll normal-monster equipment on death,
    /// but grant rewards only once when the final boss chest is absorbed.
    /// Abandoning the dungeon discards unclaimed drops.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DungeonRewardManager : MonoBehaviour
    {
        [Header("Rare equipment drop (normal dungeon monsters only)")]
        [SerializeField, Range(0f, 1f)] private float normalEquipmentDropChance =
            0.0005f;

        [Header("Equipment reward level")]
        [SerializeField, Range(1, 100)] private int baseMinimumEquipmentLevel = 1;
        [SerializeField, Range(1, 100)] private int baseMaximumEquipmentLevel = 100;
        [SerializeField, Min(0)] private long equipmentBaseValue = 1L;

        [Header("Boss chest guaranteed rewards")]
        [SerializeField, Min(0)] private int dungeonMaterialPerClear = 10;
        [SerializeField, Min(0)] private int extraMaterialPerMidBoss = 2;
        [SerializeField, Min(1)] private int baseBossEquipmentCount = 1;

        [Header("Chest appearance")]
        [Tooltip("Leave empty to use a simple runtime-generated chest sprite.")]
        [SerializeField] private Sprite chestSprite;
        [SerializeField] private GameObject chestPrefab;

        private readonly List<EquipmentSO> pendingEquipment =
            new List<EquipmentSO>();

        private sealed class GroundEquipmentDrop
        {
            public EquipmentSO definition;
            public DungeonRewardChestPickup pickup;
        }

        private readonly List<GroundEquipmentDrop> groundDrops =
            new List<GroundEquipmentDrop>();

        private DungeonManager dungeon;
        private DungeonEnemySpawner spawner;
        private DungeonMapGenerator mapGenerator;
        private EquipmentManager equipment;
        private MaterialInventoryManager materials;
        private DungeonRewardChestPickup activeChest;
        private DungeonResultPanelUI results;
        private bool chestAbsorbed;
        private bool sessionActive;
        private MapSO sourceMap;

        private const int DangerRewardVariantsPerGroup = 25;
        private long dangerGold;
        private long dangerMaterials;
        private int dangerEquipmentCount;
        private int dangerEquipmentLevel;
        private bool dangerRewardAwarded;
        private long actualDangerMaterialAmount;
        private readonly List<DungeonEquipmentAward> dangerEquipment = new List<DungeonEquipmentAward>();

        private void OnEnable()
        {
            dungeon = GetComponent<DungeonManager>() ??
                FindFirstObjectByType<DungeonManager>();
            spawner = GetComponent<DungeonEnemySpawner>() ??
                FindFirstObjectByType<DungeonEnemySpawner>();
            mapGenerator = GetComponent<DungeonMapGenerator>() ??
                FindFirstObjectByType<DungeonMapGenerator>();
            equipment = GetComponent<EquipmentManager>() ??
                FindFirstObjectByType<EquipmentManager>();
            materials = GetComponent<MaterialInventoryManager>() ??
                FindFirstObjectByType<MaterialInventoryManager>();

            if (dungeon != null)
            {
                dungeon.FinalBossDefeated += HandleFinalBossDefeated;
                dungeon.DungeonEnded += HandleDungeonEnded;
            }
            if (spawner != null)
            {
                spawner.NormalEnemyDefeated += HandleNormalEnemyDefeated;
                spawner.DangerRoomSpawned += HandleDangerRoomSpawned;
                spawner.DangerRoomCleared += HandleDangerRoomCleared;
            }
            if (mapGenerator != null)
            {
                mapGenerator.DungeonMapReady += HandleMapReady;
            }
        }

        private void OnDisable()
        {
            if (dungeon != null)
            {
                dungeon.FinalBossDefeated -= HandleFinalBossDefeated;
                dungeon.DungeonEnded -= HandleDungeonEnded;
            }
            if (spawner != null)
            {
                spawner.NormalEnemyDefeated -= HandleNormalEnemyDefeated;
                spawner.DangerRoomSpawned -= HandleDangerRoomSpawned;
                spawner.DangerRoomCleared -= HandleDangerRoomCleared;
            }
            if (mapGenerator != null)
            {
                mapGenerator.DungeonMapReady -= HandleMapReady;
            }
            Cleanup();
        }

        private void HandleMapReady(DungeonLayout layout)
        {
            Cleanup();
            sourceMap = mapGenerator.SourceMap;
            sessionActive = true;
            if (layout.DangerRoom != null && sourceMap != null)
                RollDangerReward();
        }

        private void HandleDangerRoomSpawned()
        {
            if (!sessionActive || chestAbsorbed) return;

            GameAudio.Play(SoundCue.Danger);
            StageNameBannerUI.Show("危険ルートに侵入\n突破報酬  " +
                FormatDangerReward(dangerGold, dangerMaterials, dangerEquipmentCount));
        }

        private void HandleDangerRoomCleared()
        {
            if (sessionActive && !chestAbsorbed)
                AwardDangerReward();
        }

        private void RollDangerReward()
        {
            // Four reward groups with 25 distinct amounts/levels each.
            int roll = UnityEngine.Random.Range(0, 4 * DangerRewardVariantsPerGroup);
            int tier = roll % DangerRewardVariantsPerGroup;
            long mapLevel = Math.Max(1, sourceMap.normalMonsterLevel);
            long goldUnit = 1000L * mapLevel;
            switch (roll / DangerRewardVariantsPerGroup)
            {
                case 0:
                    dangerGold = goldUnit * (100L + 10L * tier);
                    break;
                case 1:
                    dangerMaterials = 500L + 50L * tier;
                    break;
                case 2:
                    dangerEquipmentCount = 3 + tier / 10;
                    int minimum = EquipmentManager.MaxEquipmentLevel - (DangerRewardVariantsPerGroup - 1);
                    int extra = (int)RegionDeliveryManager.Amount(DeliveryBonus.DungeonEquipmentMinimum);
                    dangerEquipmentLevel = minimum + Math.Max(tier, extra);
                    break;
                default:
                    dangerGold = goldUnit * (60L + 5L * tier);
                    dangerMaterials = 250L + 25L * tier;
                    dangerEquipmentCount = 2;
                    dangerEquipmentLevel = EquipmentManager.MaxEquipmentLevel;
                    break;
            }

            if (materials == null || sourceMap.dungeonMaterial == null ||
                string.IsNullOrWhiteSpace(sourceMap.dungeonMaterial.materialId))
            {
                dangerGold += goldUnit * dangerMaterials / 5;
                dangerMaterials = 0;
            }
            else
                dangerMaterials = EquipmentDropOptions.IncreaseQuantity(dangerMaterials,
                    EquipmentDropOptions.PartyBonus(EquipmentOptionKind.DungeonMaterial));
            dangerMaterials = RegionDeliveryManager.Add(dangerMaterials, DeliveryBonus.DangerClearMaterial);
            if (equipment == null || sourceMap.dungeonEquipment == null ||
                !sourceMap.dungeonEquipment.Exists(item => item != null &&
                    !string.IsNullOrWhiteSpace(item.equipmentId)))
            {
                dangerGold += goldUnit * dangerEquipmentCount * dangerEquipmentLevel / 2;
                dangerEquipmentCount = 0;
            }
        }

        private string FormatDangerReward(long gold, long material, int gearCount)
        {
            var rewards = new List<string>(3);
            if (gold > 0) rewards.Add(gold.ToString("N0") + " G");
            if (material > 0)
            {
                MaterialSO definition = sourceMap.dungeonMaterial;
                string name = string.IsNullOrWhiteSpace(definition.displayName)
                    ? definition.materialId : definition.displayName;
                rewards.Add(name + " ×" + material.ToString("N0"));
            }
            if (gearCount > 0)
                rewards.Add($"ダンジョン装備 Lv.{dangerEquipmentLevel} ×{gearCount}");
            return rewards.Count > 0 ? string.Join("・", rewards) : "所持上限";
        }

        private void AwardDangerReward()
        {
            if (dangerRewardAwarded) return;
            dangerRewardAwarded = true;
            long actualGold = 0L;
            if (dangerGold > 0 && GameManager.Instance != null)
            {
                long before = GameManager.Instance.Gold;
                GameManager.Instance.AddGold(dangerGold);
                actualGold = GameManager.Instance.Gold - before;
            }

            actualDangerMaterialAmount = dangerMaterials > 0
                ? materials.AddMaterial(sourceMap.dungeonMaterial, dangerMaterials) : 0L;
            equipment?.BeginRewardBatch();
            try
            {
                for (int i = 0; i < dangerEquipmentCount; i++)
                {
                    DungeonEquipmentAward award = GrantEquipment(
                        RollEquipmentDefinition(), dangerEquipmentLevel, fromDangerRoute: true);
                    if (award != null)
                        dangerEquipment.Add(award);
                }
            }
            finally { equipment?.EndRewardBatch(); }

            if (GetSaveManager()?.SaveGame() != true)
                Debug.LogWarning("[DungeonReward] 危険ルートの突破報酬を保存できませんでした。", this);
            StageNameBannerUI.Show("危険ルート突破\n獲得  " +
                FormatDangerReward(actualGold, actualDangerMaterialAmount, dangerEquipment.Count));
        }

        private DungeonEquipmentAward GrantEquipment(EquipmentSO definition, int level,
            bool fromDangerRoute = false)
        {
            if (definition == null || equipment == null) return null;

            EquipmentRecord created = equipment.CreateEquipment(
                definition.equipmentId, level, equipmentBaseValue, true, sourceMap?.mapId, fromDangerRoute);
            if (created == null) return null;

            return new DungeonEquipmentAward
            {
                definition = definition,
                level = created.level,
                wasAutoSold = equipment.FindEquipment(created.uniqueId) == null,
                fromDangerRoute = fromDangerRoute,
                scaledModifiers = equipment.GetScaledModifiers(created, created.level, includeDropOptions: false),
                dropOptions = created.dropOptions
            };
        }

        private void HandleNormalEnemyDefeated(
            MonsterSO monster, Vector3 worldPosition)
        {
            if (!sessionActive || chestAbsorbed || dungeon == null ||
                !dungeon.IsDungeonActive)
                return;

            double chance = DungeonUpgradeBalance.NormalEquipmentChance(normalEquipmentDropChance,
                SkillProgressionManager.PartyBonus(SkillPassiveType.EquipmentDrop));
#if UNITY_EDITOR
            if (TestModeManager.GuaranteedDropsActive) chance = 1d;
#endif
            if (chance < 1d && UnityEngine.Random.value >= chance)
                return;

            EquipmentSO reward = RollEquipmentDefinition();
            if (reward == null) return;

            // Normal equipment also appears on the ground and is absorbed.
            // The rolled item is stored in the dungeon ledger until clear.
            var obj = new GameObject(
                "DungeonRareEquipment_" + reward.equipmentId);
            obj.transform.position = worldPosition;
            var pickup = obj.AddComponent<DungeonRewardChestPickup>();
            var player = FindFirstObjectByType<PlayerController>();
            var tracked = new GroundEquipmentDrop
            {
                definition = reward,
                pickup = pickup
            };
            groundDrops.Add(tracked);
            pickup.Initialize(reward.icon,
                player != null ? player.transform : null, () =>
                {
                    if (sessionActive && !chestAbsorbed)
                        pendingEquipment.Add(reward);
                    groundDrops.Remove(tracked);
                });
            // Only normal-enemy rare equipment drops are scaled down.
            // The final boss chest retains its full default size.
            pickup.transform.localScale = Vector3.one * 0.1f;
            pickup.SetTint(new Color(0.5f, 0.96f, 1f));
            // No per-drop log: frequent drops otherwise allocate strings/log stacks.
        }

        private void HandleFinalBossDefeated(Vector3 position)
        {
            if (!sessionActive || chestAbsorbed ||
                activeChest != null || dungeon == null ||
                !dungeon.IsDungeonActive)
                return;

            GameAudio.Play(SoundCue.Clear);

            // The source map reference is stable until the dungeon ends.
            if (sourceMap == null && mapGenerator != null)
                sourceMap = mapGenerator.SourceMap;

            var player = FindFirstObjectByType<PlayerController>();
            if (player == null)
            {
                Debug.LogWarning("[DungeonReward] Playerが見つかりません。", this);
                // Stay in session; the chest will seek the player if found
                // on a subsequent frame.
            }

            GameObject chest;
            if (chestPrefab != null)
                chest = Instantiate(chestPrefab, position, Quaternion.identity);
            else
                chest = new GameObject("DungeonFinalBossChest");
            chest.name = "DungeonFinalBossChest";
            chest.transform.position = position;

            // Do not parent it to the dungeon Grid: parent scale must not
            // change the visual or absorption speed.
            activeChest = chest.GetComponent<DungeonRewardChestPickup>();
            if (activeChest == null)
                activeChest = chest.AddComponent<DungeonRewardChestPickup>();

            activeChest.Initialize(chestSprite,
                player != null ? player.transform : null, ClaimAndShowResult);
        }

        private EquipmentSO RollEquipmentDefinition()
        {
            if (sourceMap == null && mapGenerator != null)
                sourceMap = mapGenerator.SourceMap;

            List<EquipmentSO> pool =
                sourceMap != null ? sourceMap.dungeonEquipment : null;
            if (pool == null || pool.Count == 0)
                return null;

            int validCount = 0;
            foreach (EquipmentSO item in pool)
                if (item != null && !string.IsNullOrWhiteSpace(item.equipmentId))
                    validCount++;

            if (validCount == 0) return null;
            int index = UnityEngine.Random.Range(0, validCount);
            foreach (EquipmentSO item in pool)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.equipmentId))
                    continue;
                if (index-- == 0) return item;
            }
            return null;
        }

        private void ClaimAndShowResult()
        {
            // Called at most once even if Update/physics delivers repeated
            // chest pickup callbacks.
            if (chestAbsorbed || !sessionActive || dungeon == null ||
                !dungeon.IsDungeonActive)
                return;

            chestAbsorbed = true;
            activeChest = null;

            // A rare monster drop that has not reached the player yet
            // is still credited at successful final-boss chest collection.
            foreach (GroundEquipmentDrop drop in groundDrops)
            {
                if (drop.definition != null)
                    pendingEquipment.Add(drop.definition);
                if (drop.pickup != null)
                    Destroy(drop.pickup.gameObject);
            }
            groundDrops.Clear();
            if (sourceMap == null && mapGenerator != null)
                sourceMap = mapGenerator.SourceMap;

            var report = new DungeonRewardReport
            {
                mapName = sourceMap != null &&
                    !string.IsNullOrWhiteSpace(sourceMap.displayName)
                    ? sourceMap.displayName : dungeon.EntranceMapId,
                dungeonMaterial = sourceMap != null
                    ? sourceMap.dungeonMaterial : null,
                defeatedMidBosses = dungeon.DefeatedSideBosses,
                actualDangerMaterialAmount = this.actualDangerMaterialAmount
            };

            report.equipment.AddRange(dangerEquipment);

            if (materials != null && report.dungeonMaterial != null)
            {
                long baseMaterial = LongMath.SaturatingAdd(
                    Math.Max(0L, dungeonMaterialPerClear),
                    10L * dungeon.GetAppliedDungeonUpgradeLevel(
                        DungeonUpgradeType.ClearMaterial));
                long perMidBoss = LongMath.SaturatingAdd(
                    Math.Max(0L, extraMaterialPerMidBoss),
                    2L * dungeon.GetAppliedDungeonUpgradeLevel(
                        DungeonUpgradeType.MidBossMaterial));
                long materialTotal = LongMath.SaturatingAdd(
                    baseMaterial, LongMath.SaturatingMultiply(
                        perMidBoss, Math.Max(0, dungeon.DefeatedSideBosses)));

                materialTotal = SkillPassiveRules.Increase(materialTotal,
                    SkillProgressionManager.PartyBonus(SkillPassiveType.DungeonMaterials));
                materialTotal = EquipmentDropOptions.IncreaseQuantity(materialTotal,
                    EquipmentDropOptions.PartyBonus(EquipmentOptionKind.DungeonMaterial));
                materialTotal = RegionDeliveryManager.Add(materialTotal, DeliveryBonus.DungeonClearMaterial);
                report.actualMaterialAmount = materials.AddMaterial(
                    report.dungeonMaterial, materialTotal);
            }

            int guaranteed = dungeon.GetFinalBossEquipmentCount(
                baseBossEquipmentCount);
            // Existing +1 per defeated mid-boss stays in place.
            guaranteed += dungeon.DefeatedSideBosses *
                dungeon.GetAppliedDungeonUpgradeLevel(
                    DungeonUpgradeType.MidBossEquipment);
            guaranteed=(int)Math.Min(int.MaxValue,(double)guaranteed+SkillProgressionManager.PartyBonus(SkillPassiveType.WeaponCount));
            for (int i = 0; i < guaranteed; i++)
            {
                EquipmentSO definition = RollEquipmentDefinition();
                if (definition != null)
                    pendingEquipment.Add(definition);
            }

            if (equipment != null)
            {
                int min = Mathf.Clamp(
                    baseMinimumEquipmentLevel +
                    dungeon.GetAppliedDungeonUpgradeLevel(DungeonUpgradeType.MinimumEquipmentLevel) +
                    (EncyclopediaManager.Instance?.MinimumEquipmentLevelBonus ?? 0) +
                    ((int)RegionDeliveryManager.Amount(DeliveryBonus.DungeonEquipmentMinimum)),
                    EquipmentManager.MinEquipmentLevel, EquipmentManager.MaxEquipmentLevel);
                int max = Mathf.Clamp(baseMaximumEquipmentLevel, min, EquipmentManager.MaxEquipmentLevel);
                equipment.BeginRewardBatch();
                try
                {
                    foreach (EquipmentSO definition in pendingEquipment)
                    {
                        int level = UnityEngine.Random.Range(min, max + 1);

                        DungeonEquipmentAward award = GrantEquipment(definition, level);
                        if (award != null)
                            report.equipment.Add(award);
                    }
                }
                finally { equipment.EndRewardBatch(); }
            }

            pendingEquipment.Clear();
            SaveManager save = GetComponent<SaveManager>() ??
                FindFirstObjectByType<SaveManager>();
            if (save != null && !save.SaveGame())
                Debug.LogWarning(
                    "[DungeonReward] 報酬は所持品に反映されましたが、" +
                    "セーブの確認ができませんでした。", this);

            var player = FindFirstObjectByType<PlayerController>();
            player?.SetCombatMovementLocked(true);
            var joystick = FindFirstObjectByType<FloatingJoystick>();
            joystick?.SetInteractionEnabled(false);

            results = DungeonResultPanelUI.Show(
                report, ReturnFromResult, RetryFromResult);
            if (results == null) ReturnFromResult();
        }

        private SaveManager GetSaveManager()
        {
            return GetComponent<SaveManager>() ??
                FindFirstObjectByType<SaveManager>();
        }

        private void ReturnFromResult()
        {
            if (!chestAbsorbed) return;
            RestoreFieldAfterResult();
            GetSaveManager()?.SaveGame();
        }

        private bool RetryFromResult()
        {
            if (!chestAbsorbed || dungeon == null ||
                !dungeon.IsDungeonActive ||
                mapGenerator == null || !mapGenerator.IsGenerated)
                return false;

            string mapId = dungeon.EntranceMapId;
            if (string.IsNullOrWhiteSpace(mapId))
                return false;

            // These are the original requested settings, NOT the effective
            // ones with room reduction already applied.
            DungeonGenerationSettings settings =
                dungeon.GetRetrySettings();

            // Ensure the previous clear rewards are durable before letting
            // the player enter another transient dungeon.
            SaveManager save = GetSaveManager();
            if (save == null || !save.SaveGame())
            {
                Debug.LogWarning(
                    "[DungeonReward] 再挑戦前の報酬セーブに失敗しました。", this);
                return false;
            }

            RestoreFieldAfterResult();
            // Save again after field restoration: persistentData must
            // contain the safe entrance position and exploration mode.
            if (!save.SaveGame())
                Debug.LogWarning(
                    "[DungeonReward] 帰還後のセーブを確認できませんでした。", this);

            // Unity's Destroy(root) is deferred until the end of this
            // frame. Waiting a frame prevents stale dungeon objects from
            // overlapping the new dungeon or blocking map generation.
            StartCoroutine(RetryAfterFieldRestored(mapId, settings));
            return true;
        }

        private void RestoreFieldAfterResult()
        {
            if (results != null)
            {
                results.Close();
                results = null;
            }

            PlayerController player =
                FindFirstObjectByType<PlayerController>();
            player?.SetCombatMovementLocked(false);
            FloatingJoystick joystick =
                FindFirstObjectByType<FloatingJoystick>();
            joystick?.SetInteractionEnabled(true);

            if (mapGenerator != null)
                mapGenerator.ReturnToEntrance();
            else
                dungeon?.EndDungeon();
        }

        private IEnumerator RetryAfterFieldRestored(
            string mapId, DungeonGenerationSettings settings)
        {
            yield return null;

            if (dungeon == null || dungeon.IsDungeonActive ||
                mapGenerator == null || mapGenerator.IsGenerated)
                yield break;

            dungeon.BeginDungeon(settings, mapId);
        }

        private void HandleDungeonEnded()
        {
            Cleanup();
        }

        private void Cleanup()
        {
            sessionActive = false;
            chestAbsorbed = false;
            dangerGold = dangerMaterials = 0L;
            dangerEquipmentCount = dangerEquipmentLevel = 0;
            dangerRewardAwarded = false;
            actualDangerMaterialAmount = 0L;
            dangerEquipment.Clear();
            pendingEquipment.Clear();
            foreach (GroundEquipmentDrop drop in groundDrops)
                if (drop.pickup != null)
                    Destroy(drop.pickup.gameObject);
            groundDrops.Clear();
            sourceMap = null;
            if (activeChest != null)
                Destroy(activeChest.gameObject);
            activeChest = null;
            if (results != null)
            {
                results.Close();
                results = null;
            }
            var player = FindFirstObjectByType<PlayerController>();
            player?.SetCombatMovementLocked(false);
            var joystick = FindFirstObjectByType<FloatingJoystick>();
            joystick?.SetInteractionEnabled(true);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            baseMinimumEquipmentLevel = Mathf.Clamp(baseMinimumEquipmentLevel, 1, 100);
            baseMaximumEquipmentLevel = Mathf.Clamp(baseMaximumEquipmentLevel,
                baseMinimumEquipmentLevel, 100);
            equipmentBaseValue = Math.Max(0L, equipmentBaseValue);
            dungeonMaterialPerClear = Mathf.Max(0, dungeonMaterialPerClear);
            extraMaterialPerMidBoss = Mathf.Max(0, extraMaterialPerMidBoss);
            baseBossEquipmentCount = Mathf.Max(1, baseBossEquipmentCount);
        }
#endif
    }
}

