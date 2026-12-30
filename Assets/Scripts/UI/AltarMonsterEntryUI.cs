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
        private FacilityUpgradeSheet details;
        private Button spawnMaxButton, dropMaxButton;
        private MapSO mapDefinition;
        private Slider respawnSlider;
        private TMP_Text respawnSettingText;
        private Button applyRespawnButton;
        private int shownRespawnSetting = -1;
        private float previewAutomaticDelay;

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
            mapDefinition = MapCatalogSO.Load()?.GetMap(mapId);
            shownRespawnSetting = -1;

            BuildFoldout();

            // Buttons may be assigned by the Editor prefab generator before
            // Bind, so configure them here instead of relying on Awake.
            HoldToUpgradeButton.Attach(spawnUpgradeButton,
                TryUpgradeSpawn, SaveUpgradeProgress);
            HoldToUpgradeButton.Attach(dropUpgradeButton,
                TryUpgradeDrop, SaveUpgradeProgress);
            Refresh();
        }

        internal void UseDetailsSheet(FacilityUpgradeSheet sheet)
        {
            details = sheet;
            card?.UseSheet(sheet);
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
            BuildRespawnControl();

            FacilityAccordionCard.Text(card.Body, "DropHeading", "モンスター獲得率強化", 36f, monsterNameText);
            FacilityAccordionCard.MoveText(card.Body, dropLevelText, 34f);
            FacilityAccordionCard.MoveText(card.Body, dropValueText, 34f);
            FacilityAccordionCard.MoveText(card.Body, dropCostText, 32f);
            FacilityAccordionCard.MoveButton(card.Body, dropUpgradeButton, 72f, 32f, "獲得率強化（長押し可）");
            spawnMaxButton = MaxUpgradeButton.Beside(spawnUpgradeButton, () => UpgradeMaximum(true));
            dropMaxButton = MaxUpgradeButton.Beside(dropUpgradeButton, () => UpgradeMaximum(false));
            card.HideUnusedOriginals();
        }

        private void BuildRespawnControl()
        {
            if (mapDefinition == null || mapDefinition.isTown) return;
            FacilityAccordionCard.Text(card.Body, "RespawnSettingHeading", "出現速度設定（このモンスター）", 36f, monsterNameText);
            FacilityAccordionCard.Text(card.Body, "RespawnSettingHint",
                "祭壇の強化Lvは変わりません。停止しても出現済みの敵は残ります。", 30f, monsterNameText);
            respawnSettingText = FacilityAccordionCard.Text(card.Body, "RespawnSettingValue", "", 32f, monsterNameText);

            // The full row is tappable on small phones. A separate Apply
            // button avoids a save write and timer reset for every drag event.
            var sliderRect = FacilityAccordionCard.Rect(card.Body, "RespawnSpeedSlider");
            FacilityAccordionCard.Element(sliderRect).minHeight =
                FacilityAccordionCard.Element(sliderRect).preferredHeight = 76f;
            Image hitArea = sliderRect.gameObject.AddComponent<Image>();
            hitArea.color = new Color(0f, 0f, 0f, .14f);
            respawnSlider = sliderRect.gameObject.AddComponent<Slider>();
            respawnSlider.direction = Slider.Direction.LeftToRight;
            respawnSlider.minValue = FieldRespawnRules.Stopped;
            respawnSlider.maxValue = FieldRespawnRules.Automatic;
            respawnSlider.wholeNumbers = true;

            var track = FacilityAccordionCard.Rect(sliderRect, "Track");
            track.anchorMin = new Vector2(0f, .39f);
            track.anchorMax = new Vector2(1f, .61f);
            track.offsetMin = new Vector2(26f, 0f);
            track.offsetMax = new Vector2(-26f, 0f);
            Image trackImage = track.gameObject.AddComponent<Image>();
            trackImage.color = new Color(.09f, .13f, .18f);
            trackImage.raycastTarget = false;
            var fill = FacilityAccordionCard.Rect(track, "Fill");
            InventoryUiFactory.Stretch(fill);
            Image fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.color = new Color(.32f, .72f, .85f);
            fillImage.raycastTarget = false;
            respawnSlider.fillRect = fill;

            var handleArea = FacilityAccordionCard.Rect(sliderRect, "HandleArea");
            InventoryUiFactory.Stretch(handleArea);
            handleArea.offsetMin = new Vector2(26f, 0f);
            handleArea.offsetMax = new Vector2(-26f, 0f);
            var handle = FacilityAccordionCard.Rect(handleArea, "Handle");
            handle.anchorMin = handle.anchorMax = new Vector2(.5f, .5f);
            handle.sizeDelta = new Vector2(52f, 64f);
            // Keep the full 52 x 64 drag rectangle and the 76-high tappable
            // row. Only the visible thumb is reduced, so touch precision and
            // the slider's endpoints do not change.
            var handleVisual = FacilityAccordionCard.Rect(handle, "Visual");
            handleVisual.anchorMin = handleVisual.anchorMax = new Vector2(.5f, .5f);
            handleVisual.pivot = new Vector2(.5f, .5f);
            handleVisual.anchoredPosition = Vector2.zero;
            handleVisual.sizeDelta = new Vector2(28f, 36f);
            Image handleImage = handleVisual.gameObject.AddComponent<Image>();
            handleImage.color = new Color(.85f, .93f, .98f);
            handleImage.raycastTarget = false;
            respawnSlider.handleRect = handle;
            respawnSlider.targetGraphic = handleImage;
            respawnSlider.onValueChanged.AddListener(_ => RefreshRespawnLabel());

            var presets = FacilityAccordionCard.Line(card.Body, "RespawnPresets", 72f);
            MakeRespawnPreset(presets, "停止", FieldRespawnRules.Stopped);
            MakeRespawnPreset(presets, "初期", FieldRespawnRules.Initial);
            MakeRespawnPreset(presets, "強化どおり", FieldRespawnRules.Automatic);
            applyRespawnButton = InventoryUiFactory.Button(card.Body, "ApplyRespawn", "設定を反映する",
                Vector2.zero, new Vector2(300f, 72f));
            FacilityAccordionCard.MoveButton(card.Body, applyRespawnButton, 72f, 32f);
            applyRespawnButton.onClick.AddListener(ApplyRespawnSetting);
            RefreshRespawnLabel();
        }

        private void MakeRespawnPreset(Transform parent, string label, int value)
        {
            Button button = InventoryUiFactory.Button(parent, "Preset" + value, label,
                Vector2.zero, new Vector2(160f, 72f));
            FacilityAccordionCard.MoveButton(parent, button, 72f, 30f);
            LayoutElement element = FacilityAccordionCard.Element((RectTransform)button.transform);
            element.minWidth = 0f;
            element.preferredWidth = 0f;
            element.flexibleWidth = 1f;
            button.onClick.AddListener(() =>
            {
                respawnSlider.SetValueWithoutNotify(value);
                RefreshRespawnLabel();
                ApplyRespawnSetting();
            });
        }

        private void RefreshRespawnControl(AltarProgressRecord record)
        {
            if (respawnSlider == null) return;
            int setting = FieldRespawnRules.Setting(record);
            // Material drops can refresh the panel while a player is dragging.
            // Only an actual setting change replaces their uncommitted draft.
            if (shownRespawnSetting != setting)
            {
                shownRespawnSetting = setting;
                respawnSlider.SetValueWithoutNotify(setting);
            }
            RefreshRespawnLabel();
        }

        private void RefreshRespawnLabel()
        {
            if (respawnSlider == null || respawnSettingText == null ||
                altarManager == null || monster == null) return;
            int value = Mathf.RoundToInt(respawnSlider.value);
            float delay = PreviewFieldDelay(value);
            string mode = value == FieldRespawnRules.Stopped ? "停止"
                : value == FieldRespawnRules.Initial ? "初期状態"
                : value == FieldRespawnRules.Automatic ? "強化どおり"
                : $"調整 {value}";
            string time = float.IsPositiveInfinity(delay) ? "出現停止"
                : delay <= .0001f ? "即時" : delay.ToString("0.##") + "秒";
            bool pending = shownRespawnSetting >= 0 && value != shownRespawnSetting;
            respawnSettingText.text = "設定：" + mode + "　間隔：" + time + (pending ? "（未反映）" : "");
            if (applyRespawnButton != null) applyRespawnButton.interactable = pending;
            details?.Invalidate(card);
        }

        private float CalculateAutomaticDelay(AltarProgressRecord record)
        {
            float automatic = monster.baseRespawnInterval;
            if (spawnManager != null && !spawnManager.TryGetRespawnDelay(monster.baseRespawnInterval,
                record.spawnEfficiencyLevel, AltarBalance.SpawnEfficiencyMaxLevel,
                record.postMaxRespawnEnabled, record.postMaxRespawnDelayScale, out automatic))
                automatic = float.PositiveInfinity;
            return SpawnManager.ApplyRespawnBonuses(automatic, true, mapDefinition?.bossMonster == monster);
        }

        private float PreviewFieldDelay(int setting) =>
            FieldRespawnRules.Delay(monster.baseRespawnInterval, previewAutomaticDelay, setting);

        private void ApplyRespawnSetting()
        {
            if (respawnSlider == null || altarManager == null || monster == null) return;
            if (altarManager.SetFieldRespawnSetting(mapId, monster.monsterId,
                    Mathf.RoundToInt(respawnSlider.value)))
                SaveUpgradeProgress();
            RefreshRespawnLabel();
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
                    (spawnLevelText != null ? spawnLevelText.text : "") +
                    "　" + (spawnValueText != null ? spawnValueText.text : "") +
                    "\n" + (dropLevelText != null ? dropLevelText.text : "") +
                    "　" + (dropValueText != null ? dropValueText.text : "");
                details?.Invalidate(card);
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

            if (respawnSlider != null)
            {
                previewAutomaticDelay = CalculateAutomaticDelay(record);
                RefreshRespawnControl(record);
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

                if (respawnSlider != null)
                {
                    delay = PreviewFieldDelay(FieldRespawnRules.Setting(record));
                    canRespawn = !float.IsPositiveInfinity(delay);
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
