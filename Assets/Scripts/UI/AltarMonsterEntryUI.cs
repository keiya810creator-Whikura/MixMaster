using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MixMaster.Core;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class AltarMonsterEntryUI : MonoBehaviour
    {
        [Header("Monster")]
        [SerializeField] private Image monsterIcon;
        [SerializeField] private TMP_Text monsterNameText;

        [Header("Material")]
        [SerializeField] private Image materialIcon;
        [SerializeField] private TMP_Text materialNameText;
        [SerializeField] private TMP_Text materialCountText;

        [Header("Spawn Upgrade")]
        [SerializeField] private TMP_Text spawnLevelText;
        [SerializeField] private TMP_Text spawnValueText;
        [SerializeField] private TMP_Text spawnCostText;
        [SerializeField] private Button spawnUpgradeButton;

        [Header("Monster Drop Upgrade")]
        [SerializeField] private TMP_Text dropLevelText;
        [SerializeField] private TMP_Text dropValueText;
        [SerializeField] private TMP_Text dropCostText;
        [SerializeField] private Button dropUpgradeButton;

        private string mapId;
        private MonsterSO monster;
        private AltarManager altarManager;
        private MaterialInventoryManager inventoryManager;
        private SpawnManager spawnManager;
        private FacilityAccordionCard card;
        private Button spawnMaxButton, dropMaxButton;

        public void Bind(
            string currentMapId,
            MonsterSO definition,
            AltarManager altar,
            MaterialInventoryManager inventory,
            SpawnManager spawn)
        {
            mapId =
                currentMapId ?? string.Empty;

            monster = definition;
            altarManager = altar;
            inventoryManager = inventory;
            spawnManager = spawn;

            BuildFoldout();

            // Buttons may be assigned by the Editor prefab generator before
            // Bind, so configure them here instead of relying on Awake.
            HoldToUpgradeButton.Attach(spawnUpgradeButton,
                TryUpgradeSpawn, SaveUpgradeProgress);
            HoldToUpgradeButton.Attach(dropUpgradeButton,
                TryUpgradeDrop, SaveUpgradeProgress);
            Refresh();
        }

        private void BuildFoldout()
        {
            if (card != null || !(transform is RectTransform root) || monsterNameText == null)
                return;
            card = new FacilityAccordionCard(root, monsterNameText, true);
            monsterNameText = card.Title;
            RectTransform materialLine = FacilityAccordionCard.Line(card.Body, "Material");
            FacilityAccordionCard.MoveImage(materialLine, materialIcon, 84f);
            RectTransform materialColumn = FacilityAccordionCard.Rect(materialLine, "MaterialTexts");
            FacilityAccordionCard.Stack(materialColumn, 0, 4f);
            FacilityAccordionCard.Element(materialColumn).flexibleWidth = 1f;
            FacilityAccordionCard.MoveText(materialColumn, materialNameText, 34f);
            FacilityAccordionCard.MoveText(materialColumn, materialCountText, 32f);

            FacilityAccordionCard.Text(card.Body, "LongPressHint", "長押しで連続レベルアップ", 32f, monsterNameText);
            FacilityAccordionCard.Text(card.Body, "SpawnHeading", "リスポーン強化", 36f, monsterNameText);
            FacilityAccordionCard.MoveText(card.Body, spawnLevelText, 34f);
            FacilityAccordionCard.MoveText(card.Body, spawnValueText, 34f);
            FacilityAccordionCard.MoveText(card.Body, spawnCostText, 32f);
            FacilityAccordionCard.MoveButton(card.Body, spawnUpgradeButton, 72f, 32f, "リスポーン強化（長押し可）");

            FacilityAccordionCard.Text(card.Body, "DropHeading", "モンスター獲得率強化", 36f, monsterNameText);
            FacilityAccordionCard.MoveText(card.Body, dropLevelText, 34f);
            FacilityAccordionCard.MoveText(card.Body, dropValueText, 34f);
            FacilityAccordionCard.MoveText(card.Body, dropCostText, 32f);
            FacilityAccordionCard.MoveButton(card.Body, dropUpgradeButton, 72f, 32f, "獲得率強化（長押し可）");
            spawnMaxButton = MaxUpgradeButton.Beside(spawnUpgradeButton, () => UpgradeMaximum(true));
            dropMaxButton = MaxUpgradeButton.Beside(dropUpgradeButton, () => UpgradeMaximum(false));
            card.HideUnusedOriginals();
        }

        public void Refresh()
        {
            if (monster == null ||
                altarManager == null ||
                inventoryManager == null)
            {
                if (card != null) card.Summary.text = "データを読み込めません。";
                SetButtonsInteractable(false, false);
                return;
            }

            MaterialSO material =
                monster.uniqueMaterial;

            AltarProgressRecord record =
                altarManager.GetOrCreateMonster(
                    mapId,
                    monster.monsterId);

            long owned =
                material != null
                    ? inventoryManager.GetAmount(material)
                    : 0L;

            RefreshIdentity(
                material,
                owned);

            RefreshSpawn(
                record,
                material,
                owned);

            RefreshMonsterDrop(
                record,
                material,
                owned);
            UpdateMaximum(record, material, owned);

            if (card != null)
            {
                card.SetIcon(monster.icon != null ? monster.icon : monster.sprite);
                card.Summary.text =
                    "リスポーン " + (spawnLevelText != null ? spawnLevelText.text : "") +
                    "　" + (spawnValueText != null ? spawnValueText.text : "") +
                    "\n獲得率 " + (dropLevelText != null ? dropLevelText.text : "") +
                    "　" + (dropValueText != null ? dropValueText.text : "");
            }
        }

        private void RefreshIdentity(
            MaterialSO material,
            long owned)
        {
            if (monsterIcon != null)
            {
                monsterIcon.sprite =
                    monster.icon != null
                        ? monster.icon
                        : monster.sprite;

                monsterIcon.enabled =
                    monsterIcon.sprite != null;
            }

            if (monsterNameText != null)
            {
                monsterNameText.text =
                    !string.IsNullOrWhiteSpace(monster.displayName)
                        ? monster.displayName
                        : monster.monsterId;
            }

            if (materialIcon != null)
            {
                materialIcon.sprite =
                    material != null
                        ? material.icon
                        : null;

                materialIcon.enabled =
                    materialIcon.sprite != null;
            }

            if (materialNameText != null)
            {
                materialNameText.text =
                    material == null
                        ? "素材未設定"
                        : (!string.IsNullOrWhiteSpace(material.displayName)
                            ? material.displayName
                            : material.materialId);
            }

            if (materialCountText != null)
            {
                materialCountText.text =
                    owned.ToString("N0") +
                    " / " +
                    MaterialInventoryManager
                        .MaxMaterialAmount
                        .ToString("N0");
            }
        }

        private void RefreshSpawn(
            AltarProgressRecord record,
            MaterialSO material,
            long owned)
        {
            int level =
                Mathf.Clamp(
                    record.spawnEfficiencyLevel,
                    0,
                    AltarBalance.SpawnEfficiencyMaxLevel);

            bool isMax =
                level >=
                AltarBalance.SpawnEfficiencyMaxLevel;

            if (spawnLevelText != null)
            {
                spawnLevelText.text =
                    "Lv " +
                    level +
                    " / " +
                    AltarBalance.SpawnEfficiencyMaxLevel;
            }

            if (spawnValueText != null)
            {
                float delay =
                    monster.baseRespawnInterval;

                bool canRespawn = true;

                if (spawnManager != null)
                {
                    canRespawn =
                        spawnManager.TryGetRespawnDelay(
                            monster.baseRespawnInterval,
                            level,
                            AltarBalance.SpawnEfficiencyMaxLevel,
                            record.postMaxRespawnEnabled,
                            record.postMaxRespawnDelayScale,
                            out delay);
                }

                if (!canRespawn)
                {
                    spawnValueText.text =
                        "出現停止";
                }
                else if (delay <= 0.0001f)
                {
                    spawnValueText.text =
                        "リスポーン: 即時";
                }
                else
                {
                    spawnValueText.text =
                        "リスポーン: " +
                        delay.ToString("0.##") +
                        "秒";
                }
            }

            long cost =
                AltarBalance.GetUpgradeCost(
                    level);

            if (spawnCostText != null)
            {
                spawnCostText.text =
                    isMax
                        ? "MAX"
                        : "必要素材 ×" +
                          cost.ToString("N0");
            }

            if (spawnUpgradeButton != null)
            {
                spawnUpgradeButton.interactable =
                    !isMax &&
                    material != null &&
                    owned >= cost;
            }
        }

        private void RefreshMonsterDrop(
            AltarProgressRecord record,
            MaterialSO material,
            long owned)
        {
            int level =
                Mathf.Clamp(
                    record.dropRateLevel,
                    0,
                    AltarBalance.MonsterDropRateMaxLevel);

            bool isMax =
                level >=
                AltarBalance.MonsterDropRateMaxLevel;

            if (dropLevelText != null)
            {
                dropLevelText.text =
                    "Lv " +
                    level +
                    " / " +
                    AltarBalance.MonsterDropRateMaxLevel;
            }

            if (dropValueText != null)
            {
                float rate =
                    altarManager.GetMonsterBodyDropRate(
                        mapId,
                        monster);

                dropValueText.text =
                    "モンスター獲得率: " +
                    (rate * 100f).ToString("0.###") +
                    "%";
            }

            long cost =
                AltarBalance.GetRecruitmentUpgradeCost(level);

            if (dropCostText != null)
            {
                dropCostText.text =
                    isMax
                        ? "MAX"
                        : "必要素材 ×" +
                          cost.ToString("N0");
            }

            if (dropUpgradeButton != null)
            {
                dropUpgradeButton.interactable =
                    !isMax &&
                    material != null &&
                    owned >= cost;
            }
        }

        private void UpdateMaximum(AltarProgressRecord record, MaterialSO material, long owned)
        {
            int countSpawn = 0, countDrop = 0;
            long spawnCost = 0L, dropCost = 0L;
            if (material != null)
            {
                countSpawn = UpgradeBatchBudget.AffordableLevels(Mathf.Clamp(record.spawnEfficiencyLevel, 0, AltarBalance.SpawnEfficiencyMaxLevel),
                    AltarBalance.SpawnEfficiencyMaxLevel, owned, AltarBalance.GetUpgradeCost, out spawnCost);
                countDrop = UpgradeBatchBudget.AffordableLevels(Mathf.Clamp(record.dropRateLevel, 0, AltarBalance.MonsterDropRateMaxLevel),
                    AltarBalance.MonsterDropRateMaxLevel, owned, AltarBalance.GetRecruitmentUpgradeCost, out dropCost);
            }
            MaxUpgradeButton.Set(spawnMaxButton, countSpawn, "素材 ×" + spawnCost.ToString("N0"));
            MaxUpgradeButton.Set(dropMaxButton, countDrop, "素材 ×" + dropCost.ToString("N0"));
        }

        private bool TryUpgradeSpawn() => Upgrade(false, true) > 0;
        private bool TryUpgradeDrop() => Upgrade(false, false) > 0;

        private int Upgrade(bool maximum, bool spawn)
        {
            if (!isActiveAndEnabled || monster == null || altarManager == null || inventoryManager == null)
                return 0;
            int count = altarManager.TryUpgradeMonster(mapId, monster, spawn, inventoryManager, maximum);
            Refresh();
            return count;
        }

        private void UpgradeMaximum(bool spawn)
        {
            if (Upgrade(true, spawn) <= 0) return;
            GameAudio.Play(SoundCue.Confirm);
            SaveUpgradeProgress();
        }

        private void SaveUpgradeProgress()
        {
            SaveManager save = FindFirstObjectByType<SaveManager>();
            save?.SaveGame();
        }

        private void SetButtonsInteractable(
            bool spawn,
            bool drop)
        {
            if (spawnUpgradeButton != null)
                spawnUpgradeButton.interactable = spawn;

            if (dropUpgradeButton != null)
                dropUpgradeButton.interactable = drop;
            if (!spawn) MaxUpgradeButton.Set(spawnMaxButton, 0, "");
            if (!drop) MaxUpgradeButton.Set(dropMaxButton, 0, "");
        }

        public void SetMonsterIcon(Image value) => monsterIcon = value;
        public void SetMonsterNameText(TMP_Text value) => monsterNameText = value;
        public void SetMaterialIcon(Image value) => materialIcon = value;
        public void SetMaterialNameText(TMP_Text value) => materialNameText = value;
        public void SetMaterialCountText(TMP_Text value) => materialCountText = value;
        public void SetSpawnLevelText(TMP_Text value) => spawnLevelText = value;
        public void SetSpawnValueText(TMP_Text value) => spawnValueText = value;
        public void SetSpawnCostText(TMP_Text value) => spawnCostText = value;
        public void SetSpawnUpgradeButton(Button value) => spawnUpgradeButton = value;
        public void SetDropLevelText(TMP_Text value) => dropLevelText = value;
        public void SetDropValueText(TMP_Text value) => dropValueText = value;
        public void SetDropCostText(TMP_Text value) => dropCostText = value;
        public void SetDropUpgradeButton(Button value) => dropUpgradeButton = value;
    }
}
