using System;
using System.Collections.Generic;
using MixMaster.Core;
using MixMaster.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class EquipmentInventoryUI : MonoBehaviour
    {
        public const string ResourcePath = "UI/EquipmentInventory/EquipmentInventoryPanel";
        [Header("Inventory")]
        [SerializeField] private RectTransform contentRoot;
        [SerializeField] private TMP_Text countText;
        [SerializeField] private TMP_Text detailText;
        [SerializeField] private Button closeButton;
        [Header("Protection Icons")]
        [SerializeField] private Sprite favoriteSprite;
        [SerializeField] private Sprite lockSprite;

        private EquipmentManager manager;
        private MonsterManager ownerMonsters;
        private MonsterCatalogSO ownerCatalog;
        private PlayerController portraitPlayer;
        private TMP_Dropdown sortDropdown;
        private TMP_Dropdown statFilter;
        private TMP_Dropdown rarityFilter;
        private Button bulkSellButton;
        private TMP_Text bulkSellLabel;
        private ProgressionPanelUI bulkPanel;
        private bool bulkSelecting;
        private InventoryQuickControls quickControls;
        private InventoryNumericPicker numericPicker;
        private InventoryNumericCondition numericCondition;
        private Button numericFilterButton;
        private readonly bool[] quickFilters = new bool[3];
        private static readonly int GodRareFilterIndex = Array.FindIndex(EquipmentRarityUtility.FilterLabels, label => label.Contains("ゴッド"));
        private readonly HashSet<string> bulkSelected =
            new HashSet<string>(StringComparer.Ordinal);
        private Button autoSellSettingsButton;
        private InventoryAutoSellDialog autoSellDialog;
        private Button favoriteButton;
        private Button lockButton;
        private Button sellButton;
        private Button enhanceButton;
        private EquipmentEnhancementPanelUI enhancementPanel;
        public bool EnhancementAllowed { get; private set; }
        public event Action Closed;
        private TMP_Text favoriteLabel;
        private TMP_Text lockLabel;
        private TMP_Text sellLabel;
        private InventoryBulkSaleDialog saleDialog;
        private readonly List<string> filteredIds = new List<string>();
        private const int PageSize = 30;
        private const float RowFontSize = 36f;
        private const float ControlFontSize = 32f;
        private const float OwnerPortraitWidth = 232f;
        private const float ListBottom = 110f;
        private const string ListHint = "装備をタップして詳細・付け替え";
        private InventoryBottomSheet detailSheet;
        // Keep each section choice for the reused inventory screen rather than
        // resetting it when closing, changing the selected item or owner.
        private bool modifiersExpanded = true, descriptionExpanded = true;
        private TMP_Text sheetModifiers, sheetDescription;
        private Button modifiersFoldout, descriptionFoldout;
        private TMP_Text modifiersCaption, descriptionCaption;
        private TMP_Text sheetOwnerHeading;
        private TMP_Text comparisonHint;
        private TMP_Text sheetNotice;
        private TMP_Text listStatus;
        private float lastLogicalWidth;
        private float filterChromeHeight;
        private int renderedPageIndex;
        private bool layoutReady;
        private bool resetScrollNextRebuild;
        private sealed class ListAnchor
        {
            public readonly List<string> ids = new List<string>(PageSize);
            public int first;
            public float offset;
        }
        private int pageIndex;
        private Button previousPageButton;
        private Button nextPageButton;
        private TMP_Text pageText;
        private Button directionButton;
        private TMP_Text directionLabel;
        private bool ascending;
        private bool subscribed;
        private string inspectedId;
        private OwnedMonsterRecord targetMonster;
        private PlayerManager playerManager;
        private EquipmentComparisonPanelUI comparisonPanel;
        private TMP_Text ownerHeading;
        private Button[] equipSlotButtons = new Button[3];
        private Button unequipButton;
        private Button unequipAllButton;
        private TMP_Text[] slotButtonTexts = new TMP_Text[3];

        private readonly List<GameObject> activeRows = new List<GameObject>();

        public static readonly string[] SortChoices = BuildSortChoices();
        private static int OptionCountSortIndex => InventoryStatFilter.Labels.Length + 3;
        private static int MonsterMaterialSortIndex => OptionCountSortIndex + 1;
        private static int DungeonMaterialSortIndex => OptionCountSortIndex + 2;
        private static readonly int OptionFilterStart = InventoryProtectionIcons.CombinedStatFilterLabels.Length;
        public static readonly string[] FilterChoices = BuildFilterChoices();
        private static readonly string[] RarityChoices = EquipmentRarityUtility.FilterLabels;

        public void SetReferences(RectTransform content,
            TMP_Text count, TMP_Text detail, Button close)
        {
            contentRoot = content;
            countText = count;
            detailText = detail;
            closeButton = close;
        }

        private void Awake()
        {
            // Inventory may be opened from a monster panel on a different
            // Canvas. Give it a top-level sorting layer so it is never
            // hidden behind the previous screen.
            Canvas overlay = GetComponent<Canvas>();
            if (overlay == null)
                overlay = gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 500;
            if (GetComponent<GraphicRaycaster>() == null)
                gameObject.AddComponent<GraphicRaycaster>();

            EnsureControls();
            EnsureDetailSheet();
            EnsureEquipmentActions();
            EnsureQuickControls();
            EnsureSaleActions();
            EnsurePagingControls();
            LayoutInventoryChrome();
            layoutReady = true;
            EnsureComparisonPanel();
            saleDialog = InventoryBulkSaleDialog.Ensure(SafeAreaLayout.ContentRoot(transform));
            autoSellDialog = InventoryAutoSellDialog.Ensure(SafeAreaLayout.ContentRoot(transform));
            if (closeButton != null)
                EdgeBackNavigation.Bind(closeButton, transform).onClick.AddListener(Close);
        }

        private void OnEnable()
        {
            BindManager();
            Rebuild();
        }

        private void OnDisable()
        {
            HideDetail();
            quickControls?.Close();
            numericPicker?.Hide();
            ResetBulkSelection();
            SetEnhancementAccess(false);
            if (comparisonPanel != null)
                comparisonPanel.Close();
            if (saleDialog != null)
                saleDialog.Close();
            if (autoSellDialog != null)
                autoSellDialog.Close();
            if (enhancementPanel != null)
                enhancementPanel.Close();
            if (subscribed && manager != null)
                manager.InventoryChanged -= Rebuild;
            subscribed = false;
            Closed?.Invoke();
        }

        private void OnDestroy()
        {
            if (closeButton != null)
                closeButton.onClick.RemoveListener(Close);
        }

        public void Open()
        {
            OpenInventory(false, null);
        }

        public static EquipmentInventoryUI OpenDefault(Transform parent)
        {
            if (parent == null) return null;
            var inventory = parent.GetComponentInChildren<EquipmentInventoryUI>(true);
            if (inventory == null)
                inventory = FindFirstObjectByType<EquipmentInventoryUI>(FindObjectsInactive.Include);
            if (inventory == null)
            {
                var prefab = Resources.Load<GameObject>(ResourcePath);
                if (prefab == null) { Debug.LogWarning("[EquipmentInventory] 装備インベントリPrefabが見つかりません。"); return null; }
                var instance = Instantiate(prefab, parent, false);
                var rect = instance.GetComponent<RectTransform>();
                if (rect != null)
                {
                    rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                    rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
                }
                inventory = instance.GetComponent<EquipmentInventoryUI>();
            }
            // A HUD button opens the player's ordinary inventory, including
            // when a reused screen last displayed a monster or blacksmith.
            if (inventory != null) inventory.Open();
            return inventory;
        }

        public void OpenForMonster(OwnedMonsterRecord monster)
        {
            if (monster == null) return;
            OpenInventory(false, monster);
        }

        public void OpenForBlacksmith()
        {
            OpenInventory(true, null);
        }

        private void OpenInventory(bool allowEnhancement, OwnedMonsterRecord monster)
        {
            // End the previous building session before changing its mode.
            if (gameObject.activeSelf && EnhancementAllowed != allowEnhancement)
                Close();
            HideDetail();
            quickControls?.Close();
            numericPicker?.Hide();
            ResetBulkSelection();
            if (saleDialog != null) saleDialog.Close();
            if (comparisonPanel != null) comparisonPanel.Close();
            if (enhancementPanel != null) enhancementPanel.Close();
            if (autoSellDialog != null) autoSellDialog.Close();
            resetScrollNextRebuild = true;
            if (listStatus != null) listStatus.text = ListHint;
            SetEnhancementAccess(allowEnhancement);
            targetMonster = monster;
            inspectedId = null;
            OpenPanel();
            MenuTutorialPanelUI.ShowOnce(allowEnhancement ? MenuTutorialId.Blacksmith : MenuTutorialId.EquipmentInventory, transform);
        }

        private void SetEnhancementAccess(bool allowed)
        {
            EnhancementAllowed = allowed;
            if (!allowed && enhancementPanel != null) enhancementPanel.Close();
            if (enhanceButton != null)
            {
                enhanceButton.gameObject.SetActive(allowed);
                enhanceButton.interactable = allowed && !bulkSelecting &&
                    manager != null && manager.FindEquipment(inspectedId) != null;
            }
        }

        private void OpenPanel()
        {
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
            else
            {
                BindManager();
                Rebuild();
            }
            transform.SetAsLastSibling();
            RefreshActionControls();
        }

        public void Close()
        {
            HideDetail();
            SetEnhancementAccess(false);
            if (comparisonPanel != null)
                comparisonPanel.Close();
            if (saleDialog != null)
                saleDialog.Close();
            if (autoSellDialog != null)
                autoSellDialog.Close();
            if (enhancementPanel != null)
                enhancementPanel.Close();
            gameObject.SetActive(false);
        }

        public void SortBy(int selected)
        {
            if (sortDropdown != null)
                sortDropdown.SetValueWithoutNotify(
                    Mathf.Clamp(selected, 0, SortChoices.Length - 1));
            pageIndex = 0;
            resetScrollNextRebuild = true;
            Rebuild();
        }

        public void FilterByStat(int selected)
        {
            if (statFilter != null)
                statFilter.SetValueWithoutNotify(
                    Mathf.Clamp(selected, 0,
                        FilterChoices.Length - 1));
            pageIndex = 0;
            resetScrollNextRebuild = true;
            Rebuild();
        }

        public void FilterByRarity(int selected)
        {
            if (rarityFilter != null)
                rarityFilter.SetValueWithoutNotify(
                    Mathf.Clamp(selected, 0, RarityChoices.Length - 1));
            pageIndex = 0;
            resetScrollNextRebuild = true;
            Rebuild();
        }

        private void BindManager()
        {
            if (manager == null)
                manager = FindFirstObjectByType<EquipmentManager>();
            if (ownerMonsters == null)
                ownerMonsters = FindFirstObjectByType<MonsterManager>();
            if (ownerCatalog == null)
                ownerCatalog = MonsterCatalogSO.Load();
            if (portraitPlayer == null)
                portraitPlayer = FindFirstObjectByType<PlayerController>();
            if (manager == null || subscribed)
                return;

            manager.InventoryChanged += Rebuild;
            subscribed = true;
        }

        public void Rebuild()
        {
            if (manager == null) BindManager();

            // Capture the first visible row before changing filter order or row sizes.
            // Passive inventory notifications must not send the list to its top.
            ListAnchor anchor = resetScrollNextRebuild ? null : CaptureListAnchor();
            resetScrollNextRebuild = false;
            // Preserve the 30 pooled row views between all rebuilds.
            filteredIds.Clear();

            if (manager == null || contentRoot == null)
                return;

            RefreshActionControls();
            IReadOnlyList<EquipmentRecord> source = manager.Inventory;
            HashSet<string> remainingSelections = bulkSelected.Count > 0
                ? new HashSet<string>(StringComparer.Ordinal) : null;
            var matches = new List<int>();
            int statIndex = statFilter != null ? statFilter.value : 0;
            int rarityIndex = rarityFilter != null ? rarityFilter.value : 0;
            int sortIndex = sortDropdown != null ? sortDropdown.value : 0;


            for (int i = 0; i < source.Count; i++)
            {
                EquipmentRecord record = source[i];
                if (record == null) continue;
                if (remainingSelections != null && bulkSelected.Contains(record.uniqueId))
                    remainingSelections.Add(record.uniqueId);
                bool matchesFilter = statIndex >= OptionFilterStart
                    ? record.OptionCount == statIndex - OptionFilterStart
                    : InventoryProtectionIcons.MatchesCombinedStatFilter(statIndex, record.isFavorite, record.isLocked);
                if (!matchesFilter || !InventoryNumericMetrics.MatchesEquipment(numericCondition, record) ||
                    (quickFilters[0] && !record.isFavorite) ||
                    (quickFilters[1] && !record.isLocked) ||
                    (quickFilters[2] && (GodRareFilterIndex > 0
                        ? (int)EquipmentRarityUtility.GetRarity(record.level) != GodRareFilterIndex - 1
                        : record.level < 150))) continue;

                if (rarityIndex != 0 &&
                    (int)EquipmentRarityUtility.GetRarity(record.level) !=
                    rarityIndex - 1)
                    continue;

                if (statIndex != 0 &&
                    statIndex < InventoryStatFilter.Labels.Length)
                {
                    EquipmentSO definition =
                        manager.GetEquipmentDefinition(record.equipmentId);
                    if (definition == null ||
                        Math.Abs(InventoryStatFilter.GetValue(
                            definition.modifiers, (InventoryStat)statIndex)) < 0.000001d)
                        continue;
                }

                matches.Add(i);
            }

            RefreshQuickChips();
            // Prune removed items on inventory changes, not on every tap.
            // Hidden selections remain selected across filters and pages.
            if (remainingSelections != null) bulkSelected.IntersectWith(remainingSelections);

            matches.Sort((a, b) =>
            {
                EquipmentRecord left = source[a], right = source[b];
                int compare;
                if (sortIndex == 0)
                    compare = b.CompareTo(a); // newest first
                else if (sortIndex == 1)
                    compare = right.level.CompareTo(left.level);
                else if (sortIndex == InventoryStatFilter.Labels.Length + 1)
                    compare = right.isFavorite.CompareTo(left.isFavorite);
                else if (sortIndex == InventoryStatFilter.Labels.Length + 2)
                    compare = right.isLocked.CompareTo(left.isLocked);
                else if (sortIndex == OptionCountSortIndex)
                    compare = right.OptionCount.CompareTo(left.OptionCount);
                else if (sortIndex == MonsterMaterialSortIndex || sortIndex == DungeonMaterialSortIndex)
                {
                    var kind = sortIndex == MonsterMaterialSortIndex ? EquipmentOptionKind.Material : EquipmentOptionKind.DungeonMaterial;
                    compare = InventoryNumericMetrics.EquipmentOptionTotal(right, kind).CompareTo(
                        InventoryNumericMetrics.EquipmentOptionTotal(left, kind));
                }
                else
                {
                    InventoryStat stat = (InventoryStat)(sortIndex - 1);
                    EquipmentSO first =
                        manager.GetEquipmentDefinition(left.equipmentId);
                    EquipmentSO second =
                        manager.GetEquipmentDefinition(right.equipmentId);

                    double x = first != null
                        ? InventoryStatFilter.GetValue(manager.GetScaledModifiers(left), stat) : 0d;
                    double y = second != null
                        ? InventoryStatFilter.GetValue(manager.GetScaledModifiers(right), stat) : 0d;
                    compare = y.CompareTo(x);
                }

                if (compare == 0)
                    compare = b.CompareTo(a);
                return ascending ? -compare : compare;
            });

            if (countText != null)
                countText.text = "装備 " + matches.Count.ToString("N0") +
                    " / " + source.Count.ToString("N0");

            foreach (int index in matches)
                filteredIds.Add(source[index].uniqueId);

            pageIndex = Mathf.Clamp(pageIndex, 0, Math.Max(0,
                (filteredIds.Count + PageSize - 1) / PageSize - 1));
            RenderPage(anchor);
            if (!bulkSelecting) RefreshInspectedDetail();
        }

        private GameObject CreateRow()
        {
            GameObject row = new GameObject("EquipmentRow",
                typeof(RectTransform), typeof(Image),
                typeof(Button), typeof(LayoutElement));
            row.transform.SetParent(contentRoot, false);
            LayoutElement layout = row.GetComponent<LayoutElement>();
            layout.preferredHeight = 140f;
            layout.minHeight = 140f;

            GameObject icon = new GameObject("Icon",
                typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(row.transform, false);
            InventoryUiFactory.TopLeft(icon.GetComponent<RectTransform>(),
                new Vector2(10f, -18f), new Vector2(96f, 96f));
            Image iconImage = icon.GetComponent<Image>();
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;

            TMP_Text summary = InventoryUiFactory.Text(
                row.transform, "Summary", "",
                new Vector2(122f, -10f), new Vector2(610f, 114f), RowFontSize);
            InventoryTextStyle.Fixed(summary, RowFontSize);
            // Leave a fixed-width portrait area at the right. Use anchors
            // so existing prefab viewport widths also lay out correctly.
            RectTransform summaryRect = summary.rectTransform;
            summaryRect.anchorMin = new Vector2(0f, 0f);
            summaryRect.anchorMax = new Vector2(1f, 1f);
            summaryRect.pivot = new Vector2(0f, 0.5f);
            summaryRect.offsetMin = new Vector2(122f, 12f);
            summaryRect.offsetMax = new Vector2(-OwnerPortraitWidth - 22f, -12f);
            summary.enableWordWrapping = true;
            summary.overflowMode = TextOverflowModes.Overflow;

            GameObject owner = new GameObject("EquippedOwner",
                typeof(RectTransform), typeof(Image));
            owner.transform.SetParent(row.transform, false);
            RectTransform ownerRect = owner.GetComponent<RectTransform>();
            ownerRect.anchorMin = new Vector2(1f, 0.5f);
            ownerRect.anchorMax = ownerRect.anchorMin;
            ownerRect.pivot = new Vector2(1f, 0.5f);
            ownerRect.anchoredPosition = new Vector2(-8f, 0f);
            ownerRect.sizeDelta = new Vector2(OwnerPortraitWidth, 128f);
            Image ownerBackground = owner.GetComponent<Image>();
            ownerBackground.color = new Color(0.05f, 0.08f, 0.12f, 0.48f);
            ownerBackground.raycastTarget = false;

            GameObject portrait = new GameObject("Portrait",
                typeof(RectTransform), typeof(Image));
            portrait.transform.SetParent(owner.transform, false);
            RectTransform portraitRect =
                portrait.GetComponent<RectTransform>();
            InventoryUiFactory.TopLeft(portraitRect,
                new Vector2((OwnerPortraitWidth - 76f) / 2f, -6f), new Vector2(76f, 76f));
            Image portraitImage = portrait.GetComponent<Image>();
            portraitImage.preserveAspect = true;
            portraitImage.raycastTarget = false;

            TMP_Text ownerLabel = InventoryUiFactory.Text(
                owner.transform, "OwnerLabel", "",
                new Vector2(8f, -88f), new Vector2(OwnerPortraitWidth - 16f, 40f), 30f);
            InventoryTextStyle.Fixed(ownerLabel, 30f);
            ownerLabel.alignment = TextAlignmentOptions.Top;
            ownerLabel.overflowMode = TextOverflowModes.Overflow;
            ownerLabel.enableWordWrapping = true;
            ownerLabel.raycastTarget = false;
            owner.SetActive(false);
            return row;
        }

        private void BindEntry(GameObject row, EquipmentRecord record)
        {
            row.name = "Equipment_" + record.uniqueId;
            EquipmentSO definition =
                manager.GetEquipmentDefinition(record.equipmentId);
            Image background = row.GetComponent<Image>();
            background.color = EquipmentRarityUtility.BackgroundColor(
                EquipmentRarityUtility.GetRarity(record.level));

            Button button = row.GetComponent<Button>();
            button.targetGraphic = background;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => SelectOrInspect(record.uniqueId));

            Image icon = row.transform.Find("Icon").GetComponent<Image>();
            icon.sprite = definition != null ? definition.icon : null;
            icon.enabled = icon.sprite != null;
            BulkSelectionIcon.Bind(row, icon,
                bulkSelecting && bulkSelected.Contains(record.uniqueId),
                () => SelectOrInspect(record.uniqueId));

            string name = definition != null &&
                !string.IsNullOrWhiteSpace(definition.displayName)
                    ? definition.displayName : record.equipmentId;
            TMP_Text summary =
                row.transform.Find("Summary").GetComponent<TMP_Text>();
            string equippedOwner =
                manager.GetEquippedOwner(record.uniqueId);
            summary.richText = true;
            summary.text = EquipmentRarityUtility.FormatInventoryName(name, record) + "\n" +
                (definition != null
                    ? InventoryStatFilter.FormatEquipmentModifiers(manager, record, showDropOptions: false)
                    : "装備定義が見つかりません") +
                (!string.IsNullOrEmpty(equippedOwner)
                    ? "  [装備中]" : "");

            string options = EquipmentDropOptions.Describe(record.dropOptions);
            if (options.Length > 0)
                summary.text += "\n" + EquipmentDropOptions.Highlight(options.TrimStart('\n'));
            int selectedSort = sortDropdown != null ? sortDropdown.value : 0;
            if (selectedSort == MonsterMaterialSortIndex || selectedSort == DungeonMaterialSortIndex)
            {
                var kind = selectedSort == MonsterMaterialSortIndex ? EquipmentOptionKind.Material : EquipmentOptionKind.DungeonMaterial;
                summary.text += "\n" + InventorySortVisuals.Highlight(EquipmentDropOptions.Name(kind) + " " +
                    InventoryNumericMetrics.EquipmentOptionTotal(record, kind).ToString("N0") + "%");
            }

            // Measure the fixed-size text at the actual row width. Give unowned
            // equipment the full text column; equipped gear keeps a separate
            // portrait/caption that also grows vertically for long names.
            float right = string.IsNullOrEmpty(equippedOwner) ? 12f : OwnerPortraitWidth + 22f;
            summary.rectTransform.offsetMax = new Vector2(-right, -12f);
            float width = Mathf.Max(80f, ListRowWidth() - 122f - right);
            float height = Mathf.Max(140f, Measure(summary, width, 0f) + 24f);
            height = Mathf.Max(height, BindOwnerPortrait(row, equippedOwner) + 16f);
            var layout = row.GetComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = height;
            InventoryProtectionIcons.Set(row.transform,
                record.isFavorite, record.isLocked,
                favoriteSprite, lockSprite,
                new Vector2(10f, -10f), new Vector2(53f, -10f));
        }

        /// <summary>
        /// A row is pooled and rebound as the player flips pages. Always
        /// clear the old owner icon/label before showing a new equipment
        /// record, otherwise a previous item's owner can linger.
        /// </summary>
        private float BindOwnerPortrait(GameObject row, string ownerUniqueId)
        {
            Transform owner = row.transform.Find("EquippedOwner");
            if (owner == null) return 0f;

            bool equipped = !string.IsNullOrWhiteSpace(ownerUniqueId);
            owner.gameObject.SetActive(equipped);
            if (!equipped) return 0f;

            Image portrait = owner.Find("Portrait").GetComponent<Image>();
            TMP_Text label = owner.Find("OwnerLabel").GetComponent<TMP_Text>();
            Sprite image = null;
            string caption;

            if (ownerUniqueId == "プレイヤー")
            {
                if (portraitPlayer == null)
                    portraitPlayer = FindFirstObjectByType<PlayerController>();
                image = portraitPlayer != null ? portraitPlayer.AppearanceSprite : null;
                caption = "主人公";
            }
            else
            {
                if (ownerMonsters == null)
                    ownerMonsters = FindFirstObjectByType<MonsterManager>();
                if (ownerCatalog == null)
                    ownerCatalog = MonsterCatalogSO.Load();

                OwnedMonsterRecord monster = ownerMonsters != null
                    ? ownerMonsters.FindOwnedMonster(ownerUniqueId) : null;
                MonsterSO definition = monster != null &&
                    ownerCatalog != null
                    ? ownerCatalog.GetMonster(monster.monsterId) : null;

                image = definition != null
                    ? (definition.icon != null
                        ? definition.icon : definition.sprite) : null;

                string species = definition != null &&
                    !string.IsNullOrWhiteSpace(definition.displayName)
                    ? definition.displayName
                    : monster != null ? monster.monsterId : "仲間";
                // A species portrait alone cannot distinguish two owned
                // individuals of that species. Include an ID suffix.
                string tail = ownerUniqueId.Length > 4
                    ? ownerUniqueId.Substring(ownerUniqueId.Length - 4)
                    : ownerUniqueId;
                caption = species + "\nLv." +
                    (monster != null ? monster.level.ToString() : "?") +
                    " #" + tail;
            }

            portrait.sprite = image;
            portrait.enabled = image != null;
            label.text = caption;
            float textHeight = Measure(label, OwnerPortraitWidth - 16f, 38f);
            label.rectTransform.sizeDelta = new Vector2(OwnerPortraitWidth - 16f, textHeight);
            float ownerHeight = 98f + textHeight;
            ((RectTransform)owner).sizeDelta = new Vector2(OwnerPortraitWidth, ownerHeight);
            return ownerHeight;
        }

        private void RenderPage(ListAnchor anchor = null)
        {
            if (manager == null || contentRoot == null)
                return;

            int start = pageIndex * PageSize;
            int visible = Mathf.Min(PageSize,
                Mathf.Max(0, filteredIds.Count - start));

            // Maximum 30 entry objects even when thousands are owned.
            while (activeRows.Count < visible)
                activeRows.Add(CreateRow());

            for (int i = 0; i < activeRows.Count; i++)
            {
                GameObject row = activeRows[i];
                bool active = i < visible;
                if (row.activeSelf != active)
                    row.SetActive(active);
                if (!active) continue;

                EquipmentRecord record = manager.FindEquipment(
                    filteredIds[start + i]);
                if (record != null) BindEntry(row, record);
            }

            if (countText != null)
                countText.text = "装備 " + filteredIds.Count.ToString("N0") +
                    " / " + manager.Inventory.Count.ToString("N0");
            RefreshBulkMarks();
            RefreshPageControls();

            renderedPageIndex = pageIndex;
            RestoreListAnchor(anchor);
        }

        public void NextPage()
        {
            if ((pageIndex + 1) * PageSize >= filteredIds.Count)
                return;
            HideDetail();
            pageIndex++;
            RenderPage();
        }

        public void PreviousPage()
        {
            if (pageIndex <= 0) return;
            HideDetail();
            pageIndex--;
            RenderPage();
        }

        private void RefreshInspectedDetail()
        {
            // A notification may refresh an open sheet, but never opens it.
            if (detailSheet == null || !detailSheet.IsOpen) return;
            EquipmentRecord record = manager != null
                ? manager.FindEquipment(inspectedId) : null;
            if (record != null) Inspect(record);
            else HideDetail();
        }

        private void Inspect(EquipmentRecord record)
        {
            if (bulkSelecting || record == null) return;
            inspectedId = record.uniqueId;
            EquipmentSO definition =
                manager.GetEquipmentDefinition(record.equipmentId);
            string name = definition != null
                ? definition.displayName : record.equipmentId;
            if (detailText != null)
            {
                string owner = manager.GetEquippedOwner(record.uniqueId);
                detailText.richText = true;
                detailText.text = EquipmentRarityUtility.FormatInventoryName(name, record) +
                    (string.IsNullOrEmpty(owner) ? "" : "\n装備者: " + GetOwnerDisplayName(owner));
                sheetModifiers.text = definition != null
                    ? InventoryStatFilter.FormatEquipmentModifiers(manager, record)
                    : "装備定義が未登録です。";
                sheetDescription.text = definition != null ? definition.description ?? "" : "";
                UpdateDetailFoldouts();
            }
            RefreshActionControls();
            RefreshSaleActions();
            if (detailSheet != null && detailSheet.IsOpen)
                detailSheet.RefreshHeight(LayoutDetailSheet());
        }

        private string GetOwnerDisplayName(string ownerUniqueId)
        {
            if (ownerUniqueId == "プレイヤー") return "主人公";
            if (ownerMonsters == null)
                ownerMonsters = FindFirstObjectByType<MonsterManager>();
            if (ownerCatalog == null)
                ownerCatalog = MonsterCatalogSO.Load();

            OwnedMonsterRecord record = ownerMonsters != null
                ? ownerMonsters.FindOwnedMonster(ownerUniqueId) : null;
            MonsterSO monster = record != null && ownerCatalog != null
                ? ownerCatalog.GetMonster(record.monsterId) : null;
            string name = monster != null &&
                !string.IsNullOrWhiteSpace(monster.displayName)
                ? monster.displayName
                : record != null ? record.monsterId : "仲間";
            string suffix = ownerUniqueId.Length > 4
                ? ownerUniqueId.Substring(ownerUniqueId.Length - 4)
                : ownerUniqueId;
            return MonsterNameBadge.Format(record, name) + (record != null
                ? " Lv." + record.level : "") + " #" + suffix;
        }

        private IReadOnlyList<string> CurrentEquipmentIds =>
            targetMonster == null
                ? manager.PlayerEquipmentUniqueIds
                : (IReadOnlyList<string>)(targetMonster.equippedItemUniqueIds
                    ?? new List<string>());

        private void EnsureDetailSheet()
        {
            if (detailSheet != null) return;
            Transform host = SafeAreaLayout.ContentRoot(transform);
            detailSheet = InventoryBottomSheet.Create(host, "EquipmentDetailSheet", () =>
            {
                inspectedId = null;
                RefreshActionControls();
                RefreshSaleActions();
            }, () => !IsActive(comparisonPanel) && !IsActive(saleDialog) &&
                !IsActive(enhancementPanel) && !IsActive(autoSellDialog) && !IsActive(bulkPanel));
            detailSheet.Title.text = "装備詳細";
            if (detailText == null)
                detailText = InventoryUiFactory.Text(detailSheet.Content, "SelectedEquipment", "",
                    Vector2.zero, Vector2.zero, RowFontSize);
            else detailText.transform.SetParent(detailSheet.Content, false);
            StyleBody(detailText, RowFontSize);
            detailText.gameObject.SetActive(true);
            modifiersFoldout = MakeAction(detailSheet.Content, "EquipmentModifiersFoldout", "");
            modifiersCaption = modifiersFoldout.GetComponentInChildren<TMP_Text>();
            modifiersFoldout.onClick.AddListener(() =>
            {
                modifiersExpanded = !modifiersExpanded;
                UpdateDetailFoldouts();
                if (detailSheet.IsOpen) detailSheet.RefreshHeight(LayoutDetailSheet());
            });
            sheetModifiers = InventoryUiFactory.Text(detailSheet.Content, "EquipmentModifiers", "",
                Vector2.zero, Vector2.zero, RowFontSize);
            sheetModifiers.richText = true;
            StyleBody(sheetModifiers, RowFontSize);
            descriptionFoldout = MakeAction(detailSheet.Content, "EquipmentDescriptionFoldout", "");
            descriptionCaption = descriptionFoldout.GetComponentInChildren<TMP_Text>();
            descriptionFoldout.onClick.AddListener(() =>
            {
                descriptionExpanded = !descriptionExpanded;
                UpdateDetailFoldouts();
                if (detailSheet.IsOpen) detailSheet.RefreshHeight(LayoutDetailSheet());
            });
            sheetDescription = InventoryUiFactory.Text(detailSheet.Content, "EquipmentDescription", "",
                Vector2.zero, Vector2.zero, RowFontSize);
            sheetDescription.richText = true;
            StyleBody(sheetDescription, RowFontSize);
            UpdateDetailFoldouts();
            sheetOwnerHeading = InventoryUiFactory.Text(detailSheet.Content, "SheetOwner", "",
                Vector2.zero, Vector2.zero, ControlFontSize);
            StyleBody(sheetOwnerHeading, ControlFontSize);
            comparisonHint = InventoryUiFactory.Text(detailSheet.Content, "ComparisonHint",
                "装備：比較して確定 ／ 解除：すぐに反映",
                Vector2.zero, Vector2.zero, 30f);
            StyleBody(comparisonHint, 30f);
            comparisonHint.color = new Color32(200, 210, 220, 255);
            sheetNotice = InventoryUiFactory.Text(detailSheet.Content, "SheetNotice", "",
                Vector2.zero, Vector2.zero, ControlFontSize);
            StyleBody(sheetNotice, ControlFontSize);
            sheetNotice.color = new Color32(255, 224, 128, 255);
            listStatus = InventoryUiFactory.Text(host, "InventoryHint", ListHint,
                Vector2.zero, Vector2.zero, 30f);
            StyleBody(listStatus, 30f);
            listStatus.color = new Color32(200, 210, 220, 255);
        }

        private void UpdateDetailFoldouts()
        {
            if (modifiersFoldout == null || descriptionFoldout == null) return;
            modifiersCaption.text = (modifiersExpanded ? "▼ " : "▶ ") + "装備補正・オプション";
            descriptionCaption.text = (descriptionExpanded ? "▼ " : "▶ ") + "装備説明";
            sheetModifiers.gameObject.SetActive(modifiersExpanded);
            bool hasDescription = !string.IsNullOrWhiteSpace(sheetDescription.text);
            descriptionFoldout.gameObject.SetActive(hasDescription);
            sheetDescription.gameObject.SetActive(hasDescription && descriptionExpanded);
        }

        private static bool IsActive(Component component) =>
            component != null && component.gameObject.activeInHierarchy;

        private void HideDetail()
        {
            if (detailSheet != null) detailSheet.HideImmediate();
            inspectedId = null;
            if (sheetNotice != null) sheetNotice.text = "";
        }

        private void SetNotice(string message)
        {
            if (detailSheet != null && detailSheet.IsOpen)
            {
                sheetNotice.text = message;
                detailSheet.RefreshHeight(LayoutDetailSheet());
            }
            else if (listStatus != null)
            {
                listStatus.text = message;
                ApplyHeaderSpacing();
            }
        }

        private void EnsureEquipmentActions()
        {
            if (unequipButton != null) return;
            Transform host = SafeAreaLayout.ContentRoot(transform);
            ownerHeading = InventoryUiFactory.Text(host,
                "CurrentOwner", "装備先: プレイヤー",
                Vector2.zero, Vector2.zero, ControlFontSize);
            StyleBody(ownerHeading, ControlFontSize);

            for (int i = 0; i < 3; i++)
            {
                int slot = i;
                Button button = MakeAction(detailSheet.Content, "EquipSlot" + (i + 1),
                    (i + 1) + "枠に装備");
                equipSlotButtons[i] = button;
                slotButtonTexts[i] = button.GetComponentInChildren<TMP_Text>();
                button.onClick.AddListener(() => PreviewEquip(slot));
            }

            unequipButton = MakeAction(detailSheet.Content, "UnequipButton", "選択装備を解除");
            unequipButton.onClick.AddListener(UnequipSelected);

            // This is an owner-wide action, not an action on an inspected item.
            // Keep it available even when the current filter has no results.
            Transform toolbar = host.Find("FilterControls");
            unequipAllButton = MakeAction(toolbar != null ? toolbar : host,
                "UnequipAllButton", "装備全解除");
            unequipAllButton.GetComponent<Image>().color =
                new Color(0.43f, 0.22f, 0.23f, 1f);
            unequipAllButton.onClick.AddListener(UnequipAll);
        }

        private static Button MakeAction(Transform parent, string name, string caption)
        {
            Button button = InventoryUiFactory.Button(parent, name, caption,
                Vector2.zero, new Vector2(0f, 76f));
            StyleButton(button);
            return button;
        }

        private static void StyleBody(TMP_Text label, float size)
        {
            if (label == null) return;
            InventoryTextStyle.Fixed(label, size);
            label.enableWordWrapping = true;
            label.overflowMode = TextOverflowModes.Overflow;
            label.alignment = TextAlignmentOptions.TopLeft;
            label.raycastTarget = false;
        }

        private static void StyleButton(Button button)
        {
            if (button == null) return;
            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            if (label == null) return;
            StyleBody(label, ControlFontSize);
            label.alignment = TextAlignmentOptions.Center;
            RectTransform rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(12f, 6f);
            rect.offsetMax = new Vector2(-12f, -6f);
        }

        private static float Measure(TMP_Text label, float width, float minimum)
        {
            if (label == null) return minimum;
            float height = label.GetPreferredValues(label.text, Mathf.Max(1f, width), 0f).y;
            return Mathf.Max(minimum, Mathf.Ceil(height));
        }

        // Rect anchored to the top of its parent, with width as a fraction of
        // that parent's logical area (not the physical pixel size).
        private static void TopBand(RectTransform rect, float left, float right,
            float top, float height, float insetLeft = 0f, float insetRight = 0f)
        {
            if (rect == null) return;
            rect.anchorMin = new Vector2(left, 1f);
            rect.anchorMax = new Vector2(right, 1f);
            rect.pivot = new Vector2(.5f, 1f);
            rect.offsetMin = new Vector2(insetLeft, -top - height);
            rect.offsetMax = new Vector2(-insetRight, -top);
        }

        private float LogicalWidth()
        {
            RectTransform host = SafeAreaLayout.ContentRoot(transform) as RectTransform;
            return host != null && host.rect.width > 100f ? host.rect.width : 1080f;
        }

        private float ListRowWidth()
        {
            float width = contentRoot.rect.width > 100f ? contentRoot.rect.width : LogicalWidth() - 40f;
            var group = contentRoot.GetComponent<VerticalLayoutGroup>();
            return width - (group != null ? group.padding.horizontal : 24f);
        }

        private float LayoutDetailSheet()
        {
            if (detailSheet == null) return 0f;
            float width = detailSheet.Content.rect.width;
            if (width <= 100f) width = LogicalWidth() - 48f;
            float y = 12f;
            float PlaceText(TMP_Text label, float minimum)
            {
                float h = Measure(label, width - 32f, minimum);
                TopBand(label.rectTransform, 0f, 1f, y, h, 16f, 16f);
                y += h + 12f;
                return h;
            }
            void PlaceButtons(Button left, Button right = null)
            {
                bool pair = right != null && right.gameObject.activeSelf;
                float lineWidth = pair ? (width - 44f) * .5f : width - 32f;
                float h = Mathf.Max(76f, Measure(left.GetComponentInChildren<TMP_Text>(true), lineWidth - 24f, 0f) + 20f);
                if (pair) h = Mathf.Max(h, Measure(right.GetComponentInChildren<TMP_Text>(true), lineWidth - 24f, 0f) + 20f);
                TopBand((RectTransform)left.transform, 0f, pair ? .5f : 1f, y, h, 16f, pair ? 6f : 16f);
                if (pair) TopBand((RectTransform)right.transform, .5f, 1f, y, h, 6f, 16f);
                y += h + 10f;
            }
            if (!string.IsNullOrWhiteSpace(sheetNotice.text)) PlaceText(sheetNotice, 36f);
            else TopBand(sheetNotice.rectTransform, 0f, 1f, y, 0f);
            PlaceText(detailText, 48f);
            PlaceButtons(modifiersFoldout);
            if (sheetModifiers.gameObject.activeSelf) PlaceText(sheetModifiers, 48f);
            if (descriptionFoldout.gameObject.activeSelf)
            {
                PlaceButtons(descriptionFoldout);
                if (sheetDescription.gameObject.activeSelf) PlaceText(sheetDescription, 48f);
            }
            PlaceText(sheetOwnerHeading, 42f);
            PlaceText(comparisonHint, 36f);
            foreach (Button button in equipSlotButtons) PlaceButtons(button);
            PlaceButtons(unequipButton);
            PlaceButtons(favoriteButton, lockButton);
            PlaceButtons(sellButton, enhanceButton);
            return y + 10f;
        }

        private void RefreshActionControls()
        {
            if (manager == null) return;
            IReadOnlyList<string> ids = CurrentEquipmentIds;
            if (ownerHeading != null)
            {
                ownerHeading.text = targetMonster == null
                    ? "装備先: 主人公"
                    : "装備先: " + GetOwnerDisplayName(targetMonster.uniqueId);
                if (sheetOwnerHeading != null) sheetOwnerHeading.text = ownerHeading.text;
            }

            EquipmentRecord selected = manager.FindEquipment(inspectedId);
            string owner = selected != null
                ? manager.GetEquippedOwner(selected.uniqueId) : "";
            string targetOwner = targetMonster == null
                ? "プレイヤー" : targetMonster.uniqueId;
            bool equipAllowed = !bulkSelecting && selected != null &&
                (owner == "" || owner == targetOwner);

            for (int i = 0; i < equipSlotButtons.Length; i++)
            {
                if (equipSlotButtons[i] == null) continue;
                equipSlotButtons[i].interactable = equipAllowed;
                string itemName = i < ids.Count ?
                    GetDisplayName(manager.FindEquipment(ids[i])) : "空き";
                if (slotButtonTexts[i] != null)
                    slotButtonTexts[i].text = (i + 1) + "枠: " + itemName;
            }

            if (unequipButton != null)
                unequipButton.interactable =
                    !bulkSelecting && selected != null && owner == targetOwner;

            if (unequipAllButton != null)
            {
                bool hasEquippedItem = false;
                if (ids != null)
                {
                    for (int i = 0; i < ids.Count; i++)
                    {
                        if (!string.IsNullOrWhiteSpace(ids[i]))
                        {
                            hasEquippedItem = true;
                            break;
                        }
                    }
                }
                unequipAllButton.interactable = !bulkSelecting && hasEquippedItem;
            }
        }

        private string GetDisplayName(EquipmentRecord record)
        {
            if (record == null) return "空き";
            EquipmentSO def = manager.GetEquipmentDefinition(record.equipmentId);
            return def != null && !string.IsNullOrEmpty(def.displayName)
                ? def.displayName : record.equipmentId;
        }

        private void EnsureComparisonPanel()
        {
            if (comparisonPanel != null)
                return;

            comparisonPanel = GetComponentInChildren<EquipmentComparisonPanelUI>(
                true);
            if (comparisonPanel == null)
                comparisonPanel = EquipmentComparisonPanelUI.Create(SafeAreaLayout.ContentRoot(transform));
        }

        // Called by each of the three equip-slot buttons.
        public void PreviewEquip(int slot)
        {
            OpenComparison(slot, false);
        }

        // Unequip actions apply immediately; only equipping requires a
        // before/after comparison and an explicit confirmation.
        public void UnequipSelected()
        {
            if (bulkSelecting || manager == null || string.IsNullOrWhiteSpace(inspectedId))
                return;

            string id = inspectedId;
            bool removed = targetMonster == null
                ? manager.UnequipFromPlayer(id)
                : manager.UnequipFromMonster(targetMonster, id);

            if (removed)
            {
                EquipmentRecord selected = manager.FindEquipment(id);
                if (selected != null)
                    Inspect(selected);
                SetNotice("装備を解除しました。");
            }

            RefreshActionControls();
        }

        public void UnequipAll()
        {
            if (bulkSelecting || manager == null)
                return;

            bool removed = targetMonster == null
                ? manager.UnequipAllFromPlayer()
                : manager.UnequipAllFromMonster(targetMonster);

            if (removed)
            {
                // Do not clear the actual owned equipment inventory or
                // the current selection; only the owner's equipped slots.
                EquipmentRecord selected = manager.FindEquipment(inspectedId);
                if (selected != null)
                    Inspect(selected);
                SetNotice("装備3枠をすべて解除しました。装備は所持品に残っています。");
            }

            RefreshActionControls();
        }

        private void OpenComparison(int slot, bool unequip)
        {
            if (bulkSelecting || manager == null || string.IsNullOrWhiteSpace(inspectedId))
                return;

            EnsureComparisonPanel();
            if (playerManager == null)
                playerManager = FindFirstObjectByType<PlayerManager>();

            string id = inspectedId;
            OwnedMonsterRecord owner = targetMonster;
            if (!EquipmentComparisonCalculator.TryCalculate(
                    manager, playerManager, owner, id, slot, unequip,
                    out EquipmentComparisonCalculator.Comparison preview,
                    out string error))
            {
                SetNotice(error);
                return;
            }

            comparisonPanel.Show(preview, () =>
            {
                // No real changes are made while comparison is displayed.
                // If an external event changed gear during the preview,
                // require the user to confirm the updated figures again.
                if (!EquipmentComparisonCalculator.TryCalculate(
                        manager, playerManager, owner, id, slot, unequip,
                        out EquipmentComparisonCalculator.Comparison latest,
                        out string latestError))
                {
                    SetNotice(latestError);
                    return;
                }

                if (!SameComparison(preview, latest))
                {
                    comparisonPanel.Show(latest, () =>
                        ApplyComparisonIfValid(id, slot, owner, unequip, latest));
                    return;
                }

                ApplyComparisonIfValid(id, slot, owner, unequip, latest);
            });
        }

        private static bool SameComparison(
            EquipmentComparisonCalculator.Comparison a,
            EquipmentComparisonCalculator.Comparison b)
        {
            if (a.previousItem != b.previousItem ||
                a.newItem != b.newItem ||
                a.slot != b.slot || a.isUnequip != b.isUnequip)
                return false;

            for (int i = 1; i < InventoryStatFilter.Labels.Length; i++)
            {
                InventoryStat stat = (InventoryStat)i;
                if (Math.Abs(InventoryStatFilter.GetValue(a.before, stat) -
                    InventoryStatFilter.GetValue(b.before, stat)) > 0.00001d ||
                    Math.Abs(InventoryStatFilter.GetValue(a.after, stat) -
                    InventoryStatFilter.GetValue(b.after, stat)) > 0.00001d)
                    return false;
            }
            for (int i = 0; i < a.beforeOptions.Length; i++)
                if (a.beforeOptions[i] != b.beforeOptions[i] || a.afterOptions[i] != b.afterOptions[i])
                    return false;

            return true;
        }

        private void ApplyComparisonIfValid(string id, int slot,
            OwnedMonsterRecord owner, bool unequip,
            EquipmentComparisonCalculator.Comparison confirmed)
        {
            if (!EquipmentComparisonCalculator.TryCalculate(
                    manager, playerManager, owner, id, slot, unequip,
                    out EquipmentComparisonCalculator.Comparison current,
                    out string error))
            {
                SetNotice(error);
                return;
            }

            if (!SameComparison(confirmed, current))
            {
                comparisonPanel.Show(current, () =>
                    ApplyComparisonIfValid(id, slot, owner, unequip, current));
                return;
            }

            bool success = unequip
                ? (owner == null
                    ? manager.UnequipFromPlayer(id)
                    : manager.UnequipFromMonster(owner, id))
                : (owner == null
                    ? manager.EquipToPlayer(id, slot)
                    : manager.EquipToMonster(owner, id, slot));

            if (!success)
            {
                SetNotice("装備を変更できません。装備状況を確認してください。");
            }
            else
            {
                EquipmentRecord selected = manager.FindEquipment(id);
                if (selected != null)
                    Inspect(selected);
            }

            RefreshActionControls();
        }

        private void EnsureSaleActions()
        {
            if (favoriteButton != null) return;

            favoriteButton = MakeAction(detailSheet.Content,
                "FavoriteEquipment", "☆ お気に入り");
            lockButton = MakeAction(detailSheet.Content, "LockEquipment", "ロックする");
            sellButton = MakeAction(detailSheet.Content, "SellEquipment", "売却");
            enhanceButton = MakeAction(detailSheet.Content, "EnhanceEquipment", "強化");
            favoriteLabel = favoriteButton.GetComponentInChildren<TMP_Text>();
            lockLabel = lockButton.GetComponentInChildren<TMP_Text>();
            sellLabel = sellButton.GetComponentInChildren<TMP_Text>();
            sellButton.GetComponent<Image>().color =
                new Color(0.49f, 0.24f, 0.22f, 1f);

            favoriteButton.onClick.AddListener(() =>
            {
                if (bulkSelecting) return;
                EquipmentRecord selected = manager != null
                    ? manager.FindEquipment(inspectedId) : null;
                if (selected == null) return;
                manager.SetFavorite(selected.uniqueId, !selected.isFavorite);
                Inspect(selected);
            });
            lockButton.onClick.AddListener(() =>
            {
                if (bulkSelecting) return;
                EquipmentRecord selected = manager != null
                    ? manager.FindEquipment(inspectedId) : null;
                if (selected == null) return;
                manager.SetLocked(selected.uniqueId, !selected.isLocked);
                Inspect(selected);
            });
            sellButton.onClick.AddListener(ConfirmSingleSale);
            enhanceButton.GetComponent<Image>().color = new Color(0.18f, 0.43f, 0.35f, 1f);
            enhanceButton.onClick.AddListener(() =>
            {
                if (bulkSelecting || !EnhancementAllowed || !isActiveAndEnabled || manager == null ||
                    manager.FindEquipment(inspectedId) == null) return;
                if (enhancementPanel == null)
                    enhancementPanel = EquipmentEnhancementPanelUI.Ensure(SafeAreaLayout.ContentRoot(transform));
                enhancementPanel.Open(manager, inspectedId);
            });
            SetEnhancementAccess(EnhancementAllowed);
        }

        private void RefreshSaleActions()
        {
            EquipmentRecord selected = manager != null
                ? manager.FindEquipment(inspectedId) : null;
            if (favoriteButton == null) return;

            favoriteButton.interactable = !bulkSelecting && selected != null;
            lockButton.interactable = !bulkSelecting && selected != null;
            if (enhanceButton != null)
            {
                enhanceButton.gameObject.SetActive(EnhancementAllowed);
                enhanceButton.interactable = !bulkSelecting && EnhancementAllowed && selected != null;
            }
            bool canSell = !bulkSelecting && manager != null && manager.CanSell(selected);
            sellButton.interactable = canSell;

            if (favoriteLabel != null)
                favoriteLabel.text = selected != null && selected.isFavorite
                    ? "★ お気に入り" : "☆ お気に入り";
            if (lockLabel != null)
                lockLabel.text = selected != null && selected.isLocked
                    ? "ロック解除" : "ロックする";
            if (sellLabel != null)
                sellLabel.text = selected != null && manager != null
                    ? "売却 " + manager.GetEquipmentSaleGold(selected).ToString("N0") + " G"
                    : "売却";
        }

        private void ResetBulkSelection()
        {
            bulkSelecting = false;
            bulkSelected.Clear();
            if (bulkPanel != null) bulkPanel.Close();
            quickControls?.RefreshBulk(false, 0, "個");
        }

        private void SelectOrInspect(string id)
        {
            EquipmentRecord record = manager != null ? manager.FindEquipment(id) : null;
            if (record == null) return;
            if (!bulkSelecting)
            {
                if (sheetNotice != null) sheetNotice.text = "";
                if (listStatus != null) listStatus.text = ListHint;
                ApplyHeaderSpacing();
                Inspect(record);
                detailSheet.Show(LayoutDetailSheet());
                return;
            }

            if (!bulkSelected.Add(id)) bulkSelected.Remove(id);
            RefreshBulkMarks();
        }

        private void RefreshBulkMarks()
        {
            if (manager == null) return;
            int start = pageIndex * PageSize;
            for (int i = 0; i < activeRows.Count && start + i < filteredIds.Count; i++)
            {
                GameObject row = activeRows[i];
                if (!row.activeSelf) continue;
                Image icon = row.transform.Find("Icon").GetComponent<Image>();
                BulkSelectionIcon.SetSelected(icon,
                    bulkSelecting && bulkSelected.Contains(filteredIds[start + i]));
            }

            if (bulkSellButton != null)
                bulkSellButton.interactable = manager.Inventory.Count > 0 || bulkSelecting;
            if (bulkSellLabel != null)
                bulkSellLabel.text = "まとめ操作";
            bool chromeChanged = quickControls != null && bulkSellButton != null &&
                bulkSellButton.gameObject.activeSelf == bulkSelecting;
            if (chromeChanged) bulkSellButton.gameObject.SetActive(!bulkSelecting);
            quickControls?.RefreshBulk(bulkSelecting, bulkSelected.Count, "個");
            if (listStatus != null)
            {
                if (bulkSelecting)
                    listStatus.text = "まとめ操作：タップで選択を切り替えます。";
                else if (listStatus.text.StartsWith("まとめ操作：", StringComparison.Ordinal))
                    listStatus.text = ListHint;
            }

            RefreshActionControls();
            RefreshSaleActions();
            if (chromeChanged) LayoutInventoryChrome();
            else ApplyHeaderSpacing();
        }

        private void EnsureQuickControls()
        {
            Transform host = SafeAreaLayout.ContentRoot(transform);
            Transform toolbar = host.Find("FilterControls");
            if (toolbar == null || sortDropdown == null || statFilter == null ||
                rarityFilter == null || directionButton == null || bulkSellButton == null ||
                autoSellSettingsButton == null) return;
            quickControls = new InventoryQuickControls(host, toolbar, "Equipment",
                new[] { "★お気に入り", "ロック", "ゴッドレア" }, ToggleQuickFilter,
                new[] { sortDropdown, statFilter, rarityFilter }, new[] { "SortHint", "StatHint", "RarityHint" },
                directionButton, ResetFilters, new[] { "売却", "他の操作", "終了" },
                new Action[] { () => { EnsureBulkPanel(); PreviewBulkSale(bulkSelected); }, OpenBulkMenu, EndBulkSelection },
                new[] { true, false, false });
            numericPicker = new InventoryNumericPicker(host, "Equipment", InventoryNumericMetrics.EquipmentLabels);
            numericFilterButton = quickControls.AddAdvancedButton("EquipmentNumericCondition", "数値条件なし", () =>
                numericPicker.ShowCondition(numericCondition,
                    "装備ごとの素材獲得量オプションの合計（％）で絞り込みます。対象オプションがない装備は0％として判定します。",
                    value =>
                    {
                        numericCondition = value;
                        RefreshNumericControls();
                        pageIndex = 0;
                        resetScrollNextRebuild = true;
                        Rebuild();
                    }));
            RefreshNumericControls();
            RefreshQuickChips();
        }

        private void RefreshNumericControls()
        {
            if (numericFilterButton != null)
                numericFilterButton.GetComponentInChildren<TMP_Text>(true).text =
                    numericCondition.Caption(InventoryNumericMetrics.EquipmentLabels) + "（変更）";
            quickControls?.RefreshAdvancedLayout();
        }

        private void RefreshQuickChips() => quickControls?.RefreshChips(quickFilters,
            (statFilter != null && statFilter.value != 0 ? 1 : 0) +
            (rarityFilter != null && rarityFilter.value != 0 ? 1 : 0) +
            (numericCondition.Active ? 1 : 0));

        private void ToggleQuickFilter(int index)
        {
            quickFilters[index] = !quickFilters[index];
            pageIndex = 0;
            resetScrollNextRebuild = true;
            Rebuild();
            LayoutInventoryChrome();
        }

        private void ResetFilters()
        {
            Array.Clear(quickFilters, 0, quickFilters.Length);
            numericCondition = default;
            RefreshNumericControls();
            statFilter.SetValueWithoutNotify(0);
            rarityFilter.SetValueWithoutNotify(0);
            pageIndex = 0;
            resetScrollNextRebuild = true;
            Rebuild();
            LayoutInventoryChrome();
        }

        private void EnsureBulkPanel()
        {
            if (bulkPanel == null)
                bulkPanel = ProgressionPanelUI.Create(
                    SafeAreaLayout.ContentRoot(transform), "EquipmentBulkActions");
        }

        private void BeginBulkSelection()
        {
            if (quickControls == null) { OpenBulkMenu(); return; }
            if (manager == null) return;
            ListAnchor anchor = CaptureListAnchor();
            HideDetail();
            quickControls.Close();
            bulkSelecting = true;
            RefreshBulkMarks();
            LayoutInventoryChrome();
            RestoreListAnchor(anchor);
        }

        private void EndBulkSelection()
        {
            ListAnchor anchor = CaptureListAnchor();
            ResetBulkSelection();
            RefreshBulkMarks();
            LayoutInventoryChrome();
            RestoreListAnchor(anchor);
            RefreshInspectedDetail();
        }

        private void OpenBulkMenu()
        {
            if (manager == null) return;
            HideDetail();
            EnsureBulkPanel();

            bool anySelected = bulkSelected.Count > 0;
            var entries = new List<ProgressionPanelUI.Item>
            {
                new ProgressionPanelUI.Item("一覧で複数選択する", () =>
                {
                    bulkSelecting = true;
                    bulkPanel.Close();
                    RefreshBulkMarks();
                }),
                new ProgressionPanelUI.Item("絞り込み結果をすべて選択", () =>
                {
                    bulkSelecting = true;
                    bulkSelected.UnionWith(filteredIds);
                    bulkPanel.Close();
                    RefreshBulkMarks();
                }),
                new ProgressionPanelUI.Item("選択した装備をロック", anySelected ? () => SetSelectedProtection(true, true) : null),
                new ProgressionPanelUI.Item("選択した装備のロックを解除", anySelected ? () => SetSelectedProtection(true, false) : null),
                new ProgressionPanelUI.Item("選択した装備をお気に入り登録", anySelected ? () => SetSelectedProtection(false, true) : null),
                new ProgressionPanelUI.Item("選択した装備のお気に入りを解除", anySelected ? () => SetSelectedProtection(false, false) : null),
                new ProgressionPanelUI.Item("選択した装備を売却", anySelected ? () => PreviewBulkSale(bulkSelected) : null),
                new ProgressionPanelUI.Item("絞り込み結果を一括売却", () => PreviewBulkSale(filteredIds, filteredOnly: true))
            };
            bulkPanel.Show("装備のまとめ操作", entries,
                $"選択中 {bulkSelected.Count}個。ページや絞り込みを変えても選択は保持します。",
                "選択を解除・終了", EndBulkSelection);
        }

        private void SetSelectedProtection(bool locked, bool value)
        {
            if (manager == null || bulkSelected.Count == 0) return;
            // The manager sends one change notification for the whole batch.
            if (manager.SetEquipmentProtectionBatch(bulkSelected, locked, value) > 0)
                FindFirstObjectByType<SaveManager>()?.SaveGame();
            bulkPanel.Close();
            RefreshBulkMarks();
        }

        private void ConfirmSingleSale()
        {
            if (bulkSelecting || manager == null || string.IsNullOrEmpty(inspectedId)) return;
            EquipmentRecord selected = manager.FindEquipment(inspectedId);
            if (!manager.CanSell(selected)) return;

            string id = selected.uniqueId;
            string name = GetDisplayName(selected);
            long gold = manager.GetEquipmentSaleGold(selected);
            saleDialog.Show(
                name + " を売却しますか？\n\n" +
                "獲得: " + gold.ToString("N0") + " G\n" +
                "※装備は消失し、元に戻せません。",
                () =>
                {
                    if (!manager.TrySellEquipment(id, out long earned)) return;
                    bool saved = FindFirstObjectByType<SaveManager>()?.SaveGame() == true;
                    if (!saved)
                        Debug.LogWarning("[EquipmentSale] 売却結果を保存できませんでした。", this);
                    if (inspectedId == id) HideDetail();
                    SetNotice("売却しました: " + earned.ToString("N0") + " G" +
                        (!saved ? "\nセーブに失敗しました。保存状況を確認してください。" : ""));
                    RefreshActionControls();
                });
        }

        private void PreviewBulkSale(IEnumerable<string> candidates, bool filteredOnly = false)
        {
            if (manager == null) return;
            var candidateIds = new HashSet<string>(candidates, StringComparer.Ordinal);
            var ids = new List<string>();
            var rows = new List<ProgressionPanelUI.Item>();
            long gold = 0L;
            // Stable inventory order and a detached snapshot through the
            // confirmation dialog. The manager rechecks current protection.
            foreach (EquipmentRecord record in manager.Inventory)
            {
                if (record == null || !candidateIds.Contains(record.uniqueId) ||
                    !manager.CanSell(record)) continue;
                ids.Add(record.uniqueId);
                long itemGold = manager.GetEquipmentSaleGold(record);
                gold = LongMath.SaturatingAdd(gold, itemGold);
                rows.Add(new ProgressionPanelUI.Item(
                    $"{GetDisplayName(record)} Lv.{record.level} ／ {itemGold:N0} G"));
            }
            bulkPanel.Show("売却する装備を確認", rows,
                $"売却可能 {ids.Count:N0}個 ／ 合計 {gold:N0} G。ロック・お気に入り・装備中は除外します。" +
                (filteredOnly && numericCondition.Active ? "\n条件: " + numericCondition.Caption(InventoryNumericMetrics.EquipmentLabels) : ""),
                ids.Count > 0 ? "確認して売却" : null, () =>
                {
                    int previewCount = ids.Count;
                    saleDialog.Show(
                        $"{ids.Count:N0}個の装備を売却します。\n合計 {gold:N0} G\n" +
                        "この操作は元に戻せません。",
                        () =>
                        {
                            if (manager == null) return;
                            // Only the IDs shown at preview are sold. Recheck the
                            // current filtered set, including the exact numeric
                            // condition, before the manager's protection check.
                            if (filteredOnly)
                            {
                                var current = new HashSet<string>(filteredIds, StringComparer.Ordinal);
                                ids.RemoveAll(id => !current.Contains(id) ||
                                    !InventoryNumericMetrics.MatchesEquipment(numericCondition, manager.FindEquipment(id)));
                            }
                            int sold = manager.SellEquipmentBatch(ids, out long earned);
                            bool saved = sold == 0 || FindFirstObjectByType<SaveManager>()?.SaveGame() == true;
                            RefreshBulkMarks();
                            bulkPanel.ShowText("売却結果",
                                $"{sold:N0}個を売却しました。獲得 {earned:N0} G" +
                                (sold < previewCount ? "\n保護済み・所持一覧外・条件に合わなくなった装備は売却対象から外れました。" : "") +
                                (!saved ? "\nセーブに失敗しました。保存状況を確認してください。" : ""));
                        });
                }, "操作へ戻る", OpenBulkMenu);
        }

        private void EnsurePagingControls()
        {
            if (previousPageButton != null) return;

            GameObject barObject = new GameObject(
                "EquipmentPageControls", typeof(RectTransform));
            barObject.transform.SetParent(SafeAreaLayout.ContentRoot(transform), false);
            RectTransform bar = barObject.GetComponent<RectTransform>();
            bar.anchorMin = new Vector2(0f, 0f);
            bar.anchorMax = new Vector2(1f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.anchoredPosition = new Vector2(0f, 12f);
            bar.sizeDelta = new Vector2(0f, 87f);

            var buttonSize = new Vector2(277.5f, 81f);
            previousPageButton = InventoryUiFactory.Button(bar,
                "PreviousPage", "◀ 前へ",
                new Vector2(24f, -3f), buttonSize);
            nextPageButton = InventoryUiFactory.Button(bar,
                "NextPage", "次へ ▶",
                Vector2.zero, buttonSize);
            RectTransform nextRect = nextPageButton.GetComponent<RectTransform>();
            nextRect.anchorMin = new Vector2(1f, 1f);
            nextRect.anchorMax = Vector2.one;
            nextRect.pivot = Vector2.one;
            nextRect.anchoredPosition = new Vector2(-24f, -3f);

            pageText = InventoryUiFactory.Text(bar, "PageNumber",
                "1 / 1", Vector2.zero, new Vector2(300f, 81f), 25f);
            RectTransform labelRect = pageText.rectTransform;
            labelRect.anchorMin = new Vector2(0.5f, 1f);
            labelRect.anchorMax = labelRect.anchorMin;
            labelRect.pivot = new Vector2(0.5f, 1f);
            labelRect.anchoredPosition = new Vector2(0f, -3f);
            pageText.alignment = TextAlignmentOptions.Center;

            previousPageButton.onClick.AddListener(PreviousPage);
            nextPageButton.onClick.AddListener(NextPage);
            StyleButton(previousPageButton);
            StyleButton(nextPageButton);
            StyleBody(pageText, ControlFontSize);
            pageText.alignment = TextAlignmentOptions.Center;
            TopBand((RectTransform)previousPageButton.transform, 0f, .26f, 3f, 81f, 24f, 4f);
            TopBand((RectTransform)nextPageButton.transform, .74f, 1f, 3f, 81f, 4f, 24f);
            TopBand(pageText.rectTransform, .26f, .74f, 3f, 81f, 6f, 6f);
        }

        private void LateUpdate()
        {
            if (!layoutReady) return;
            float width = LogicalWidth();
            if (Mathf.Abs(lastLogicalWidth - width) < 1f) return;
            LayoutInventoryChrome();
            // Rebind the current page after a real width change, preserving
            // its visible anchor; all text-driven row heights may change.
            Rebuild();
        }

        private void LayoutInventoryChrome()
        {
            Transform host = SafeAreaLayout.ContentRoot(transform);
            float width = LogicalWidth();
            lastLogicalWidth = width;
            var title = host.Find("Title")?.GetComponent<TMP_Text>();
            if (title != null)
            {
                StyleBody(title, 42f);
                title.alignment = TextAlignmentOptions.MidlineLeft;
                TopBand(title.rectTransform, 0f, .78f, 14f, 70f, 26f, 8f);
            }
            if (closeButton != null)
            {
                StyleButton(closeButton);
                TopBand((RectTransform)closeButton.transform, .78f, 1f, 14f, 70f, 5f, 24f);
            }
            if (countText != null)
            {
                StyleBody(countText, ControlFontSize);
                TopBand(countText.rectTransform, 0f, .48f, 90f, 110f, 26f, 8f);
            }
            if (ownerHeading != null)
                TopBand(ownerHeading.rectTransform, .48f, 1f, 90f, 110f, 8f, 24f);

            Transform filters = host.Find("FilterControls");
            float filterHeight = 0f;
            if (quickControls != null && filters is RectTransform quickRect)
            {
                filterHeight = quickControls.LayoutToolbar(width, width - 48f,
                    autoSellSettingsButton, bulkSellButton, unequipAllButton);
            }
            else if (filters is RectTransform filterRect && sortDropdown != null &&
                statFilter != null && rarityFilter != null)
            {
                float colWidth = (width / 3f) - 24f;
                float sortHeight = PrepareDropdown(sortDropdown, colWidth);
                float statHeight = PrepareDropdown(statFilter, colWidth);
                float rarityHeight = PrepareDropdown(rarityFilter, colWidth);
                float dropdownHeight = Mathf.Max(sortHeight, Mathf.Max(statHeight, rarityHeight));
                string[] hints = { "SortHint", "StatHint", "RarityHint" };
                TMP_Dropdown[] selectors = { sortDropdown, statFilter, rarityFilter };
                for (int i = 0; i < selectors.Length; i++)
                {
                    float left = i / 3f, right = (i + 1) / 3f;
                    var hint = filters.Find(hints[i])?.GetComponent<TMP_Text>();
                    if (hint != null)
                    {
                        StyleBody(hint, 28f);
                        hint.alignment = TextAlignmentOptions.MidlineLeft;
                        TopBand(hint.rectTransform, left, right, 0f, 42f, 12f, 12f);
                    }
                    TopBand((RectTransform)selectors[i].transform, left, right, 42f,
                        dropdownHeight, 12f, 12f);
                }
                Button[] buttons = { autoSellSettingsButton, bulkSellButton, directionButton, unequipAllButton };
                float rowWidth = width / 4f - 24f;
                float buttonHeight = 72f;
                foreach (Button button in buttons)
                {
                    if (button == null) continue;
                    StyleButton(button);
                    buttonHeight = Mathf.Max(buttonHeight,
                        Measure(button.GetComponentInChildren<TMP_Text>(true), rowWidth - 24f, 0f) + 20f);
                }
                // Reserve a two-line caption even when today's selection count
                // is short. A later large bulk count cannot overlap the list.
                buttonHeight = Mathf.Max(buttonHeight, 96f);
                for (int i = 0; i < buttons.Length; i++)
                    if (buttons[i] != null)
                        TopBand((RectTransform)buttons[i].transform, i / 4f, (i + 1) / 4f,
                            54f + dropdownHeight, buttonHeight, 12f, 12f);
                filterHeight = 54f + dropdownHeight + buttonHeight + 8f;
            }
            else if (unequipAllButton != null)
                filterHeight = 84f;
            filterChromeHeight = filterHeight;
            ApplyHeaderSpacing();
        }

        private void ApplyHeaderSpacing()
        {
            if (countText == null || ownerHeading == null || listStatus == null) return;
            Transform host = SafeAreaLayout.ContentRoot(transform);
            float width = LogicalWidth();
            float headerHeight = Mathf.Max(64f, Measure(countText, width * .48f - 34f, 0f) + 8f);
            headerHeight = Mathf.Max(headerHeight, Measure(ownerHeading, width * .52f - 32f, 0f) + 8f);
            TopBand(countText.rectTransform, 0f, .48f, 90f, headerHeight, 26f, 8f);
            TopBand(ownerHeading.rectTransform, .48f, 1f, 90f, headerHeight, 8f, 24f);
            float filterTop = 98f + headerHeight;
            if (host.Find("FilterControls") is RectTransform filters &&
                sortDropdown != null && statFilter != null && rarityFilter != null)
                TopBand(filters, 0f, 1f, filterTop, filterChromeHeight,
                    quickControls != null ? 24f : 0f, quickControls != null ? 24f : 0f);
            else if (unequipAllButton != null)
                TopBand((RectTransform)unequipAllButton.transform, 0f, 1f, filterTop, 76f, 20f, 20f);
            float hintTop = filterTop + filterChromeHeight;
            float hintHeight = Measure(listStatus, width - 52f, 40f) + 4f;
            TopBand(listStatus.rectTransform, 0f, 1f, hintTop, hintHeight, 26f, 26f);
            ScrollRect scroll = contentRoot != null
                ? contentRoot.GetComponentInParent<ScrollRect>(true) : null;
            if (scroll != null)
            {
                RectTransform rect = scroll.GetComponent<RectTransform>();
                // Replace both old inline action/detail reservations. Only the
                // fixed paging bar remains below the full-height list now.
                rect.offsetMax = new Vector2(rect.offsetMax.x, -hintTop - hintHeight - 8f);
                float bulkHeight = quickControls?.LayoutFooter(width, ListBottom) ?? 0f;
                rect.offsetMin = new Vector2(rect.offsetMin.x, ListBottom + bulkHeight);
            }
        }

        private static float PrepareDropdown(TMP_Dropdown dropdown, float width)
        {
            float height = 78f;
            if (dropdown.captionText != null)
            {
                StyleBody(dropdown.captionText, ControlFontSize);
                dropdown.captionText.alignment = TextAlignmentOptions.MidlineLeft;
                RectTransform rect = dropdown.captionText.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(12f, 6f);
                rect.offsetMax = new Vector2(-12f, -6f);
                foreach (TMP_Dropdown.OptionData option in dropdown.options)
                    height = Mathf.Max(height, Mathf.Ceil(dropdown.captionText.GetPreferredValues(
                        option.text ?? "", Mathf.Max(1f, width - 24f), 0f).y) + 18f);
            }
            if (dropdown.itemText != null)
            {
                StyleBody(dropdown.itemText, ControlFontSize);
                dropdown.itemText.alignment = TextAlignmentOptions.MidlineLeft;
                RectTransform rect = dropdown.itemText.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(12f, 6f);
                rect.offsetMax = new Vector2(-12f, -6f);
                Toggle item = dropdown.itemText.GetComponentInParent<Toggle>(true);
                if (item != null)
                {
                    RectTransform rt = (RectTransform)item.transform;
                    rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                }
            }
            if (dropdown.template != null)
            {
                dropdown.template.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                    Mathf.Min(height * 5f, 420f));
                ScrollViewLayout.Prepare(dropdown.template.GetComponent<ScrollRect>());
            }
            return height;
        }

        private float RowHeight(int index)
        {
            LayoutElement element = activeRows[index].GetComponent<LayoutElement>();
            return element != null ? Mathf.Max(1f, element.preferredHeight) : 140f;
        }

        private ListAnchor CaptureListAnchor()
        {
            if (contentRoot == null || activeRows.Count == 0) return null;
            int start = renderedPageIndex * PageSize;
            int count = Mathf.Min(activeRows.Count, Mathf.Max(0, filteredIds.Count - start));
            if (count == 0) return null;
            var group = contentRoot.GetComponent<VerticalLayoutGroup>();
            float top = group != null ? group.padding.top : 8f;
            float spacing = group != null ? group.spacing : 8f;
            float scrollY = Mathf.Max(0f, contentRoot.anchoredPosition.y);
            var anchor = new ListAnchor();
            for (int i = 0; i < count; i++) anchor.ids.Add(filteredIds[start + i]);
            for (int i = 0; i < count; i++)
            {
                float rowHeight = RowHeight(i);
                if (scrollY < top + rowHeight + spacing || i == count - 1)
                {
                    anchor.first = i;
                    anchor.offset = scrollY - top;
                    break;
                }
                top += rowHeight + spacing;
            }
            return anchor;
        }

        private void RestoreListAnchor(ListAnchor anchor)
        {
            ScrollRect scroll = contentRoot.GetComponentInParent<ScrollRect>();
            if (scroll == null) return;
            int start = pageIndex * PageSize;
            int count = Mathf.Min(activeRows.Count, Mathf.Max(0, filteredIds.Count - start));
            scroll.StopMovement();
            if (anchor == null || count == 0)
            {
                contentRoot.anchoredPosition = new Vector2(contentRoot.anchoredPosition.x, 0f);
                return;
            }

            // Keep the page. If sorting/protection/sale removed the exact
            // visible row, prefer the nearest surviving neighbour on that page.
            int index = Mathf.Clamp(anchor.first, 0, count - 1);
            bool found = false;
            for (int distance = 0; distance < anchor.ids.Count && !found; distance++)
            {
                int nearest = anchor.first + distance;
                if (nearest < anchor.ids.Count)
                {
                    int absolute = filteredIds.IndexOf(anchor.ids[nearest], start, count);
                    if (absolute >= 0) { index = absolute - start; found = true; }
                }
                nearest = anchor.first - distance;
                if (!found && distance > 0 && nearest >= 0)
                {
                    int absolute = filteredIds.IndexOf(anchor.ids[nearest], start, count);
                    if (absolute >= 0) { index = absolute - start; found = true; }
                }
            }
            var group = contentRoot.GetComponent<VerticalLayoutGroup>();
            float top = group != null ? group.padding.top : 8f;
            float bottom = group != null ? group.padding.bottom : 12f;
            float spacing = group != null ? group.spacing : 8f;
            float position = top;
            float total = top + bottom + Mathf.Max(0, count - 1) * spacing;
            for (int i = 0; i < count; i++)
            {
                float height = RowHeight(i);
                total += height;
                if (i < index) position += height + spacing;
            }
            position += Mathf.Clamp(anchor.offset, -top, RowHeight(index) - 1f);
            float viewportHeight = scroll.viewport != null
                ? scroll.viewport.rect.height : ((RectTransform)scroll.transform).rect.height;
            float max = Mathf.Max(0f, total - viewportHeight);
            contentRoot.anchoredPosition = new Vector2(contentRoot.anchoredPosition.x,
                Mathf.Clamp(position, 0f, max));
        }

        private void RefreshPageControls()
        {
            int pages = Math.Max(1,
                (filteredIds.Count + PageSize - 1) / PageSize);
            if (pageText != null)
                pageText.text = (pageIndex + 1) + " / " + pages +
                    " (30個/ページ)";
            if (previousPageButton != null)
                previousPageButton.interactable = pageIndex > 0;
            if (nextPageButton != null)
                nextPageButton.interactable = pageIndex + 1 < pages;
        }

        private void EnsureControls()
        {
            // Serialized TMP_Dropdowns come from the prefab, never rebuilt
            // as GameObjects when the inventory is opened.
            Transform controls = SafeAreaLayout.ContentRoot(transform).Find("FilterControls");
            if (controls == null)
            {
                Debug.LogError(
                    "[EquipmentInventoryUI] FilterControlsがPrefabにありません。" +
                    " MixMaster/UI/インベントリフィルターをPrefabに反映 を実行してください。",
                    this);
                return;
            }

            sortDropdown = controls.Find("SortDropdown")?.GetComponent<TMP_Dropdown>();
            statFilter = controls.Find("StatFilter")?.GetComponent<TMP_Dropdown>();
            rarityFilter = controls.Find("RarityFilter")?.GetComponent<TMP_Dropdown>();
            directionButton = controls.Find("Direction")?.GetComponent<Button>();
            bulkSellButton =
                controls.Find("BulkSellEquipment")?.GetComponent<Button>();
            autoSellSettingsButton =
                controls.Find("AutoSellEquipment")?.GetComponent<Button>();
            if (sortDropdown == null || statFilter == null ||
                rarityFilter == null || directionButton == null ||
                bulkSellButton == null || autoSellSettingsButton == null)
            {
                Debug.LogError(
                    "[EquipmentInventoryUI] Prefab内の絞り込みUIが不足しています。" +
                    " UnityのPrefab更新メニューを実行してください。", this);
                return;
            }

            directionLabel = directionButton.GetComponentInChildren<TMP_Text>();
            bulkSellLabel = bulkSellButton.GetComponentInChildren<TMP_Text>();
            if (bulkSellLabel != null) bulkSellLabel.text = "まとめ操作";
            if (rarityFilter.options.Count != RarityChoices.Length)
            {
                int selected = rarityFilter.value;
                rarityFilter.ClearOptions();
                rarityFilter.AddOptions(new List<string>(RarityChoices));
                rarityFilter.SetValueWithoutNotify(Mathf.Clamp(selected, 0,
                    RarityChoices.Length - 1));
            }
            if (sortDropdown.options.Count != SortChoices.Length)
            {
                int selected = sortDropdown.value;
                sortDropdown.ClearOptions();
                sortDropdown.AddOptions(new List<string>(SortChoices));
                sortDropdown.SetValueWithoutNotify(Mathf.Clamp(selected, 0, SortChoices.Length - 1));
            }
            if (statFilter.options.Count != FilterChoices.Length)
            {
                int selected = statFilter.value;
                statFilter.ClearOptions();
                statFilter.AddOptions(new List<string>(FilterChoices));
                statFilter.SetValueWithoutNotify(Mathf.Clamp(selected, 0,
                    statFilter.options.Count - 1));
            }

            sortDropdown.onValueChanged.AddListener(SortBy);
            statFilter.onValueChanged.AddListener(FilterByStat);
            rarityFilter.onValueChanged.AddListener(FilterByRarity);
            bulkSellButton.onClick.AddListener(BeginBulkSelection);
            autoSellSettingsButton.onClick.AddListener(() =>
                autoSellDialog?.OpenEquipment());
            directionButton.onClick.AddListener(() =>
            {
                ascending = !ascending;
                if (directionLabel != null)
                    directionLabel.text = ascending ? "昇順" : "降順";
                pageIndex = 0;
                resetScrollNextRebuild = true;
                Rebuild();
            });
        }

        private static string[] BuildFilterChoices()
        {
            var options = new List<string>(InventoryProtectionIcons.CombinedStatFilterLabels)
            {
                "オプションなし", "オプション1枠", "オプション2枠", "オプション3枠"
            };
            return options.ToArray();
        }

        private static string[] BuildSortChoices()
        {
            var options = new List<string> { "入手順", "レベル" };
            for (int i = 1; i < InventoryStatFilter.Labels.Length; i++)
                options.Add(InventoryStatFilter.Labels[i]);
            options.Add("お気に入り優先");
            options.Add("ロック優先");
            options.Add("オプション数");
            options.Add("モンスター素材獲得量");
            options.Add("ダンジョン固有素材獲得量");
            return options.ToArray();
        }

    }
}
