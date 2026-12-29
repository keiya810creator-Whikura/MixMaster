using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using MixMaster.Core;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class OwnedMonsterEntryUI : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [Header("Visual")]
        [SerializeField] private Image monsterIcon;

        [Header("Text")]
        [SerializeField] private TMP_Text monsterNameText;
        [SerializeField] private TMP_Text levelText;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text ivText;
        [SerializeField] private Button selectionButton;

        private Action<OwnedMonsterRecord> onSelected;
        private Action<OwnedMonsterRecord> onHeld;
        private int? heldPointerId;
        private bool holdTriggered;
        private OwnedMonsterRecord heldRecord;
        private float holdDeadline;
        private int suppressClickFrame = -1;
        private bool readableLayout;
        private const float ProtectionMarkSize = 42f;
        private const float ProtectionMarkGap = 8f;
        private const float ProtectionMarkInset = 16f;
        private bool layingOut;
        private float lastWidth = -1f;
        private string lastName, lastLevel, lastValues;
        public float ReadableHeight { get; private set; } = 190f;

        public void SetHoldHandler(Action<OwnedMonsterRecord> handler) => onHeld = handler;

        public void OnPointerDown(PointerEventData data)
        {
            if (onHeld == null || heldPointerId.HasValue || Record == null ||
                data.button != PointerEventData.InputButton.Left ||
                selectionButton == null || !selectionButton.IsInteractable())
                return;

            heldPointerId = data.pointerId;
            heldRecord = Record;
            holdTriggered = false;
            holdDeadline = Time.unscaledTime + 0.55f;
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (heldPointerId != data.pointerId ||
                data.button != PointerEventData.InputButton.Left)
                return;

            if (holdTriggered)
            {
                data.eligibleForClick = false;
                suppressClickFrame = Time.frameCount;
            }
            ClearHold();
        }

        public void OnPointerExit(PointerEventData data)
        {
            if (heldPointerId == data.pointerId && !holdTriggered)
                ClearHold();
        }

        private void OnDisable() => ClearHold();

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ClearHold();
        }

        private void ClearHold()
        {
            heldPointerId = null;
            heldRecord = null;
            holdTriggered = false;
        }

        private void Update()
        {
            if (!heldPointerId.HasValue || holdTriggered) return;
            if (heldRecord != Record || !selectionButton.IsInteractable())
            {
                ClearHold();
                return;
            }
            if (Time.unscaledTime < holdDeadline) return;

            // ScrollRect owns drag handling. Once scrolling starts Unity sends
            // PointerUp to this row and cancels the hold before releasing the finger.
            holdTriggered = true;
            suppressClickFrame = Time.frameCount;
            onHeld?.Invoke(heldRecord);
        }

        private MonsterCatalogSO catalog;
        private EquipmentManager equipmentManager;
        private bool showIndividualValues;
        private int sortIndex;
        private Color defaultButtonColor = Color.white;
        private Image farmMark;
        public void ShowBulkSelection(bool selecting, bool selected) =>
            BulkSelectionIcon.SetSelected(monsterIcon, selecting && selected);

        public void SetIconSelectionHandler(Action<OwnedMonsterRecord> handler)
        {
            BulkSelectionIcon.Bind(gameObject, monsterIcon, false, () =>
            {
                if (Record != null && !holdTriggered && suppressClickFrame != Time.frameCount &&
                    selectionButton != null && selectionButton.IsInteractable())
                    handler?.Invoke(Record);
            });
        }

        public void RefreshFarmMark(Sprite sprite)
        {
            bool registered = Record != null && Record.farmStartLevel > 0;
            if (registered && farmMark == null)
                farmMark = InventoryProtectionIcons.CreateFarmMark(transform, sprite);
            if (farmMark != null)
                farmMark.enabled = registered;
        }

        public OwnedMonsterRecord Record { get; private set; }

        private void Awake()
        {
            if (selectionButton == null)
                selectionButton = GetComponent<Button>();

            // Support already-generated prefab entries without a Button.
            if (selectionButton == null)
                selectionButton = gameObject.AddComponent<Button>();

            Image background = selectionButton.targetGraphic as Image;
            if (background == null)
                background = GetComponent<Image>();
            if (background != null)
                defaultButtonColor = background.color;

            selectionButton.onClick.AddListener(HandleSelected);
        }

        private void OnDestroy()
        {
            if (selectionButton != null)
                selectionButton.onClick.RemoveListener(HandleSelected);
        }

        public void SetSelectionHandler(Action<OwnedMonsterRecord> handler)
        {
            onSelected = handler;
        }

        private void HandleSelected()
        {
            if (Record != null && !holdTriggered && suppressClickFrame != Time.frameCount)
                onSelected?.Invoke(Record);
        }

        public void Bind(
            OwnedMonsterRecord record,
            MonsterCatalogSO newCatalog,
            bool showIvs = false,
            IReadOnlyList<string> partyIds = null,
            CharacterStats preparedStats = null,
            Sprite favoriteSprite = null,
            Sprite lockSprite = null,
            int selectedSortIndex = 0)
        {
            if (!holdTriggered && Record != record) ClearHold();
            Record = record;
            catalog = newCatalog;
            showIndividualValues = showIvs;
            sortIndex = selectedSortIndex;

            UpdatePartyButtonColor(record, partyIds);

            if (record == null)
            {
                InventoryProtectionIcons.Set(transform, false, false,
                    favoriteSprite, lockSprite,
                    new Vector2(20f, -26f), new Vector2(64f, -26f));
                PositionProtectionMarks();
                Clear();
                return;
            }

            InventoryProtectionIcons.Set(transform,
                record.isFavorite, record.isLocked,
                favoriteSprite, lockSprite,
                new Vector2(20f, -26f), new Vector2(64f, -26f));
            PositionProtectionMarks();

            MonsterSO monster =
                catalog != null
                    ? catalog.GetMonster(
                        record.monsterId)
                    : null;

            TitleSO title =
                catalog != null
                    ? catalog.GetTitle(
                        record.titleId)
                    : null;

            if (monsterIcon != null)
            {
                monsterIcon.sprite =
                    monster != null
                        ? (monster.icon != null
                            ? monster.icon
                            : monster.sprite)
                        : null;

                monsterIcon.enabled =
                    monsterIcon.sprite != null;
            }

            if (monsterNameText != null)
            {
                string monsterName =
                    monster != null &&
                    !string.IsNullOrWhiteSpace(
                        monster.displayName)
                        ? monster.displayName
                        : record.monsterId;

                string titlePrefix =
                    title != null
                        ? "《" +
                          (!string.IsNullOrWhiteSpace(
                              title.displayName)
                              ? title.displayName
                              : title.titleId) +
                          "》"
                        : string.Empty;

                monsterNameText.richText = true;
                monsterNameText.text = titlePrefix + MonsterNameBadge.Format(record, monsterName);
            }

            if (levelText != null)
            {
                string level = Mathf.Max(1, record.level).ToString();
                levelText.text = "Lv." +
                    (sortIndex == 1 ? InventorySortVisuals.Highlight(level) : level);
            }

            // Title is shown before the monster name.
            // Keep the old serialized reference compatible with
            // already-generated entry prefabs.
            if (titleText != null)
                titleText.text = string.Empty;

            RefreshValueText(
                record,
                monster,
                title,
                preparedStats);
            ReflowReadableLayout();
        }

        // Only the inventory opts in: callers such as custom breeding lists
        // retain their authored compact geometry and existing click semantics.
        public void EnableReadableInventoryLayout()
        {
            readableLayout = true;
            PositionProtectionMarks();
            ReflowReadableLayout();
        }

        private void PositionProtectionMarks()
        {
            // Other screens still use the original compact authored rows.
            if (!readableLayout) return;
            PlaceProtectionMark("LockSprite", ProtectionMarkInset);
            PlaceProtectionMark("FavoriteSprite", ProtectionMarkInset + ProtectionMarkSize + ProtectionMarkGap);
        }

        private void PlaceProtectionMark(string name, float inset)
        {
            if (!(transform.Find(name) is RectTransform mark)) return;
            mark.anchorMin = mark.anchorMax = new Vector2(1f, 1f);
            mark.pivot = new Vector2(1f, 1f);
            mark.anchoredPosition = new Vector2(-inset, -ProtectionMarkInset);
            mark.sizeDelta = new Vector2(ProtectionMarkSize, ProtectionMarkSize);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (readableLayout && !layingOut) ReflowReadableLayout();
        }

        private void ReflowReadableLayout()
        {
            if (!readableLayout || layingOut || !(transform is RectTransform row)) return;
            float width = MonsterInventoryLayout.Width(row, 900f);
            string name = monsterNameText != null ? monsterNameText.text : string.Empty;
            string level = levelText != null ? levelText.text : string.Empty;
            string values = ivText != null ? ivText.text : string.Empty;
            if (Mathf.Abs(width - lastWidth) < .5f && name == lastName && level == lastLevel && values == lastValues) return;
            layingOut = true;
            try
            {
                lastWidth = width; lastName = name; lastLevel = level; lastValues = values;
                const float padding = 16f, iconSize = 150f;
                if (monsterIcon != null) MonsterInventoryLayout.Place(monsterIcon.rectTransform, padding, padding, iconSize, iconSize);
                float textX = padding + iconSize + 20f;
                float textWidth = Mathf.Max(1f, width - textX - padding);
                // Reserve a corner lane for both markers, whether or not they
                // are enabled. A very narrow layout uses an extra line instead.
                float badgeLane = 2f * ProtectionMarkSize + ProtectionMarkGap + 12f;
                bool separateLine = textWidth - badgeLane < 140f;
                float y = padding + (separateLine ? ProtectionMarkSize + ProtectionMarkGap : 0f);
                if (!separateLine) textWidth -= badgeLane;
                y += MonsterInventoryLayout.Text(monsterNameText, textX, y, textWidth, 36f) + 8f;
                y += MonsterInventoryLayout.Text(levelText, textX, y, textWidth, 34f);
                float top = Mathf.Max(y, padding + iconSize) + 12f;
                float valuesHeight = MonsterInventoryLayout.Text(ivText, padding, top, width - padding * 2f, 36f);
                ReadableHeight = Mathf.Max(190f, top + valuesHeight + padding);
                var layout = GetComponent<LayoutElement>();
                if (layout == null) layout = gameObject.AddComponent<LayoutElement>();
                layout.minHeight = layout.preferredHeight = ReadableHeight;
                row.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, ReadableHeight);
            }
            finally { layingOut = false; }
        }

        private void UpdatePartyButtonColor(
            OwnedMonsterRecord record, IReadOnlyList<string> partyIds)
        {
            if (selectionButton == null)
                return;

            Image background = selectionButton.targetGraphic as Image;
            if (background == null)
                background = GetComponent<Image>();
            if (background == null)
                return;

            Color color = defaultButtonColor;
            if (record != null && partyIds != null)
            {
                for (int i = 0; i < partyIds.Count && i < 3; i++)
                {
                    if (partyIds[i] != record.uniqueId)
                        continue;

                    MaterialDropSourceType source = i == 0
                        ? MaterialDropSourceType.Party1
                        : i == 1
                            ? MaterialDropSourceType.Party2
                            : MaterialDropSourceType.Party3;
                    color = MaterialDropLogUI.GetSourceColor(source);
                    break;
                }
            }

            background.color = color;
        }

        public void SetDisplayMode(
            bool showIvs)
        {
            showIndividualValues = showIvs;

            if (Record == null)
                return;

            MonsterSO monster =
                catalog != null
                    ? catalog.GetMonster(
                        Record.monsterId)
                    : null;

            TitleSO title =
                catalog != null
                    ? catalog.GetTitle(
                        Record.titleId)
                    : null;

            RefreshValueText(
                Record,
                monster,
                title);
            ReflowReadableLayout();
        }

        private void RefreshValueText(
            OwnedMonsterRecord record,
            MonsterSO monster,
            TitleSO title,
            CharacterStats preparedStats = null)
        {
            if (ivText == null)
                return;

            InventoryStat selectedStat = InventorySortVisuals.SelectedStat(sortIndex);
            if (showIndividualValues &&
                InventoryStatFilter.SupportsIndividualValues(selectedStat))
            {
                ivText.text = InventorySortVisuals.HighlightDisplayedStat(
                    BuildIvText(record.individualValues), selectedStat, false);
                return;
            }
            if (showIndividualValues && selectedStat == InventoryStat.All)
            {
                ivText.text = BuildIvText(record.individualValues);
                if (sortIndex == OwnedMonsterListUI.TotalIvSortIndex && record.individualValues != null)
                    ivText.text = ivText.text.Replace(IvTotalCaption(record.individualValues),
                        InventorySortVisuals.Highlight(IvTotalCaption(record.individualValues)));
                return;
            }

            CharacterStats stats = preparedStats;
            if (stats == null)
            {
                if (equipmentManager == null)
                    equipmentManager = FindFirstObjectByType<EquipmentManager>();
                stats = StatCalculator.CalculateOwnedMonsterStats(
                    monster, record, title,
                    equipmentManager != null
                        ? equipmentManager.GetEquippedModifiers(
                            record.equippedItemUniqueIds)
                        : null);
            }

            if (showIndividualValues)
            {
                // Resistances and drop rates do not have IVs. Continue to
                // display IVs, with the actually sorted stat highlighted.
                ivText.text = BuildIvText(record.individualValues) +
                    "  " + InventorySortVisuals.SortMetricLine(
                        selectedStat,
                        InventoryStatFilter.GetValue(stats, selectedStat), false);
            }
            else
            {
                string formatted = BuildStatsText(stats);
                ivText.text = InventoryStatFilter.SupportsIndividualValues(selectedStat)
                    ? InventorySortVisuals.HighlightDisplayedStat(formatted,
                        selectedStat, false)
                    : formatted + (selectedStat == InventoryStat.All
                        ? string.Empty
                        : "  " + InventorySortVisuals.SortMetricLine(
                            selectedStat,
                            InventoryStatFilter.GetValue(stats, selectedStat), false));
                if (sortIndex == OwnedMonsterListUI.TotalIvSortIndex && record.individualValues != null)
                    ivText.text += "\n" + InventorySortVisuals.Highlight(IvTotalCaption(record.individualValues));
            }
        }

        private static string IvTotalCaption(MonsterIndividualValues iv) =>
            $"個体値合計 {InventoryNumericMetrics.TotalIv(iv):N0} / 1,100";

        private static string BuildIvText(
            MonsterIndividualValues iv)
        {
            if (iv == null)
                return "IV: -";

            return
                IvTotalCaption(iv) + "\n" +
                "HP " + FormatIv(iv.hp) +
                "  MP " + FormatIv(iv.mp) +
                "  攻 " + FormatIv(iv.attack) +
                "  魔 " + FormatIv(iv.magic) +
                "  防 " + FormatIv(iv.defense) +
                "  魔防 " + FormatIv(iv.magicDefense) +
                "\n" +
                "クリ " + FormatIv(iv.criticalRate) +
                "  クリ倍 " + FormatIv(iv.criticalMultiplier) +
                "  移動 " + FormatIv(iv.moveSpeed) +
                "  攻速 " + FormatIv(iv.attackSpeed) +
                "  射程 " + FormatIv(iv.attackRange);
        }

        private static string BuildStatsText(
            CharacterStats stats)
        {
            if (stats == null)
                return "ステータス: -";

            return
                "ステータス  " +
                "HP " + stats.maxHp.ToString("N0") +
                "  MP " + stats.maxMp.ToString("N0") +
                "  攻 " + stats.attack.ToString("N0") +
                "  魔 " + stats.magic.ToString("N0") +
                "  防 " + stats.defense.ToString("N0") +
                "  魔防 " + stats.magicDefense.ToString("N0") +
                "\n" +
                "クリ " + (stats.criticalRate * 100f).ToString("0.##") + "%" +
                "  クリ倍 x" + stats.criticalMultiplier.ToString("0.##") +
                "  移動 " + stats.moveSpeed.ToString("0.##") +
                "  攻速 " + stats.attackSpeed.ToString("0.##") +
                "  射程 " + stats.attackRange.ToString("0.##");
        }

        private static string FormatIv(
            int value)
        {
            int safeValue =
                MonsterIndividualValues.Clamp(
                    value);

            if (safeValue >= 100)
            {
                return
                    "<color=#FFD700><b>100</b></color>";
            }

            return safeValue.ToString();
        }

        private void Clear()
        {
            if (monsterIcon != null)
            {
                monsterIcon.sprite = null;
                monsterIcon.enabled = false;
            }

            if (monsterNameText != null)
                monsterNameText.text = string.Empty;

            if (levelText != null)
                levelText.text = string.Empty;

            if (titleText != null)
                titleText.text = string.Empty;

            if (ivText != null)
                ivText.text = string.Empty;
        }

        public void SetMonsterIcon(Image value) => monsterIcon = value;
        public void SetMonsterNameText(TMP_Text value) => monsterNameText = value;
        public void SetLevelText(TMP_Text value) => levelText = value;
        public void SetTitleText(TMP_Text value) => titleText = value;
        public void SetIvText(TMP_Text value) => ivText = value;
    }
}
