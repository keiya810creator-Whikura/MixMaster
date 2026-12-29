using System;
using System.Linq;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MixMaster.Core;
using MixMaster.Player;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class OwnedMonsterListUI : MonoBehaviour
    {
        [Header("Panel")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private RectTransform contentRoot;
        [SerializeField] private OwnedMonsterEntryUI entryPrefab;
        [SerializeField] private TMP_Text countText;
        [SerializeField] private GameObject emptyState;
        [SerializeField] private Button closeButton;
        [SerializeField] private Toggle displayModeToggle;
        [SerializeField] private TMP_Text displayModeText;
        [SerializeField] private OwnedMonsterDetailUI detailPanel;
        [Header("Page Controls")]
        [SerializeField] private Button previousPageButton;
        [SerializeField] private Button nextPageButton;
        [SerializeField] private TMP_Text pageNumberText;
        [SerializeField] private TMP_Text goldText;

        [Header("Protection Icons")]
        [SerializeField] private Sprite favoriteSprite;
        [SerializeField] private Sprite lockSprite;
        [SerializeField] private Sprite farmSprite;

        [Header("Input")]
        [SerializeField] private bool lockPlayerMovementWhileOpen = true;
        [SerializeField] private bool disableJoystickWhileOpen = true;

        private const int PageSize = 30;
        public const string FarmHoldHintText = "長押しでファーム登録・解除";
        internal static int StageSortIndex => InventoryStatFilter.Labels.Length + 3;
        internal static int TotalIvSortIndex => StageSortIndex + 1;
        private readonly List<OwnedMonsterEntryUI> entries =
            new List<OwnedMonsterEntryUI>(PageSize);
        private readonly List<int> filteredIndices = new List<int>();
        private readonly Dictionary<string, CharacterStats> statCache =
            new Dictionary<string, CharacterStats>(StringComparer.Ordinal);
        private int pageIndex;
        private Button bulkSellButton;
        private Button autoSellSettingsButton;
        private InventoryBulkSaleDialog bulkSaleDialog;
        private InventoryAutoSellDialog autoSellDialog;
        private GameManager gameManager;

        private MonsterManager monsterManager;
        private MonsterCatalogSO catalog;
        private PlayerController player;
        private FloatingJoystick joystick;
        private bool subscribed;
        private EquipmentManager equipmentManager;
        private bool showIndividualValues;

        private TMP_Dropdown sortDropdown;
        private TMP_Dropdown statFilterDropdown;
        private TMP_Dropdown thresholdDropdown;
        private Button sortDirectionButton;
        private TMP_Text directionText;
        private TMP_Text farmHoldHint;
        private bool ascending;
        private bool bulkSelecting;
        private InventoryQuickControls quickControls;
        private readonly bool[] quickFilters = new bool[3];
        private int minimumPerfectIv = MaxIvFilterPicker.DefaultMinimum;
        private MaxIvFilterPicker perfectIvPicker;
        private InventoryNumericPicker numericPicker;
        private InventoryNumericCondition numericCondition;
        private int customRankPercent = 25;
        private Button numericFilterButton, rankPercentButton;
        private string farmStatusMessage, emptyListMessage;
        private readonly HashSet<string> bulkSelected = new HashSet<string>(StringComparer.Ordinal);
        private ProgressionPanelUI bulkPanel;
        private RectTransform filterPanel;
        private PartyFormationBarUI partyFormationBar;
        private float chromeWidth = -1f;
        private bool chromeDirty = true;
        private InventoryScrollDragTracker scrollDrag;
        private bool acquisitionPending;
        private struct ListAnchor
        {
            public string Id;
            public int Row;
            public float Offset;
            public bool Valid => !string.IsNullOrEmpty(Id);
        }

        public static readonly string[] SortOptions = CreateSortOptions();
        public static readonly string[] ThresholdOptions =
        {
            "上位25%", "上位50%", "上位75%", "0以外",
            "下位25%", "下位50%", "下位75%", "0"
        };

        public static readonly string[] MonsterFilterOptions = BuildMonsterFilterOptions();

        private static string[] BuildMonsterFilterOptions()
        {
            var options = new List<string>(InventoryProtectionIcons.CombinedStatFilterLabels)
            {
                "称号有り", "称号なし", $"Lv{BreedingManager.MinimumParentLevel}以上", $"Lv{BreedingManager.MinimumParentLevel}未満"
            };
            return options.ToArray();
        }

        private static bool MatchesMonsterFilter(int filter, OwnedMonsterRecord record)
        {
            bool titled = !string.IsNullOrWhiteSpace(record.titleId);
            if (filter == MonsterFilterOptions.Length - 4) return titled;
            if (filter == MonsterFilterOptions.Length - 3) return !titled;
            if (filter == MonsterFilterOptions.Length - 2) return record.level >= BreedingManager.MinimumParentLevel;
            if (filter == MonsterFilterOptions.Length - 1) return record.level < BreedingManager.MinimumParentLevel;
            return InventoryProtectionIcons.MatchesCombinedStatFilter(
                filter, record.isFavorite, record.isLocked);
        }

        private void Awake()
        {
            if (panelRoot == null)
                panelRoot = gameObject;

            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(
                    Close);

                EdgeBackNavigation.Bind(closeButton, transform).onClick.AddListener(
                    Close);
            }

            if (displayModeToggle != null)
            {
                displayModeToggle.onValueChanged
                    .RemoveListener(
                        HandleDisplayModeChanged);

                displayModeToggle.onValueChanged
                    .AddListener(
                        HandleDisplayModeChanged);

                showIndividualValues =
                    displayModeToggle.isOn;
            }

            RefreshDisplayModeText();
            EnsureSortingControls();
            EnsureQuickControls();
            partyFormationBar = GetComponentInChildren<PartyFormationBarUI>(true);
            EnsureDisplayToggleHitArea();
            var scroll = contentRoot != null ? contentRoot.GetComponentInParent<ScrollRect>(true) : null;
            if (scroll != null)
                scrollDrag = scroll.GetComponent<InventoryScrollDragTracker>() ??
                    scroll.gameObject.AddComponent<InventoryScrollDragTracker>();
            LayoutInventoryChrome();
            if (previousPageButton != null)
                previousPageButton.onClick.AddListener(PreviousPage);
            if (nextPageButton != null)
                nextPageButton.onClick.AddListener(NextPage);
            EnsureBulkSaleDialog();
            autoSellDialog = InventoryAutoSellDialog.Ensure(SafeAreaLayout.ContentRoot(transform));
        }

        private void OnEnable()
        {
            if (panelRoot == null ||
                panelRoot == gameObject ||
                panelRoot.activeSelf)
            {
                HandlePanelOpened();
            }
        }

        private void OnDisable()
        {
            if (autoSellDialog != null)
                autoSellDialog.Close();
            if (panelRoot == null ||
                panelRoot == gameObject)
            {
                HandlePanelClosed();
            }
        }

        private void OnDestroy()
        {
            if (closeButton != null)
                closeButton.onClick.RemoveListener(Close);
            if (previousPageButton != null)
                previousPageButton.onClick.RemoveListener(PreviousPage);
            if (nextPageButton != null)
                nextPageButton.onClick.RemoveListener(NextPage);

            if (displayModeToggle != null)
            {
                displayModeToggle.onValueChanged
                    .RemoveListener(
                        HandleDisplayModeChanged);
            }

            Unsubscribe();
        }

        public void Open()
        {
            GameAudio.Play(SoundCue.Confirm);
            if (panelRoot == null)
                panelRoot = gameObject;

            if (!panelRoot.activeSelf)
            {
                panelRoot.SetActive(true);
            }
            else
            {
                HandlePanelOpened();
            }
        }

        public void Close()
        {
            GameAudio.Play(SoundCue.Back);
            if (panelRoot == null)
                panelRoot = gameObject;

            HandlePanelClosed();
            if (autoSellDialog != null)
                autoSellDialog.Close();

            if (panelRoot.activeSelf)
                panelRoot.SetActive(false);
        }

        public void Rebuild() => Rebuild(true);

        private void Rebuild(bool preserveAnchor, bool passiveAcquisition = false)
        {
            acquisitionPending = false;
            ListAnchor anchor = preserveAnchor ? CaptureListAnchor() : default;
            CacheReferences();
            filteredIndices.Clear();

            if (contentRoot == null || entryPrefab == null ||
                monsterManager == null)
            {
                HidePooledEntries();
                RefreshCount(0);
                RefreshPageControls();
                return;
            }

            IReadOnlyList<OwnedMonsterRecord> owned = monsterManager.OwnedMonsters;
            int sortValue = sortDropdown != null ? sortDropdown.value : 0;
            int filterValue = statFilterDropdown != null ? statFilterDropdown.value : 0;
            int thresholdValue = thresholdDropdown != null ? thresholdDropdown.value : 0;


            for (int i = 0; i < owned.Count; i++)
            {
                OwnedMonsterRecord record = owned[i];
                if (record != null &&
                    MatchesMonsterFilter(filterValue, record) &&
                    (!quickFilters[0] || record.isFavorite) &&
                    (!quickFilters[1] || MonsterNameBadge.CountMax(record.individualValues) >= minimumPerfectIv) &&
                    (!quickFilters[2] || record.isLocked) &&
                    InventoryNumericMetrics.MatchesMonster(numericCondition, record, GetCachedStats))
                    filteredIndices.Add(i);
            }

            RefreshQuickChips();
            // Lazy: with acquisition or level ordering and no numeric
            // filters, calculate stats only for the visible page.
            if (filterValue > 0 &&
                filterValue < InventoryStatFilter.Labels.Length &&
                filteredIndices.Count > 0)
            {
                InventoryStat selected = (InventoryStat)filterValue;
                bool bottom = thresholdValue >= 4 && thresholdValue <= 6;
                if (thresholdValue < 3 || bottom)
                {
                    var scores = new List<double>(filteredIndices.Count);
                    foreach (int index in filteredIndices)
                        scores.Add(GetValueForSorting(owned[index], selected));

                    if (bottom) scores.Sort();
                    else scores.Sort((x, y) => y.CompareTo(x));
                    int quartile = bottom ? thresholdValue - 3 : thresholdValue + 1;
                    int percent = quartile == 1 ? customRankPercent : quartile * 25;
                    int cutoff = Mathf.Clamp((int)(((long)scores.Count * percent + 99L) / 100L) - 1,
                        0, scores.Count - 1);
                    double boundary = scores[cutoff];
                    filteredIndices.RemoveAll(index => bottom
                        ? GetValueForSorting(owned[index], selected) > boundary
                        : GetValueForSorting(owned[index], selected) < boundary);
                }
                else
                {
                    bool zeroOnly = thresholdValue == 7;
                    filteredIndices.RemoveAll(index =>
                        (Math.Abs(GetValueForSorting(owned[index], selected)) < 0.000001d) != zeroOnly);
                }
            }

            int[] stages = sortValue == StageSortIndex
                ? GetStageSortKeys(owned, filteredIndices, catalog) : null;

            filteredIndices.Sort((a, b) =>
            {
                if (stages != null)
                    return CompareStage(stages[a], stages[b], a, b, ascending);

                int cmp;
                if (sortValue == 0)
                    cmp = b.CompareTo(a);
                else if (sortValue == 1)
                    cmp = owned[b].level.CompareTo(owned[a].level);
                else if (sortValue == InventoryStatFilter.Labels.Length + 1)
                    cmp = owned[b].isFavorite.CompareTo(owned[a].isFavorite);
                else if (sortValue == InventoryStatFilter.Labels.Length + 2)
                    cmp = owned[b].isLocked.CompareTo(owned[a].isLocked);
                else if (sortValue == TotalIvSortIndex)
                    cmp = InventoryNumericMetrics.TotalIv(owned[b].individualValues).CompareTo(
                        InventoryNumericMetrics.TotalIv(owned[a].individualValues));
                else
                {
                    InventoryStat stat = (InventoryStat)(sortValue - 1);
                    cmp = GetValueForSorting(owned[b], stat).CompareTo(
                        GetValueForSorting(owned[a], stat));
                }

                if (cmp == 0) cmp = b.CompareTo(a);
                return ascending ? -cmp : cmp;
            });

            int pages = Math.Max(1, (filteredIndices.Count + PageSize - 1) / PageSize);
            pageIndex = Mathf.Clamp(pageIndex, 0, pages - 1);
            int anchorIndex = preserveAnchor ? ResolveListAnchor(anchor, owned) : -1;
            if (anchorIndex >= 0) pageIndex = anchorIndex / PageSize;
            // If the captured monster was excluded by the active filters (or
            // auto-sold), the visible page has not changed. Keep existing
            // row bindings and scroll inertia exactly as they are.
            if (passiveAcquisition && CurrentPageUnchanged(owned))
            {
                RefreshCount(filteredIndices.Count);
                RefreshPageControls();
                RefreshBulkSaleButton();
                return;
            }
            RenderPage(anchorIndex >= 0 ? anchorIndex % PageSize : -1, anchor.Offset,
                settleLayout: passiveAcquisition);
        }

        private bool CurrentPageUnchanged(IReadOnlyList<OwnedMonsterRecord> owned)
        {
            int start = pageIndex * PageSize;
            int visible = Mathf.Min(PageSize, Mathf.Max(0, filteredIndices.Count - start));
            if (entries.Count < visible) return false;
            for (int i = 0; i < entries.Count; i++)
            {
                var row = entries[i];
                bool active = row != null && row.gameObject.activeSelf;
                if (active != (i < visible)) return false;
                if (active && row.Record?.uniqueId != owned[filteredIndices[start + i]]?.uniqueId)
                    return false;
            }
            return true;
        }

        internal static int[] GetStageSortKeys(IReadOnlyList<OwnedMonsterRecord> owned,
            List<int> indices, MonsterCatalogSO catalog)
        {
            var stages = new int[owned.Count];
            if (catalog != null)
                foreach (int index in indices)
                    stages[index] = GetSortStage(catalog.GetMonster(owned[index].monsterId));
            return stages;
        }

        private static int GetSortStage(MonsterSO species) =>
            species != null && !species.specialBreedingOnly &&
            CollectionRewards.Matches(species, CollectionGroup.Normal)
                ? Mathf.Max(1, species.appearanceStage) : 0;

        internal static int CompareStage(int stageA, int stageB, int indexA, int indexB,
            bool ascending)
        {
            if ((stageA == 0) != (stageB == 0))
                return stageA == 0 ? 1 : -1;

            int comparison = stageB.CompareTo(stageA);
            if (comparison == 0)
                comparison = indexB.CompareTo(indexA);
            return ascending ? -comparison : comparison;
        }

        private double GetValueForSorting(
            OwnedMonsterRecord record, InventoryStat stat)
        {
            if (showIndividualValues &&
                InventoryStatFilter.SupportsIndividualValues(stat))
                return InventoryStatFilter.GetIndividualValue(
                    record != null ? record.individualValues : null, stat);

            return InventoryStatFilter.GetValue(GetCachedStats(record), stat);
        }

        private CharacterStats GetCachedStats(OwnedMonsterRecord record)
        {
            if (record == null) return null;
            string key = record.uniqueId ?? string.Empty;
            if (!statCache.TryGetValue(key, out CharacterStats stats))
            {
                stats = CalculateStats(record);
                statCache[key] = stats;
            }
            return stats;
        }

        private void RenderPage(int anchorRow = -1, float anchorOffset = 0f, bool settleLayout = false)
        {
            if (monsterManager == null || entryPrefab == null || contentRoot == null)
                return;
            IReadOnlyList<OwnedMonsterRecord> owned = monsterManager.OwnedMonsters;
            int start = pageIndex * PageSize;
            int visible = Mathf.Min(PageSize, Mathf.Max(0,
                filteredIndices.Count - start));

            // No more than 30 instantiated entry prefabs, even with 5000
            // owned monsters. Rebind these existing views every page.
            while (entries.Count < visible)
            {
                OwnedMonsterEntryUI entry = Instantiate(entryPrefab, contentRoot);
                entry.EnableReadableInventoryLayout();
                entry.SetSelectionHandler(SelectOrOpenDetail);
                entry.SetIconSelectionHandler(SelectOrOpenDetail);
                entry.SetHoldHandler(ToggleFarmRegistration);
                entries.Add(entry);
            }

            for (int i = 0; i < entries.Count; i++)
            {
                OwnedMonsterEntryUI entry = entries[i];
                if (entry == null) continue;
                bool show = i < visible;
                if (entry.gameObject.activeSelf != show)
                    entry.gameObject.SetActive(show);
                if (!show) continue;

                OwnedMonsterRecord record = owned[filteredIndices[start + i]];
                entry.name = "OwnedMonster_" + record.uniqueId;
                entry.Bind(record, catalog, showIndividualValues,
                    monsterManager.PartyMonsterUniqueIds,
                    showIndividualValues ? null : GetCachedStats(record),
                    favoriteSprite, lockSprite,
                     sortDropdown != null ? sortDropdown.value : 0);
                entry.RefreshFarmMark(farmSprite);
                entry.SetHoldHandler(bulkSelecting ? (Action<OwnedMonsterRecord>)null : ToggleFarmRegistration);
                entry.ShowBulkSelection(bulkSelecting, bulkSelected.Contains(record.uniqueId));
            }

            RefreshCount(filteredIndices.Count);
            RefreshPageControls();
            RefreshBulkSaleButton();
            // Resolve the newly bound row sizes before restoring the anchor
            // so ScrollRect's next update cannot clamp against stale bounds.
            if (settleLayout) LayoutRebuilder.ForceRebuildLayoutImmediate(contentRoot);
            RestoreListScroll(anchorRow, anchorOffset);
        }

        // Preserve the first visible logical row, not merely a normalized
        // percentage (which changes as text wraps or records are sold).
        private ListAnchor CaptureListAnchor()
        {
            if (contentRoot == null) return default;
            var group = contentRoot.GetComponent<VerticalLayoutGroup>();
            float top = group != null ? group.padding.top : 0f;
            float spacing = group != null ? group.spacing : 0f;
            float scrollY = Mathf.Max(0f, contentRoot.anchoredPosition.y);
            ListAnchor result = default;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry == null || !entry.gameObject.activeSelf || entry.Record == null) break;
                result = new ListAnchor { Id = entry.Record.uniqueId, Row = i, Offset = scrollY - top };
                if (scrollY < top + entry.ReadableHeight + spacing) return result;
                top += entry.ReadableHeight + spacing;
            }
            return result;
        }

        private int ResolveListAnchor(ListAnchor anchor, IReadOnlyList<OwnedMonsterRecord> owned)
        {
            if (!anchor.Valid) return -1;
            int rank = FindFilteredRank(anchor.Id, owned);
            if (rank >= 0) return rank;
            // If that row disappeared (sale/filter), look for its nearest old
            // neighbor before the pool is rebound. Never use stale owned indices.
            for (int d = 1; d < entries.Count; d++)
            {
                int next = anchor.Row + d, previous = anchor.Row - d;
                if (next < entries.Count && entries[next] != null && entries[next].gameObject.activeSelf)
                {
                    rank = FindFilteredRank(entries[next].Record?.uniqueId, owned);
                    if (rank >= 0) return rank;
                }
                if (previous >= 0 && entries[previous] != null && entries[previous].gameObject.activeSelf)
                {
                    rank = FindFilteredRank(entries[previous].Record?.uniqueId, owned);
                    if (rank >= 0) return rank;
                }
            }
            return -1;
        }

        private int FindFilteredRank(string id, IReadOnlyList<OwnedMonsterRecord> owned)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < filteredIndices.Count; i++)
                if (owned[filteredIndices[i]]?.uniqueId == id) return i;
            return -1;
        }

        private void RestoreListScroll(int row, float offset)
        {
            if (contentRoot == null) return;
            var scroll = contentRoot.GetComponentInParent<ScrollRect>();
            if (scroll == null) return;
            var group = contentRoot.GetComponent<VerticalLayoutGroup>();
            float top = group != null ? group.padding.top : 0f;
            float spacing = group != null ? group.spacing : 0f;
            float desired = 0f;
            int count = 0;
            foreach (var entry in entries)
            {
                if (entry == null || !entry.gameObject.activeSelf) break;
                if (count == row) desired = top + Mathf.Clamp(offset, -top, entry.ReadableHeight + spacing);
                top += entry.ReadableHeight + spacing;
                count++;
            }
            float total = top + (group != null ? group.padding.bottom : 0f) - (count > 0 ? spacing : 0f);
            float viewport = scroll.viewport != null ? scroll.viewport.rect.height : ((RectTransform)scroll.transform).rect.height;
            scroll.StopMovement();
            Vector2 position = contentRoot.anchoredPosition;
            position.y = Mathf.Clamp(desired, 0f, Mathf.Max(0f, total - viewport));
            contentRoot.anchoredPosition = position;
        }

        private void HidePooledEntries()
        {
            foreach (OwnedMonsterEntryUI entry in entries)
                if (entry != null)
                    entry.gameObject.SetActive(false);
        }

        public void RefreshAll()
        {
            ListAnchor anchor = CaptureListAnchor();
            bool heightChanged = false;
            CacheReferences();
            if (monsterManager == null) return;
            foreach (OwnedMonsterEntryUI entry in entries)
            {
                if (entry == null || !entry.gameObject.activeSelf ||
                    entry.Record == null) continue;
                float oldHeight = entry.ReadableHeight;
                entry.Bind(entry.Record, catalog, showIndividualValues,
                    monsterManager.PartyMonsterUniqueIds,
                    showIndividualValues ? null : GetCachedStats(entry.Record),
                    favoriteSprite, lockSprite,
                     sortDropdown != null ? sortDropdown.value : 0);
                heightChanged |= Mathf.Abs(entry.ReadableHeight - oldHeight) > .5f;
            }
            RefreshCount(filteredIndices.Count);
            RefreshGoldText();
            RefreshBulkSaleButton();
            if (anchor.Valid && heightChanged) RestoreListScroll(anchor.Row, anchor.Offset);
        }

        public void NextPage()
        {
            if ((pageIndex + 1) * PageSize >= filteredIndices.Count) return;
            pageIndex++;
            RenderPage();
        }

        public void PreviousPage()
        {
            if (pageIndex <= 0) return;
            pageIndex--;
            RenderPage();
        }

        private void RequestFirstPage()
        {
            pageIndex = 0;
            Rebuild(false);
        }

        private void HandlePanelOpened()
        {
            CacheReferences();
            Subscribe();

            if (lockPlayerMovementWhileOpen &&
                player != null)
            {
                player.SetCombatMovementLocked(true);
            }

            if (disableJoystickWhileOpen &&
                joystick != null)
            {
                joystick.SetInteractionEnabled(false);
            }

            // Combat can progress while the list is closed.
            statCache.Clear();
            farmStatusMessage = null;
            RefreshFarmHint();
            LayoutInventoryChrome();
            Rebuild(false);
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.MonsterInventory,
                panelRoot != null ? panelRoot.transform : transform);
        }

        private void HandlePanelClosed()
        {
            acquisitionPending = false;
            bulkSelecting = false;
            bulkSelected.Clear();
            quickControls?.Close();
            perfectIvPicker?.Hide();
            numericPicker?.Hide();
            quickControls?.RefreshBulk(false, 0, "体");
            if (bulkPanel != null) bulkPanel.Close();
            if (detailPanel != null)
                detailPanel.Hide();

            if (lockPlayerMovementWhileOpen &&
                player != null)
            {
                player.SetCombatMovementLocked(false);
            }

            if (disableJoystickWhileOpen &&
                joystick != null)
            {
                joystick.SetInteractionEnabled(true);
            }

            Unsubscribe();
        }

        private void CacheReferences()
        {
            if (monsterManager == null)
            {
                monsterManager =
                    FindFirstObjectByType<MonsterManager>();
            }

            if (catalog == null)
                catalog = MonsterCatalogSO.Load();

            if (player == null)
            {
                player =
                    FindFirstObjectByType<PlayerController>();
            }

            if (joystick == null)
            {
                joystick =
                    FindFirstObjectByType<FloatingJoystick>();
            }
            if (equipmentManager == null)
                equipmentManager = FindFirstObjectByType<EquipmentManager>();
            if (gameManager == null)
                gameManager = FindFirstObjectByType<GameManager>();
        }

        private void Subscribe()
        {
            if (subscribed)
                return;

            if (monsterManager == null)
                return;

            if (equipmentManager == null)
                equipmentManager = FindFirstObjectByType<EquipmentManager>();
            if (equipmentManager != null)
                equipmentManager.EquipmentChanged += HandleEquipmentChanged;

            monsterManager.MonsterObtained +=
                HandleMonsterObtained;
            monsterManager.MonsterRenamed += HandleMonsterExperienceChanged;
            monsterManager.MonsterProtectionChanged += HandleProtectionChanged;
            monsterManager.FarmChanged += RefreshFarmMarks;
            monsterManager.MonsterSold += HandleMonsterSold;
            monsterManager.MonstersBulkSold += HandleMonstersBulkSold;
            if (gameManager != null)
            {
                gameManager.GoldChanged -= HandleGoldChanged;
                gameManager.GoldChanged += HandleGoldChanged;
            }
            monsterManager.MonsterExperienceChanged +=
                HandleMonsterExperienceChanged;
            monsterManager.MonsterLeveledUp += HandleMonsterLevelChanged;
            monsterManager.MonsterIntimacyLeveledUp += HandleMonsterLevelChanged;
            monsterManager.PartyChanged += HandlePartyChanged;

            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed ||
                monsterManager == null)
            {
                return;
            }

            if (equipmentManager != null)
                equipmentManager.EquipmentChanged -= HandleEquipmentChanged;

            monsterManager.MonsterObtained -=
                HandleMonsterObtained;
            monsterManager.MonsterRenamed -= HandleMonsterExperienceChanged;
            monsterManager.MonsterProtectionChanged -= HandleProtectionChanged;
            monsterManager.FarmChanged -= RefreshFarmMarks;
            monsterManager.MonsterSold -= HandleMonsterSold;
            monsterManager.MonstersBulkSold -= HandleMonstersBulkSold;
            if (gameManager != null)
                gameManager.GoldChanged -= HandleGoldChanged;
            monsterManager.MonsterExperienceChanged -=
                HandleMonsterExperienceChanged;
            monsterManager.MonsterLeveledUp -= HandleMonsterLevelChanged;
            monsterManager.MonsterIntimacyLeveledUp -= HandleMonsterLevelChanged;
            monsterManager.PartyChanged -= HandlePartyChanged;

            subscribed = false;
        }

        private void ToggleFarmRegistration(OwnedMonsterRecord record)
        {
            if (record == null || monsterManager == null ||
                monsterManager.FindOwnedMonster(record.uniqueId) != record)
                return;

            bool register = record.farmStartLevel <= 0;
            int farmNumber = (register ? monsterManager.ActiveFarmIndex : record.farmPresetIndex) + 1;
            string message;
            if (monsterManager.SetFarmRegistration(record.uniqueId, register))
            {
                FindFirstObjectByType<SaveManager>()?.SaveGame();
                message = register
                    ? $"ファーム{farmNumber}に送りました（{monsterManager.FarmMonsters.Count} / {MonsterManager.MaxFarmSize}）"
                    : $"ファーム{farmNumber}から解除しました";
            }
            else
                message = "ファームは満員です";

            farmStatusMessage = message;
            RefreshFarmHint();
        }

        // Notebook borrows this exact view while this inventory stays closed.
        internal OwnedMonsterDetailUI ResolveDetailPanel()
        {
            if (detailPanel == null)
                detailPanel = GetComponentInChildren<OwnedMonsterDetailUI>(true);
            return detailPanel;
        }

        public void OpenDetail(OwnedMonsterRecord record)
        {
            if (record == null)
                return;

            CacheReferences();

            if (ResolveDetailPanel() == null)
            {
                Debug.LogWarning(
                    "[OwnedMonsterListUI] 詳細パネルが未接続です。" +
                    "『MixMaster/UI/仲間詳細Prefabを作成・一覧に接続』を実行してください。",
                    this);
                return;
            }

            detailPanel.Show(record, catalog, showIndividualValues);
        }

        private void HandleDisplayModeChanged(
            bool showIvs)
        {
            showIndividualValues = showIvs;

            for (int i = 0; i < entries.Count; i++)
            {
                OwnedMonsterEntryUI entry =
                    entries[i];

                if (entry != null)
                {
                    entry.SetDisplayMode(
                        showIndividualValues);
                }
            }

            RefreshDisplayModeText();

            // Re-evaluate rankings and thresholds for the new display mode.
            pageIndex = 0;
            Rebuild(false);
        }

        private void RefreshDisplayModeText()
        {
            if (displayModeText == null)
                return;

            displayModeText.text =
                showIndividualValues
                    ? "表示: 個体値"
                    : "表示: ステータス";
        }

        private void HandleMonsterObtained(
            OwnedMonsterRecord record)
        {
            // A capture while a finger is dragging should never rebind the
            // touched row or reset ScrollRect's drag baseline. The manager
            // appends captures, so existing filtered indices remain valid.
            if (scrollDrag != null && scrollDrag.IsDragging)
            {
                acquisitionPending = true;
                return;
            }
            Rebuild(true, passiveAcquisition: true);
        }

        private void RefreshFarmMarks()
        {
            foreach (OwnedMonsterEntryUI entry in entries)
                if (entry != null && entry.gameObject.activeSelf)
                    entry.RefreshFarmMark(farmSprite);
        }

        private void HandleProtectionChanged(OwnedMonsterRecord record)
        {
            Rebuild();
        }

        private void HandleMonsterSold(string uniqueId)
        {
            statCache.Remove(uniqueId);
            if (detailPanel != null && detailPanel.SelectedRecord != null &&
                detailPanel.SelectedRecord.uniqueId == uniqueId)
                detailPanel.Hide();
            // Auto-sale also reports a sale for a monster never displayed.
            Rebuild(true, passiveAcquisition: true);
        }

        private void HandleMonstersBulkSold()
        {
            statCache.Clear();
            if (detailPanel != null && detailPanel.SelectedRecord != null &&
                monsterManager.FindOwnedMonster(
                    detailPanel.SelectedRecord.uniqueId) == null)
                detailPanel.Hide();
            Rebuild();
        }

        private void HandleGoldChanged(long amount)
        {
            RefreshGoldText();
        }

        private void HandleEquipmentChanged()
        {
            statCache.Clear();
            Rebuild();
        }

        private void HandlePartyChanged()
        {
            statCache.Clear();
            // Actual stats can depend on field-party bonuses.
            if (numericCondition.Active || (sortDropdown != null && sortDropdown.value != 0) ||
                (statFilterDropdown != null && statFilterDropdown.value > 0 &&
                 statFilterDropdown.value < InventoryStatFilter.Labels.Length))
                Rebuild();
            else RefreshAll();
        }

        private void HandleMonsterLevelChanged(OwnedMonsterRecord record)
        {
            if (record != null) statCache.Remove(record.uniqueId);
            int filter = statFilterDropdown != null ? statFilterDropdown.value : 0;
            if ((sortDropdown != null && sortDropdown.value != 0) ||
                (filter > 0 && filter < InventoryStatFilter.Labels.Length) ||
                filter == MonsterFilterOptions.Length - 2 ||
                filter == MonsterFilterOptions.Length - 1 || numericCondition.Active)
                Rebuild(true, passiveAcquisition: true);
            HandleMonsterExperienceChanged(record);
        }

        private void HandleMonsterExperienceChanged(OwnedMonsterRecord record)
        {
            if (record == null)
                return;

            // Only the affected entry needs recalculation; avoid rebuilding
            // a large monster collection on every battle EXP gain.
            for (int i = 0; i < entries.Count; i++)
            {
                OwnedMonsterEntryUI entry = entries[i];
                if (entry == null || !entry.gameObject.activeSelf || entry.Record == null ||
                    entry.Record.uniqueId != record.uniqueId)
                    continue;

                ListAnchor anchor = CaptureListAnchor();
                float oldHeight = entry.ReadableHeight;
                entry.Bind(record, catalog, showIndividualValues,
                    monsterManager.PartyMonsterUniqueIds,
                    showIndividualValues ? null : GetCachedStats(record),
                    favoriteSprite, lockSprite,
                     sortDropdown != null ? sortDropdown.value : 0);
                if (anchor.Valid && Mathf.Abs(entry.ReadableHeight - oldHeight) > .5f)
                    RestoreListScroll(anchor.Row, anchor.Offset);
                break;
            }
        }

        private void RefreshCount(int displayed = -1)
        {
            int count =
                monsterManager != null
                    ? monsterManager.OwnedMonsters.Count
                    : 0;

            if (countText != null)
            {
                countText.text = displayed >= 0
                    ? "仲間 " + displayed.ToString("N0") + " / " +
                      count.ToString("N0") + "体"
                    : "仲間 " + count.ToString("N0") + "体";
            }

            bool empty = displayed >= 0 ? displayed == 0 : count <= 0;
            string message = empty ? (count == 0
                ? "まだ仲間がいません" : "条件に一致する仲間がいません") : null;
            if (emptyListMessage != message)
            {
                emptyListMessage = message;
                // Don't resurrect an old farm notification when a filter becomes empty.
                if (empty) farmStatusMessage = null;
                RefreshFarmHint();
            }

            // Legacy prefab's empty-state panel is anchored over the now-pinned
            // party. Use the measured hint row instead.
            if (emptyState != null && emptyState != (farmHoldHint != null ? farmHoldHint.gameObject : null))
            {
                emptyState.SetActive(farmHoldHint == null && empty);
                if (farmHoldHint == null && empty)
                {
                    TMP_Text label = emptyState.GetComponentInChildren<TMP_Text>(true);
                    if (label != null) label.text = message;
                }
            }
        }

        private void RefreshFarmHint()
        {
            if (farmHoldHint == null) return;
            string status = emptyListMessage ?? farmStatusMessage;
            string caption = bulkSelecting ? (emptyListMessage ?? string.Empty) :
                FarmHoldHintText + (string.IsNullOrEmpty(status) ? "" : "　｜　" + status);
            if (farmHoldHint.text != caption)
            {
                farmHoldHint.text = caption;
                chromeDirty = true;
            }
        }

        private void ClearEntries()
        {
            HidePooledEntries();
        }

        private CharacterStats CalculateStats(OwnedMonsterRecord record)
        {
            MonsterSO monster = catalog != null
                ? catalog.GetMonster(record.monsterId) : null;
            TitleSO title = catalog != null
                ? catalog.GetTitle(record.titleId) : null;
            return StatCalculator.CalculateOwnedMonsterStats(
                monster, record, title,
                equipmentManager != null ? equipmentManager.GetEquippedModifiers(
                    record.equippedItemUniqueIds) : null,
                isFieldParty: monsterManager != null && monsterManager.PartyMonsterUniqueIds.Contains(record.uniqueId));
        }

        private static string[] CreateSortOptions()
        {
            var choices = new List<string> { "入手順", "レベル" };
            for (int i = 1; i < InventoryStatFilter.Labels.Length; i++)
                choices.Add(InventoryStatFilter.Labels[i]);
            choices.Add("お気に入り優先");
            choices.Add("ロック優先");
            choices.Add("Stage");
            return choices.ToArray();
        }

        internal static void EnsureSortOptions(TMP_Dropdown dropdown)
        {
            if (dropdown == null || (dropdown.options.Count == SortOptions.Length &&
                dropdown.options[StageSortIndex].text == SortOptions[StageSortIndex])) return;

            int selected = dropdown.value;
            dropdown.ClearOptions();
            dropdown.AddOptions(new List<string>(SortOptions));
            dropdown.SetValueWithoutNotify(Mathf.Clamp(selected, 0, SortOptions.Length - 1));
        }

        private void EnsureSortingControls()
        {
            // Dropdowns are authored into the panel prefab by the Editor
            // baker. Never instantiate a TMP_Dropdown during gameplay.
            Transform controls = SafeAreaLayout.ContentRoot(transform).Find("InventoryFilters");
            if (controls == null)
            {
                Debug.LogError(
                    "[OwnedMonsterListUI] InventoryFiltersがPrefabにありません。" +
                    " MixMaster/UI/インベントリフィルターをPrefabに反映 を実行してください。",
                    this);
                return;
            }

            filterPanel = controls as RectTransform;
            sortDropdown = controls.Find("SortDropdown")?.GetComponent<TMP_Dropdown>();
            statFilterDropdown =
                controls.Find("StatFilter")?.GetComponent<TMP_Dropdown>();
            thresholdDropdown =
                controls.Find("ThresholdFilter")?.GetComponent<TMP_Dropdown>();
            sortDirectionButton =
                controls.Find("SortDirection")?.GetComponent<Button>();
            bulkSellButton =
                controls.Find("SellFilteredMonsters")?.GetComponent<Button>();
            autoSellSettingsButton =
                controls.Find("AutoSellMonsters")?.GetComponent<Button>();
            if (sortDropdown == null || statFilterDropdown == null ||
                thresholdDropdown == null || sortDirectionButton == null ||
                bulkSellButton == null || autoSellSettingsButton == null)
            {
                Debug.LogError(
                    "[OwnedMonsterListUI] Prefabのフィルター項目が不足しています。" +
                    " UnityのPrefab更新メニューを実行してください。", this);
                return;
            }

            directionText = sortDirectionButton.GetComponentInChildren<TMP_Text>();
            farmHoldHint = controls.Find("FarmHoldHint")?.GetComponent<TMP_Text>();
            if (farmHoldHint == null)
            {
                farmHoldHint = InventoryUiFactory.Text(controls, "FarmHoldHint",
                    FarmHoldHintText, new Vector2(32f, -155f), new Vector2(850f, 26f), 19f);
                if (countText != null) farmHoldHint.font = countText.font;
            }
            if (farmHoldHint != null) farmHoldHint.text = FarmHoldHintText;
            EnsureSortOptions(sortDropdown);
            // Keep the shared breeding selector's indices stable; the total
            // IV sort is added only to this inventory.
            sortDropdown.options.Add(new TMP_Dropdown.OptionData("個体値合計"));
            sortDropdown.RefreshShownValue();
            if (thresholdDropdown.options.Count != ThresholdOptions.Length)
            {
                int selected = thresholdDropdown.value;
                thresholdDropdown.ClearOptions();
                thresholdDropdown.AddOptions(new List<string>(ThresholdOptions));
                thresholdDropdown.SetValueWithoutNotify(Mathf.Clamp(selected, 0, ThresholdOptions.Length - 1));
            }
            RefreshRankLabels();
            if (thresholdDropdown.template != null &&
                thresholdDropdown.template.TryGetComponent(out ScrollRect thresholdScroll))
                thresholdScroll.vertical = true;
            if (statFilterDropdown.options.Count !=
                MonsterFilterOptions.Length)
            {
                // Existing scene overrides from old versions retain their
                // serialized dropdown; only correct its option labels.
                int selected = statFilterDropdown.value;
                statFilterDropdown.ClearOptions();
                statFilterDropdown.AddOptions(new List<string>(
                    MonsterFilterOptions));
                statFilterDropdown.SetValueWithoutNotify(
                    Mathf.Clamp(selected, 0,
                        statFilterDropdown.options.Count - 1));
            }

            sortDropdown.onValueChanged.AddListener(_ => RequestFirstPage());
            statFilterDropdown.onValueChanged.AddListener(_ =>
            {
                thresholdDropdown.interactable = statFilterDropdown.value > 0 &&
                    statFilterDropdown.value < InventoryStatFilter.Labels.Length;
                RequestFirstPage();
            });
            thresholdDropdown.onValueChanged.AddListener(_ => RequestFirstPage());
            bulkSellButton.onClick.AddListener(BeginBulkSelection);
            bulkSellButton.GetComponentInChildren<TMP_Text>().text = "まとめ操作";
            autoSellSettingsButton.onClick.AddListener(() =>
                autoSellDialog?.OpenMonsters());
            sortDirectionButton.onClick.AddListener(() =>
            {
                ascending = !ascending;
                if (directionText != null)
                    directionText.text = ascending ? "昇順" : "降順";
                RequestFirstPage();
            });
            thresholdDropdown.interactable = statFilterDropdown.value > 0 &&
                statFilterDropdown.value < InventoryStatFilter.Labels.Length;
        }

        private void EnsureBulkSaleDialog()
        {
            if (bulkSaleDialog == null)
                bulkSaleDialog = InventoryBulkSaleDialog.Ensure(SafeAreaLayout.ContentRoot(transform));
        }

        private void GetEligibleFilteredMonsters(List<string> destination,
            out long totalGold)
        {
            destination.Clear();
            totalGold = 0L;
            if (monsterManager == null) return;
            IReadOnlyList<OwnedMonsterRecord> owned = monsterManager.OwnedMonsters;
            foreach (int index in filteredIndices)
            {
                if (index < 0 || index >= owned.Count) continue;
                OwnedMonsterRecord record = owned[index];
                if (monsterManager.IsProtectedFromConsumption(record))
                    continue;

                destination.Add(record.uniqueId);
                totalGold = LongMath.SaturatingAdd(
                    totalGold, monsterManager.GetMonsterSaleGold(record));
            }
        }

        private void RefreshBulkSaleButton()
        {
            if (bulkSellButton == null || monsterManager == null)
                return;

            bulkSelected.RemoveWhere(id => monsterManager.FindOwnedMonster(id) == null);
            bulkSellButton.interactable = monsterManager.OwnedMonsters.Count > 0 || bulkSelecting;
            var label = bulkSellButton.GetComponentInChildren<TMP_Text>();
            const string caption = "まとめ操作";
            if (label != null && label.text != caption) { label.text = caption; chromeDirty = true; }
            if (quickControls != null)
            {
                bool visible = !bulkSelecting;
                if (bulkSellButton.gameObject.activeSelf != visible)
                {
                    bulkSellButton.gameObject.SetActive(visible);
                    chromeDirty = true;
                }
                quickControls.RefreshBulk(bulkSelecting, bulkSelected.Count, "体");
            }
        }

        private void SelectOrOpenDetail(OwnedMonsterRecord record)
        {
            if (!bulkSelecting) { OpenDetail(record); return; }
            ToggleBulkSelection(record);
        }

        private void ToggleBulkSelection(OwnedMonsterRecord record)
        {
            if (record == null || string.IsNullOrEmpty(record.uniqueId)) return;
            if (!bulkSelected.Add(record.uniqueId)) bulkSelected.Remove(record.uniqueId);
            RefreshBulkMarks();
        }

        private void RefreshBulkMarks()
        {
            bulkSelected.RemoveWhere(id => monsterManager.FindOwnedMonster(id) == null);
            foreach (var entry in entries)
            {
                if (entry == null) continue;
                entry.SetHoldHandler(bulkSelecting ? (Action<OwnedMonsterRecord>)null : ToggleFarmRegistration);
                entry.ShowBulkSelection(bulkSelecting, entry.Record != null && bulkSelected.Contains(entry.Record.uniqueId));
            }
            RefreshBulkSaleButton();
        }

        private void EnsureQuickControls()
        {
            if (filterPanel == null || sortDropdown == null || statFilterDropdown == null ||
                thresholdDropdown == null || sortDirectionButton == null || bulkSellButton == null ||
                autoSellSettingsButton == null) return;
            quickControls = new InventoryQuickControls(SafeAreaLayout.ContentRoot(transform), filterPanel,
                "Monster", new[] { "★お気に入り", MaxIvFilterPicker.Caption(minimumPerfectIv), "ロック" }, ToggleQuickFilter,
                new[] { sortDropdown, statFilterDropdown, thresholdDropdown }, new[] { "SortHint", "FilterHint", "ThresholdHint" },
                sortDirectionButton, ResetFilters, new[] { "売却", "ファーム", "他の操作", "終了" },
                new Action[] { () => { EnsureBulkPanel(); PreviewSelectedSale(); }, OpenFarmBulkMenu, OpenBulkMenu, EndBulkSelection },
                new[] { true, true, false, false });
            numericPicker = new InventoryNumericPicker(SafeAreaLayout.ContentRoot(transform), "Monster", InventoryNumericMetrics.MonsterLabels);
            numericFilterButton = quickControls.AddAdvancedButton("MonsterNumericCondition", "数値条件なし", () =>
                numericPicker.ShowCondition(numericCondition,
                    "レベルや実際のステータス（％系は画面表示と同じ単位）、個体値合計で絞り込みます。個体値表示中でも実ステータスを判定します。",
                    value =>
                    {
                        numericCondition = value;
                        RefreshNumericControls();
                        RequestFirstPage();
                    }));
            rankPercentButton = quickControls.AddAdvancedButton("MonsterRankPercent", "順位割合を変更", () =>
                numericPicker.ShowPercent(customRankPercent, value =>
                {
                    customRankPercent = value;
                    RefreshRankLabels();
                    RefreshNumericControls();
                    RequestFirstPage();
                }));
            RefreshNumericControls();
            perfectIvPicker = new MaxIvFilterPicker(SafeAreaLayout.ContentRoot(transform), "MonsterPerfectIv");
            quickControls.AttachLongPress(1, () =>
                perfectIvPicker.Show(minimumPerfectIv, value =>
                {
                    minimumPerfectIv = value;
                    RefreshQuickChips();
                    chromeDirty = true;
                    if (quickFilters[1]) RequestFirstPage();
                }));
            RefreshQuickChips();
        }

        private void RefreshRankLabels()
        {
            if (thresholdDropdown == null || thresholdDropdown.options.Count < ThresholdOptions.Length) return;
            thresholdDropdown.options[0].text = $"上位{customRankPercent}%";
            thresholdDropdown.options[4].text = $"下位{customRankPercent}%";
            thresholdDropdown.RefreshShownValue();
        }

        private void RefreshNumericControls()
        {
            if (numericFilterButton != null)
                numericFilterButton.GetComponentInChildren<TMP_Text>(true).text =
                    numericCondition.Caption(InventoryNumericMetrics.MonsterLabels) + "（変更）";
            if (rankPercentButton != null)
                rankPercentButton.GetComponentInChildren<TMP_Text>(true).text =
                    $"上位・下位の割合 {customRankPercent}%（変更）";
            quickControls?.RefreshAdvancedLayout();
        }

        private void RefreshQuickChips()
        {
            if (quickControls == null) return;
            quickControls.SetChipCaption(1, MaxIvFilterPicker.Caption(minimumPerfectIv));
            quickControls.RefreshChips(quickFilters,
                (statFilterDropdown != null && statFilterDropdown.value != 0 ? 1 : 0) +
                (numericCondition.Active ? 1 : 0));
        }

        private void ToggleQuickFilter(int index)
        {
            quickFilters[index] = !quickFilters[index];
            chromeDirty = true;
            RequestFirstPage();
        }

        private void ResetFilters()
        {
            Array.Clear(quickFilters, 0, quickFilters.Length);
            numericCondition = default;
            customRankPercent = 25;
            RefreshRankLabels();
            RefreshNumericControls();
            statFilterDropdown.SetValueWithoutNotify(0);
            thresholdDropdown.SetValueWithoutNotify(0);
            thresholdDropdown.interactable = false;
            chromeDirty = true;
            RequestFirstPage();
        }

        private void EnsureBulkPanel()
        {
            if (bulkPanel == null) bulkPanel = ProgressionPanelUI.Create(transform, "MonsterBulkActions");
        }

        private void BeginBulkSelection()
        {
            if (quickControls == null) { OpenBulkMenu(); return; }
            if (monsterManager == null) return;
            ListAnchor anchor = CaptureListAnchor();
            quickControls.Close();
            perfectIvPicker?.Hide();
            bulkSelecting = true;
            RefreshBulkMarks();
            LayoutInventoryChrome();
            if (anchor.Valid) RestoreListScroll(anchor.Row, anchor.Offset);
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.MonsterBulkActions, panelRoot != null ? panelRoot.transform : transform);
        }

        private void EndBulkSelection()
        {
            ListAnchor anchor = CaptureListAnchor();
            bulkSelecting = false;
            bulkSelected.Clear();
            if (bulkPanel != null) bulkPanel.Close();
            RefreshBulkMarks();
            LayoutInventoryChrome();
            if (anchor.Valid) RestoreListScroll(anchor.Row, anchor.Offset);
        }

        private void OpenFarmBulkMenu()
        {
            if (!bulkSelecting || bulkSelected.Count == 0) return;
            EnsureBulkPanel();
            bulkPanel.Show("ファームまとめ操作", new List<ProgressionPanelUI.Item>
            {
                new ProgressionPanelUI.Item($"選択した個体をファーム{monsterManager.ActiveFarmIndex + 1}に送る", () => SetSelectedFarmRegistration(true)),
                new ProgressionPanelUI.Item("選択した個体をファームから解除", () => SetSelectedFarmRegistration(false))
            }, $"選択中 {bulkSelected.Count}体。ファーム{monsterManager.ActiveFarmIndex + 1}：{monsterManager.FarmMonsters.Count}/{MonsterManager.MaxFarmSize}体。",
            null, null, "一覧に戻る", () => bulkPanel.Close());
        }

        private void OpenBulkMenu()
        {
            if (monsterManager == null) return;
            EnsureBulkPanel();
            var rows = new List<ProgressionPanelUI.Item>
            {
                new ProgressionPanelUI.Item("一覧で複数選択する", () =>
                {
                    bulkSelecting = true; bulkPanel.Close(); RefreshBulkMarks();
                }),
                new ProgressionPanelUI.Item("絞り込み結果をすべて選択", () =>
                {
                    bulkSelecting = true;
                    foreach (int index in filteredIndices)
                        if (index >= 0 && index < monsterManager.OwnedMonsters.Count)
                            bulkSelected.Add(monsterManager.OwnedMonsters[index].uniqueId);
                    bulkPanel.Close(); RefreshBulkMarks();
                }),
                new ProgressionPanelUI.Item($"選択した個体をファーム{monsterManager.ActiveFarmIndex + 1}に送る", () => SetSelectedFarmRegistration(true)),
                new ProgressionPanelUI.Item("選択した個体をファームから解除", () => SetSelectedFarmRegistration(false)),
                new ProgressionPanelUI.Item("選択した個体をロック", () => SetSelectedProtection(true, true)),
                new ProgressionPanelUI.Item("選択した個体のロックを解除", () => SetSelectedProtection(true, false)),
                new ProgressionPanelUI.Item("選択した個体をお気に入り登録", () => SetSelectedProtection(false, true)),
                new ProgressionPanelUI.Item("選択した個体のお気に入りを解除", () => SetSelectedProtection(false, false)),
                new ProgressionPanelUI.Item("選択した個体を売却・継承スキルを確認", PreviewSelectedSale),
                new ProgressionPanelUI.Item("フィルター結果を一括売却", ConfirmFilteredMonsterSale)
            };
            bulkPanel.Show("モンスターのまとめ操作", rows,
                $"選択中 {bulkSelected.Count}体。ファーム{monsterManager.ActiveFarmIndex + 1}：{monsterManager.FarmMonsters.Count}/{MonsterManager.MaxFarmSize}体。\nページや絞り込みを変えても選択は保持します。",
                "選択を解除・終了", EndBulkSelection);
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.MonsterBulkActions, bulkPanel.transform);
        }

        private void SetSelectedFarmRegistration(bool register)
        {
            if (monsterManager == null) return;

            // Inventory order is stable even if the player selected across pages
            // or changed the sort/filter. Do not evict or move existing members.
            var ids = new List<string>();
            int unchanged = 0;
            foreach (var record in monsterManager.OwnedMonsters)
            {
                if (record == null || !bulkSelected.Contains(record.uniqueId)) continue;
                if (register == (record.farmStartLevel > 0)) unchanged++;
                else ids.Add(record.uniqueId);
            }

            int farmNumber = monsterManager.ActiveFarmIndex + 1;
            int changed = monsterManager.SetFarmRegistrationBatch(ids, register);
            bool saved = changed == 0 || FindFirstObjectByType<SaveManager>()?.SaveGame() == true;
            Rebuild();

            string message = register
                ? $"ファーム{farmNumber}に {changed}体送りました。\n登録数 {monsterManager.FarmMonsters.Count} / {MonsterManager.MaxFarmSize}体"
                : $"ファームから {changed}体解除しました。";
            if (unchanged > 0)
                message += register ? $"\n登録済み：{unchanged}体（変更なし）" : $"\n未登録：{unchanged}体（変更なし）";
            if (register && ids.Count > changed)
                message += $"\n空き枠不足：{ids.Count - changed}体（未登録のまま）";
            if (ids.Count == 0 && unchanged == 0)
                message = "モンスターを選択してください。";
            if (!saved)
                message += "\nセーブに失敗しました。保存状況を確認してください。";
            farmStatusMessage = register ? $"{changed}体登録" : $"{changed}体解除";
            RefreshFarmHint();
            bulkPanel.ShowText("ファームまとめ操作の結果", message, "操作へ戻る", OpenBulkMenu);
        }

        private void SetSelectedProtection(bool locked, bool value)
        {
            var ids = new List<string>(bulkSelected);
            // This view rebuilds on protection changes. Rebuild once after the transaction.
            monsterManager.MonsterProtectionChanged -= HandleProtectionChanged;
            try
            {
                foreach (string id in ids)
                    if (locked) monsterManager.SetLocked(id, value);
                    else monsterManager.SetFavorite(id, value);
            }
            finally
            {
                if (subscribed) monsterManager.MonsterProtectionChanged += HandleProtectionChanged;
            }
            FindFirstObjectByType<SaveManager>()?.SaveGame();
            bulkPanel.Close();
            Rebuild();
        }

        private void PreviewSelectedSale()
        {
            var ids = new List<string>();
            var rows = new List<ProgressionPanelUI.Item>();
            long gold = 0;
            var skills = SkillProgressionManager.Instance;
            foreach (var record in monsterManager.OwnedMonsters)
            {
                if (!bulkSelected.Contains(record.uniqueId) || monsterManager.IsProtectedFromConsumption(record)) continue;
                ids.Add(record.uniqueId);
                gold = LongMath.SaturatingAdd(gold, monsterManager.GetMonsterSaleGold(record));
                var labels = new List<string>();
                if (skills != null)
                    foreach (var id in skills.InheritanceCandidates(record.uniqueId, null))
                    {
                        var skill = skills.Catalog?.Get(id);
                        if (skill != null) labels.Add(skill.displayName);
                    }
                var species = catalog.GetMonster(record.monsterId);
                rows.Add(new ProgressionPanelUI.Item(
                    MonsterNameBadge.Format(record, species != null ? species.displayName : record.monsterId) + $" Lv.{record.level}\n" +
                    "継承候補　" + (labels.Count > 0 ? string.Join("・", labels) : "なし"),
                    () => OpenDetail(record), richText: true));
            }
            bulkPanel.Show("売却する個体を確認", rows,
                $"売却可能 {ids.Count}体　合計 {gold:N0} G。編成中・ロック・お気に入りは除外します。",
                ids.Count > 0 ? "確認して売却" : null, () =>
                {
                    EnsureBulkSaleDialog();
                    bulkSaleDialog.Show($"{ids.Count}体を売却します。\n合計 {gold:N0} G\n設定中のスキルもこの個体とともに失われます。",
                        () =>
                        {
                            int sold = monsterManager.SellMonstersBatch(ids, out long received);
                            bulkSelected.RemoveWhere(id => monsterManager.FindOwnedMonster(id) == null);
                            bool saved = sold == 0 || FindFirstObjectByType<SaveManager>()?.SaveGame() == true;
                            Rebuild();
                            bulkPanel.ShowText("売却結果", $"{sold}体を売却しました。獲得 {received:N0} G\n" +
                                (sold < ids.Count ? "保護状態が変わった個体や所持一覧にない個体は売却対象から外れました。" : "") +
                                (!saved ? "\nセーブに失敗しました。保存状況を確認してください。" : ""));
                        });
                }, "操作へ戻る", OpenBulkMenu);
        }

        private void ConfirmFilteredMonsterSale()
        {
            bulkSelecting = true;
            bulkSelected.Clear();
            var ids = new List<string>();
            GetEligibleFilteredMonsters(ids, out _);
            foreach (string id in ids) bulkSelected.Add(id);
            RefreshBulkMarks();
            PreviewSelectedSale();
        }

#if UNITY_EDITOR
        public void SetPageControls(Button previous, Button next, TMP_Text number, TMP_Text gold)
        {
            previousPageButton = previous;
            nextPageButton = next;
            pageNumberText = number;
            goldText = gold;
        }
#endif

        internal void RequestPartyChromeLayout() => chromeDirty = true;

        private void EnsureDisplayToggleHitArea()
        {
            if (displayModeToggle == null) return;
            Image hit = displayModeToggle.GetComponent<Image>();
            if (hit == null) hit = displayModeToggle.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            hit.raycastTarget = true;
            if (displayModeToggle.targetGraphic != null &&
                displayModeToggle.targetGraphic.transform != displayModeToggle.transform)
            {
                RectTransform visual = displayModeToggle.targetGraphic.rectTransform;
                visual.anchorMin = visual.anchorMax = visual.pivot = new Vector2(.5f, .5f);
                visual.anchoredPosition = Vector2.zero;
                visual.sizeDelta = new Vector2(78f, 78f);
            }
        }

        private void LateUpdate()
        {
            if (panelRoot == null || !panelRoot.activeInHierarchy) return;
            if (acquisitionPending && (scrollDrag == null || !scrollDrag.IsDragging))
                Rebuild(true, passiveAcquisition: true);
            var root = SafeAreaLayout.ContentRoot(transform) as RectTransform;
            float w = MonsterInventoryLayout.Width(root);
            if (chromeDirty || Mathf.Abs(w - chromeWidth) > .5f)
            {
                ListAnchor anchor = CaptureListAnchor();
                var scroll = contentRoot != null ? contentRoot.GetComponentInParent<ScrollRect>(true) : null;
                var rect = scroll != null ? scroll.transform as RectTransform : null;
                Vector2 oldMin = rect != null ? rect.offsetMin : Vector2.zero;
                Vector2 oldMax = rect != null ? rect.offsetMax : Vector2.zero;
                Vector2 oldSize = rect != null ? rect.rect.size : Vector2.zero;
                bool widthChanged = Mathf.Abs(w - chromeWidth) > .5f;
                LayoutInventoryChrome();
                // Count/page labels often change on capture without altering
                // the viewport. Do not stop an otherwise unaffected scroll.
                if (anchor.Valid && (widthChanged || rect != null &&
                    (rect.offsetMin != oldMin || rect.offsetMax != oldMax || rect.rect.size != oldSize)))
                    RestoreListScroll(anchor.Row, anchor.Offset);
            }
        }

        private void LayoutInventoryChrome()
        {
            var root = SafeAreaLayout.ContentRoot(transform) as RectTransform;
            if (root == null || filterPanel == null) return;
            float width = MonsterInventoryLayout.Width(root);
            chromeWidth = width;
            chromeDirty = false;
            const float pad = 22f, gap = 10f, closeWidth = 176f, directionWidth = 172f;
            float inner = width - pad * 2f, y = pad;
            float countH = MonsterInventoryLayout.Text(countText, pad, y, inner - closeWidth - gap, 36f);
            float closeH = MonsterInventoryLayout.Button(closeButton, width - pad - closeWidth, y, closeWidth);
            y += Mathf.Max(countH, closeH) + gap;
            const float modeToggleWidth = 128f, modeToggleHeight = 84f;
            float modeH = MonsterInventoryLayout.Text(displayModeText, pad, y, inner - modeToggleWidth - gap, 32f);
            if (displayModeToggle != null)
                MonsterInventoryLayout.Place((RectTransform)displayModeToggle.transform, width - pad - modeToggleWidth, y, modeToggleWidth, modeToggleHeight);
            y += Mathf.Max(modeToggleHeight, modeH) + gap;

            // Keep the existing three party slots above the scrolling list,
            // including the clear-all and touch-to-view member actions.
            if (partyFormationBar == null)
                partyFormationBar = GetComponentInChildren<PartyFormationBarUI>(true);
            if (partyFormationBar != null && partyFormationBar.gameObject.activeSelf)
                y += partyFormationBar.LayoutPinned(root, pad, y, inner) + gap;

            float fy;
            if (quickControls != null)
            {
                fy = quickControls.LayoutToolbar(width, inner, autoSellSettingsButton, bulkSellButton);
                if (farmHoldHint != null)
                {
                    RefreshFarmHint();
                    bool showHint = !bulkSelecting || !string.IsNullOrEmpty(emptyListMessage);
                    farmHoldHint.gameObject.SetActive(showHint);
                    if (showHint)
                        fy += MonsterInventoryLayout.Text(farmHoldHint, 0f, fy, inner, 30f) + gap;
                }
            }
            else
            {
            // Give each filter its own generous column. Long option names can
            // wrap at fixed size rather than being squeezed into tiny controls.
            fy = 0f;
            float half = (inner - gap) * .5f;
            TMP_Text sortHint = filterPanel.Find("SortHint")?.GetComponent<TMP_Text>();
            TMP_Text statHint = filterPanel.Find("FilterHint")?.GetComponent<TMP_Text>();
            TMP_Text thresholdHint = filterPanel.Find("ThresholdHint")?.GetComponent<TMP_Text>();
            fy += MonsterInventoryLayout.Text(sortHint, 0f, fy, inner, 32f);
            float sortH = MonsterInventoryLayout.Dropdown(sortDropdown, 0f, fy, inner - directionWidth - gap);
            float directionH = MonsterInventoryLayout.Button(sortDirectionButton, inner - directionWidth, fy, directionWidth);
            fy += Mathf.Max(sortH, directionH) + gap;
            float h1 = MonsterInventoryLayout.Text(statHint, 0f, fy, half, 32f);
            float h2 = MonsterInventoryLayout.Text(thresholdHint, half + gap, fy, half, 30f);
            fy += Mathf.Max(h1, h2);
            h1 = MonsterInventoryLayout.Dropdown(statFilterDropdown, 0f, fy, half);
            h2 = MonsterInventoryLayout.Dropdown(thresholdDropdown, half + gap, fy, half);
            fy += Mathf.Max(h1, h2) + gap;
            h1 = MonsterInventoryLayout.Button(autoSellSettingsButton, 0f, fy, half);
            h2 = MonsterInventoryLayout.Button(bulkSellButton, half + gap, fy, half);
            fy += Mathf.Max(h1, h2) + gap;
            fy += MonsterInventoryLayout.Text(farmHoldHint, 0f, fy, inner, 30f) + gap;
            }
            MonsterInventoryLayout.Place(filterPanel, pad, y, inner, fy);
            y += fy + 12f;

            float footer = LayoutReadablePageControls(width, pad);
            footer += quickControls?.LayoutFooter(width, footer) ?? 0f;
            var scroll = contentRoot != null ? contentRoot.GetComponentInParent<ScrollRect>(true) : null;
            if (scroll != null && scroll.transform is RectTransform scrollRect)
            {
                MonsterInventoryLayout.Stretch(scrollRect, pad, y, pad, footer + 12f);
                if (scroll.viewport != null && scroll.viewport.parent == scrollRect)
                    MonsterInventoryLayout.Stretch(scroll.viewport, 0f, 0f, 0f, 0f);
            }
        }

        private float LayoutReadablePageControls(float width, float pad)
        {
            if (previousPageButton == null || nextPageButton == null ||
                !(previousPageButton.transform.parent is RectTransform bar) || nextPageButton.transform.parent != bar)
                return 150f;
            float inner = width - pad * 2f;
            float buttonW = Mathf.Min(240f, inner * .25f);
            float prevH = MonsterInventoryLayout.Button(previousPageButton, pad, 8f, buttonW);
            float nextH = MonsterInventoryLayout.Button(nextPageButton, width - pad - buttonW, 8f, buttonW);
            float middleW = Mathf.Max(100f, inner - buttonW * 2f - 24f);
            MonsterInventoryLayout.Style(pageNumberText, 32f, TextAlignmentOptions.Center);
            float numberH = MonsterInventoryLayout.Measure(pageNumberText, middleW, 62f);
            float firstH = Mathf.Max(numberH, Mathf.Max(prevH, nextH));
            if (pageNumberText != null)
                MonsterInventoryLayout.Place(pageNumberText.rectTransform, pad + buttonW + 12f, 8f, middleW, firstH);
            MonsterInventoryLayout.Style(goldText, 32f, TextAlignmentOptions.Center);
            float goldH = MonsterInventoryLayout.Measure(goldText, inner, 44f);
            if (goldText != null) MonsterInventoryLayout.Place(goldText.rectTransform, pad, firstH + 15f, inner, goldH);
            float total = firstH + goldH + 23f;
            bar.anchorMin = new Vector2(0f, 0f); bar.anchorMax = new Vector2(1f, 0f);
            bar.pivot = new Vector2(.5f, 0f); bar.anchoredPosition = Vector2.zero;
            bar.sizeDelta = new Vector2(0f, total);
            return total;
        }

        private void RefreshPageControls()
        {
            int pages = Math.Max(1,
                (filteredIndices.Count + PageSize - 1) / PageSize);
            if (pageNumberText != null)
            {
                string caption = (pageIndex + 1) + " / " + pages + "  (30体/ページ)";
                if (pageNumberText.text != caption) { pageNumberText.text = caption; chromeDirty = true; }
            }
            if (previousPageButton != null)
                previousPageButton.interactable = pageIndex > 0;
            if (nextPageButton != null)
                nextPageButton.interactable = pageIndex + 1 < pages;
            RefreshGoldText();
        }

        private void RefreshGoldText()
        {
            if (goldText == null) return;
            if (gameManager == null)
                gameManager = FindFirstObjectByType<GameManager>();
            goldText.text = "Gold: " +
                (gameManager != null ? gameManager.Gold.ToString("N0") : "0")
                + " G";
        }

        public void SortBy(int index)
        {
            if (sortDropdown != null)
                sortDropdown.SetValueWithoutNotify(
                    Mathf.Clamp(index, 0, sortDropdown.options.Count - 1));
            RequestFirstPage();
        }

        public void FilterByStat(int index)
        {
            if (statFilterDropdown != null)
                statFilterDropdown.SetValueWithoutNotify(
                    Mathf.Clamp(index, 0,
                        MonsterFilterOptions.Length - 1));
            if (thresholdDropdown != null && statFilterDropdown != null)
                thresholdDropdown.interactable = statFilterDropdown.value > 0 &&
                    statFilterDropdown.value < InventoryStatFilter.Labels.Length;
            RequestFirstPage();
        }

        public void SetPanelRoot(GameObject value) => panelRoot = value;
        public void SetDetailPanel(OwnedMonsterDetailUI value) => detailPanel = value;
        public void SetContentRoot(RectTransform value) => contentRoot = value;
        public void SetEntryPrefab(OwnedMonsterEntryUI value) => entryPrefab = value;
        public void SetCountText(TMP_Text value) => countText = value;
        public void SetEmptyState(GameObject value) => emptyState = value;
        public void SetDisplayModeText(TMP_Text value)
        {
            displayModeText = value;
            RefreshDisplayModeText();
        }

        public void SetDisplayModeToggle(Toggle value)
        {
            if (displayModeToggle != null)
            {
                displayModeToggle.onValueChanged
                    .RemoveListener(
                        HandleDisplayModeChanged);
            }

            displayModeToggle = value;

            if (displayModeToggle != null)
            {
                displayModeToggle.onValueChanged
                    .RemoveListener(
                        HandleDisplayModeChanged);

                displayModeToggle.onValueChanged
                    .AddListener(
                        HandleDisplayModeChanged);

                showIndividualValues =
                    displayModeToggle.isOn;
            }

            RefreshDisplayModeText();
        }

        public void SetCloseButton(Button value)
        {
            if (closeButton != null)
                closeButton.onClick.RemoveListener(Close);

            closeButton = value;

            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(Close);
                EdgeBackNavigation.Bind(closeButton, transform).onClick.AddListener(Close);
            }
        }
    }
}
