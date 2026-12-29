using System;
using System.Collections.Generic;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class EncyclopediaPanelUI : MonoBehaviour
    {
        [SerializeField] private EncyclopediaKind kind;
        public EncyclopediaKind Kind => kind;
        [SerializeField] private EncyclopediaGridUI grid;
        [SerializeField] private GameObject listRoot, detailRoot, popupRoot;
        [SerializeField] private Button backButton, popupCloseButton;
        [SerializeField] private TMP_Text backLabel, heading, progressText, emptyText;
        [Header("Sort")]
        [SerializeField] private TMP_Dropdown sortDropdown;
        [SerializeField] private Button directionButton;
        [SerializeField] private TMP_Text directionText;
        [Header("Detail")]
        [SerializeField] private ScrollRect detailScroll;
        [SerializeField] private Image detailIcon, materialIcon;
        [SerializeField] private TMP_Text detailName, description, statsHeading, statsText, materialText, habitatsText;
        [SerializeField] private GameObject materialSection, titlesSection, skillsSection;
        [SerializeField] private TMP_Text titlesHeading, skillsHeading;
        [SerializeField] private RectTransform titlesRoot, skillsRoot;
        [SerializeField] private EncyclopediaLinkUI linkPrefab;
        [Header("Title / skill popup")]
        [SerializeField] private ScrollRect popupScroll;
        [SerializeField] private Image popupIcon;
        [SerializeField] private TMP_Text popupName, popupText;

        private readonly List<MonsterSO> monsters = new List<MonsterSO>();
        private List<MonsterSO> allMonsters = new List<MonsterSO>();
        private CatalogueSegments monsterCategoryTabs, monsterAttackTabs;
        private Sprite unknownTitlePortrait;
        private SkillDetailAccordion popupAccordion;
        private List<EquipmentSO> equipment = new List<EquipmentSO>();
        private List<TitleSO> titles = new List<TitleSO>();
        private Dictionary<string, List<MonsterSO>> titleSourceIndex;
        private readonly List<EncyclopediaLinkUI> titleLinks = new List<EncyclopediaLinkUI>();
        private readonly List<EncyclopediaLinkUI> skillLinks = new List<EncyclopediaLinkUI>();
        private readonly List<EncyclopediaLinkUI> recipeLinks = new List<EncyclopediaLinkUI>();
        private EncyclopediaManager progress;
        private EquipmentManager equipmentProgress;
        private MonsterManager monsterAcquisitions;
        private MapCatalogSO maps;
        private GameJournalManager journal;
        private MonsterSO selectedMonster;
        private TitleSO selectedTitle;
        private EquipmentSO selectedEquipment;
        private string autoSellFeedback = string.Empty;
        private InventoryBulkSaleDialog autoSellConfirmation;
        private Action returnToMenu;
        private int sortIndex;
        private bool ascending = true;
        private ProgressionPanelUI reversePanel;
        private OwnedMonsterDetailUI reverseDetail;
        private bool wideLayoutReady;
        private float wideGridWidth = -1f;

        private void Awake()
        {
            if (backButton != null) EdgeBackNavigation.Bind(backButton, transform, 10).onClick.AddListener(Back);
            if (popupCloseButton != null) EdgeBackNavigation.Bind(popupCloseButton, transform, 30).onClick.AddListener(ClosePopup);
            if (sortDropdown != null)
            {
                sortDropdown.ClearOptions();
                sortDropdown.AddOptions(new List<string>(EncyclopediaSort.Choices));
                sortDropdown.SetValueWithoutNotify(sortIndex);
                sortDropdown.onValueChanged.AddListener(SortChanged);
            }
            if (directionButton != null) directionButton.onClick.AddListener(ToggleDirection);
            AddCategoryTabs();
        }

        private void OnDisable()
        {
            if (autoSellConfirmation != null) autoSellConfirmation.Close();
            if (reversePanel != null) reversePanel.Close();
            if (reverseDetail != null) reverseDetail.Hide();
            if (progress != null) progress.Changed -= ProgressChanged;
            progress = null;
            if (monsterAcquisitions != null) monsterAcquisitions.AcquisitionHistoryChanged -= ProgressChanged;
            if (journal != null) journal.Changed -= ProgressChanged;
            journal = null;
            monsterAcquisitions = null;
            if (equipmentProgress != null) equipmentProgress.InventoryChanged -= ProgressChanged;
            equipmentProgress = null;
        }

        private void OnDestroy()
        {
            if (backButton != null) backButton.onClick.RemoveListener(Back);
            if (popupCloseButton != null) popupCloseButton.onClick.RemoveListener(ClosePopup);
            if (sortDropdown != null) sortDropdown.onValueChanged.RemoveListener(SortChanged);
            if (directionButton != null) directionButton.onClick.RemoveListener(ToggleDirection);
        }

        public void Open(Action onBack)
        {
            gameObject.SetActive(true);
            EnsureWideLayout();
            CollectionWideLayout.SafeCard((RectTransform)transform, true);
            ConfigureWideGrid();
            returnToMenu = onBack;
            if (progress != null) progress.Changed -= ProgressChanged;
            progress = EncyclopediaManager.Instance;
            if (kind == EncyclopediaKind.Monster || kind == EncyclopediaKind.Title)
            {
                if (progress != null) progress.Changed += ProgressChanged;
                if (journal != null) journal.Changed -= ProgressChanged;
                journal = GameJournalManager.Instance;
                if (journal != null) journal.Changed += ProgressChanged;
                if (monsterAcquisitions != null) monsterAcquisitions.AcquisitionHistoryChanged -= ProgressChanged;
                monsterAcquisitions = FindFirstObjectByType<MonsterManager>();
                if (monsterAcquisitions != null) monsterAcquisitions.AcquisitionHistoryChanged += ProgressChanged;
            }
            if (equipmentProgress != null) equipmentProgress.InventoryChanged -= ProgressChanged;
            if (kind == EncyclopediaKind.Equipment)
            {
                equipmentProgress = FindFirstObjectByType<EquipmentManager>();
                if (equipmentProgress != null) equipmentProgress.InventoryChanged += ProgressChanged;
            }
            maps = MapCatalogSO.Load();
            if (kind == EncyclopediaKind.Monster)
                allMonsters = EncyclopediaContent.Monsters(MonsterCatalogSO.Load());
            else if (kind == EncyclopediaKind.Title)
            {
                var catalog = MonsterCatalogSO.Load();
                titles = EncyclopediaContent.AllTitles(catalog);
                titleSourceIndex = EncyclopediaContent.TitleSourceIndex(catalog);
                if (unknownTitlePortrait == null)
                    unknownTitlePortrait = Resources.Load<Sprite>("UI/Encyclopedia/UnknownMonster");
            }
            else equipment = EncyclopediaContent.Equipment(EquipmentCatalogSO.Load());
            autoSellFeedback = string.Empty;
            if (heading != null) heading.text = kind == EncyclopediaKind.Monster ? "モンスター図鑑" :
                kind == EncyclopediaKind.Title ? "称号図鑑" : "装備図鑑";
            ShowList();
            ApplySort();

            MenuTutorialPanelUI.ShowOnce(kind == EncyclopediaKind.Monster
                ? MenuTutorialId.MonsterEncyclopedia : kind == EncyclopediaKind.Title
                    ? MenuTutorialId.TitleEncyclopedia : MenuTutorialId.EquipmentEncyclopedia, transform);
        }

        private void LateUpdate()
        {
            if (wideLayoutReady && listRoot != null && listRoot.activeInHierarchy && ConfigureWideGrid())
                grid.RefreshVisible();
        }

        private void EnsureWideLayout()
        {
            if (wideLayoutReady) return;
            CollectionWideLayout.SafeCard((RectTransform)transform, true);
            CollectionWideLayout.Top(CollectionWideLayout.Rect(heading), 16f, 240f, 12f, 76f);
            CollectionWideLayout.RightTop(CollectionWideLayout.Rect(backButton), 12f, 12f, 210f, 74f);
            CollectionWideLayout.Label(heading, 30f, 44f, TextAlignmentOptions.MidlineLeft);
            CollectionWideLayout.Label(backLabel, 28f, 34f, TextAlignmentOptions.Center);

            CollectionWideLayout.Stretch(CollectionWideLayout.Rect(listRoot), 12f, 100f, 12f, 12f);
            CollectionWideLayout.Stretch(CollectionWideLayout.Rect(detailRoot), 12f, 100f, 12f, 12f);
            CollectionWideLayout.Top(CollectionWideLayout.Rect(progressText), 4f, 4f, 0f, 100f);
            CollectionWideLayout.Label(progressText, 22f, 28f, TextAlignmentOptions.TopLeft);
            CollectionWideLayout.Top(CollectionWideLayout.Rect(sortDropdown), 4f, 232f, 106f, 74f);
            CollectionWideLayout.RightTop(CollectionWideLayout.Rect(directionButton), 4f, 106f, 214f, 74f);
            CollectionWideLayout.Label(sortDropdown != null ? sortDropdown.captionText : null,
                27f, 34f, TextAlignmentOptions.MidlineLeft);
            CollectionWideLayout.ButtonLabel(directionButton, 28f, 34f);
            if (monsterCategoryTabs != null)
                CollectionWideLayout.Top(monsterCategoryTabs.Rect, 4f, 4f, 188f, 68f);
            if (monsterAttackTabs != null)
                CollectionWideLayout.Top(monsterAttackTabs.Rect, 4f, 4f, 264f, 68f);
            var gridRect = grid != null ? grid.GetComponent<RectTransform>() : null;
            CollectionWideLayout.Stretch(gridRect, 0f, monsterAttackTabs != null ? 340f : monsterCategoryTabs != null ? 264f : 188f, 0f, 0f);
            CollectionWideLayout.Band(CollectionWideLayout.Rect(emptyText), 0f, 1f, .5f, .5f,
                16f, -48f, -16f, 48f);

            // Content and text already flow in vertically fitted layout groups.
            // Its identity/material children used absolute authored widths;
            // stretch them to the new card without changing the link pool.
            CollectionWideLayout.Top(CollectionWideLayout.Rect(detailName), 168f, 8f, 8f, 140f);
            CollectionWideLayout.Top(CollectionWideLayout.Rect(materialText), 112f, 4f, 8f, 92f);
            LayoutPopup();
            wideLayoutReady = true;
        }

        private bool ConfigureWideGrid()
        {
            if (grid == null || grid.Viewport == null) return false;
            float width = grid.Viewport.rect.width;
            if (width < 400f || Mathf.Abs(width - wideGridWidth) < .5f) return false;
            wideGridWidth = width;
            const int columns = 6;
            const float gap = 10f;
            // Keep existing six-column paging behavior and all shared cell
            // functionality. Only the encyclopedia requests this larger cell.
            float cellWidth = Mathf.Floor((width - gap * (columns - 1)) / columns);
            grid.ConfigureLayout(columns, new Vector2(cellWidth, kind == EncyclopediaKind.Monster ? 232f : 200f), new Vector2(gap, 12f));
            return true;
        }

        private void LayoutWideCell(EncyclopediaCellUI cell)
        {
            var label = CollectionWideLayout.Rect(cell.transform, "Name");
            CollectionWideLayout.Bottom(label, 4f, 4f, 6f, 50f);
            CollectionWideLayout.Label(label != null ? label.GetComponent<TMP_Text>() : null,
                18f, 27f, TextAlignmentOptions.Center);
        }

        private void LayoutPopup()
        {
            var window = popupRoot != null ? CollectionWideLayout.Rect(popupRoot.transform, "Window") : null;
            if (window == null) return;
            CollectionWideLayout.Stretch(window, 8f, 12f, 8f, 12f);
            CollectionWideLayout.Top(CollectionWideLayout.Rect(popupName), 144f, 16f, 16f, 130f);
            CollectionWideLayout.Stretch(CollectionWideLayout.Rect(popupScroll), 16f, 160f, 16f, 112f);
            CollectionWideLayout.Band(CollectionWideLayout.Rect(popupCloseButton),
                .5f, .5f, 0f, 0f, -160f, 16f, 160f, 96f);
            CollectionWideLayout.Label(popupName, 28f, 38f, TextAlignmentOptions.MidlineLeft);
            CollectionWideLayout.ButtonLabel(popupCloseButton);
        }

        private int Count => kind == EncyclopediaKind.Monster ? monsters.Count :
            kind == EncyclopediaKind.Title ? titles.Count : equipment.Count;
        private bool Unlocked(MonsterSO monster) => monster != null &&
            ((progress != null && progress.IsUnlocked(monster.monsterId)) ||
             (monsterAcquisitions != null && monsterAcquisitions.HasAcquiredMonster(monster.monsterId)) ||
             (GameJournalManager.Instance != null && GameJournalManager.Instance.HasDiscoveredRecipe(monster.monsterId)));

        private bool Unlocked(EquipmentSO item) =>
            item != null && equipmentProgress != null && equipmentProgress.HasAcquiredEquipment(item.equipmentId);

        private void SortChanged(int option)
        {
            sortIndex = EncyclopediaSort.Normalize(option);
            ApplySort();
        }

        private void ToggleDirection() { ascending = !ascending; ApplySort(); }

        private void ApplySort()
        {
            if (kind == EncyclopediaKind.Monster)
            {
                EncyclopediaSort.Monsters(allMonsters, sortIndex, ascending);
                FilterMonsters();
            }
            else if (kind == EncyclopediaKind.Title) EncyclopediaSort.Titles(titles, sortIndex, ascending);
            else EncyclopediaSort.Equipment(equipment, sortIndex, ascending);
            if (sortDropdown != null)
            {
                sortDropdown.SetValueWithoutNotify(sortIndex);
                sortDropdown.interactable = Count > 0;
            }
            if (directionButton != null) directionButton.interactable = Count > 1;
            SetText(directionText, ascending ? "昇順 ▲" : "降順 ▼");
            // Rebind even when indices are unchanged; they now refer to new definitions.
            // SetData also stops scrolling and returns the list to its first row.
            if (grid != null) grid.SetData(Count, BindCell);
            RefreshProgress();
            RefreshEmpty();
        }

        private void AddCategoryTabs()
        {
            if (kind != EncyclopediaKind.Monster || grid == null || listRoot == null || monsterCategoryTabs != null) return;
            var gridRect = grid.GetComponent<RectTransform>();
            if (gridRect == null || gridRect.parent == null) return;
            var parent = gridRect.parent;
            var oldTop = gridRect.offsetMax;
            const float rowHeight = 64;
            var font = sortDropdown != null ? sortDropdown.captionText?.font : heading?.font;
            void Changed()
            {
                if (!gameObject.activeInHierarchy) return;
                GameAudio.Play(SoundCue.Confirm);
                FilterMonsters();
                ApplyVisibleMonsterList();
            }
            monsterCategoryTabs = new CatalogueSegments(parent, "MonsterCategoryTabs", font,
                new[] { "すべて", "通常", "特殊配合", "超特殊配合", "レイド" }, Changed, 28);
            monsterAttackTabs = new CatalogueSegments(parent, "MonsterAttackTabs", font,
                new[] { "攻撃タイプ：すべて", "近接攻撃", "遠隔攻撃" }, Changed, 28);
            void Place(CatalogueSegments control, float top)
            {
                RectTransform tabs = control.Rect;
                tabs.anchorMin = new Vector2(gridRect.anchorMin.x, gridRect.anchorMax.y);
                tabs.anchorMax = gridRect.anchorMax;
                tabs.offsetMin = new Vector2(gridRect.offsetMin.x, top - rowHeight + 5);
                tabs.offsetMax = new Vector2(oldTop.x, top);
            }
            Place(monsterCategoryTabs, oldTop.y);
            Place(monsterAttackTabs, oldTop.y - rowHeight);
            gridRect.offsetMax = new Vector2(oldTop.x, oldTop.y - rowHeight * 2);
        }

        private void FilterMonsters()
        {
            monsters.Clear();
            int category = monsterCategoryTabs?.Value ?? 0;
            int attack = monsterAttackTabs?.Value ?? 0;
            foreach (MonsterSO monster in allMonsters)
            {
                if (monster == null || (category != 0 && CatalogueCategoryRules.MonsterCategory(monster.monsterId) != category))
                    continue;
                // Selecting an attack type must not disclose the types of undiscovered entries.
                if (attack != 0 && (!Unlocked(monster) || !EncyclopediaContent.MatchesAttackType(monster, attack)))
                    continue;
                monsters.Add(monster);
            }
        }

        private void ApplyVisibleMonsterList()
        {
            if (sortDropdown != null) sortDropdown.interactable = Count > 0;
            if (directionButton != null) directionButton.interactable = Count > 1;
            if (grid != null) grid.SetData(Count, BindCell);
            RefreshProgress();
            RefreshEmpty();
        }

        private void RefreshEmpty()
        {
            if (emptyText == null) return;
            emptyText.text = kind == EncyclopediaKind.Monster
                ? (monsterCategoryTabs?.Value ?? 0) == 0 && (monsterAttackTabs?.Value ?? 0) == 0
                    ? "モンスターデータがありません" : "該当するモンスターはいません"
                : kind == EncyclopediaKind.Title ? "称号データがありません" : "装備データがありません";
            emptyText.gameObject.SetActive(Count == 0);
        }

        private void BindCell(EncyclopediaCellUI cell, int index)
        {
            if (kind == EncyclopediaKind.Monster)
            {
                MonsterSO monster = monsters[index];
                bool unlocked = Unlocked(monster);
                cell.Bind(index, unlocked ? (monster.icon != null ? monster.icon : monster.sprite) : null,
                    EncyclopediaContent.Name(monster.displayName, monster.monsterId), !unlocked, SelectEntry,
                    monsterAcquisitions != null && monsterAcquisitions.HasAcquiredMonster(monster.monsterId),
                    monsterAcquisitions != null ? ToggleAutoSell : (Action<int>)null,
                    monsterAcquisitions != null && monsterAcquisitions.IsAutoSellMonster(monster.monsterId), monster.monsterId);
                cell.SetMonsterAttackType(unlocked ? EncyclopediaContent.AttackTypeLabel(monster) : string.Empty);
            }
            else if (kind == EncyclopediaKind.Title)
            {
                TitleSO title = titles[index];
                cell.Bind(index, EncyclopediaContent.TitlePortrait(title, GetTitleSources(title), Unlocked, unknownTitlePortrait),
                    EncyclopediaContent.Name(title.displayName, title.titleId),
                    false, SelectEntry, false, monsterAcquisitions != null ? ToggleAutoSell : (Action<int>)null,
                    monsterAcquisitions != null && monsterAcquisitions.IsAutoSellTitle(title.titleId), title.titleId, titlePortrait: true);
            }
            else
            {
                EquipmentSO item = equipment[index];
                bool unlocked = Unlocked(item);
                cell.Bind(index, item.icon, EncyclopediaContent.Name(item.displayName, item.equipmentId), !unlocked, SelectEntry, unlocked,
                    equipmentProgress != null ? ToggleAutoSell : (Action<int>)null,
                    equipmentProgress != null && equipmentProgress.IsAutoSellEquipment(item.equipmentId), item.equipmentId);
            }
            if (wideLayoutReady) LayoutWideCell(cell);
        }

        private IReadOnlyList<MonsterSO> GetTitleSources(TitleSO title) =>
            title != null && !string.IsNullOrWhiteSpace(title.titleId) && titleSourceIndex != null &&
            titleSourceIndex.TryGetValue(title.titleId, out var sources) ? sources : null;

        private void ToggleAutoSell(int index)
        {
            if (index < 0 || index >= Count) return;
            if (kind == EncyclopediaKind.Equipment)
            {
                ToggleEquipmentAutoSell(index);
                return;
            }
            if (monsterAcquisitions == null) return;
            bool titleRule = kind == EncyclopediaKind.Title;
            if (!titleRule && !Unlocked(monsters[index])) return;
            string id = titleRule ? titles[index].titleId : monsters[index].monsterId;
            bool before = titleRule ? monsterAcquisitions.IsAutoSellTitle(id) : monsterAcquisitions.IsAutoSellMonster(id);
            if (before) { ApplyAutoSellRule(id, titleRule, false); return; }
            if (monsterAcquisitions.AutoSellSkipConfirmation)
            { ApplyAutoSellRule(id, titleRule, true); return; }

            // A deliberate confirmation protects valuable future catches. No
            // currently owned individual is ever sold by changing this setting.
            string name = titleRule ? EncyclopediaContent.Name(titles[index].displayName, id) :
                EncyclopediaContent.Name(monsters[index].displayName, id);
            if (autoSellConfirmation == null) autoSellConfirmation = InventoryBulkSaleDialog.Ensure(transform);
            autoSellConfirmation.ShowWithSkip(name + (titleRule ? " の称号を持つ個体" : " の個体") +
                "を自動売却に指定しますか？\n通常の自動売却より優先され、OFFでも新規入手分は個体値に関係なく売却されます。\n所持済み・配合・確定入手などの保護対象には影響しません。",
                skip => ApplyAutoSellRule(id, titleRule, true, skip), "売却対象に指定");
        }

        private void ApplyAutoSellRule(string id, bool titleRule, bool desired, bool skipConfirmation = false)
        {
            if (monsterAcquisitions == null) return;
            bool before = titleRule ? monsterAcquisitions.IsAutoSellTitle(id) : monsterAcquisitions.IsAutoSellMonster(id);
            bool changed = titleRule ? monsterAcquisitions.SetAutoSellTitle(id, desired) :
                monsterAcquisitions.SetAutoSellMonster(id, desired);
            if (!changed) return;
            bool previousSkip = monsterAcquisitions.AutoSellSkipConfirmation;
            if (desired && skipConfirmation) monsterAcquisitions.SetAutoSellSkipConfirmation(true);
            // A failed save must not leave an unpersisted forced-sale rule active.
            var save = FindFirstObjectByType<SaveManager>();
            if (save == null || !save.SaveGame())
            {
                if (titleRule) monsterAcquisitions.SetAutoSellTitle(id, before);
                else monsterAcquisitions.SetAutoSellMonster(id, before);
                monsterAcquisitions.SetAutoSellSkipConfirmation(previousSkip);
                autoSellFeedback = "保存できませんでした";
            }
            else autoSellFeedback = before ? "売却指定を解除" : "売却指定を登録";
            RefreshProgress();
            if (grid != null) grid.RefreshVisible();
        }

        private void ToggleEquipmentAutoSell(int index)
        {
            if (equipmentProgress == null || !Unlocked(equipment[index])) return;
            EquipmentSO item = equipment[index];
            string id = item.equipmentId;
            bool before = equipmentProgress.IsAutoSellEquipment(id);
            if (before) { ApplyEquipmentAutoSellRule(id, false); return; }
            if (equipmentProgress.AutoSellSkipConfirmation)
            { ApplyEquipmentAutoSellRule(id, true); return; }

            if (autoSellConfirmation == null) autoSellConfirmation = InventoryBulkSaleDialog.Ensure(transform);
            autoSellConfirmation.ShowWithSkip(EncyclopediaContent.Name(item.displayName, id) +
                "を自動売却に指定しますか？\n通常自動売却OFFでも、新規入手分はLv・オプション数・レア度を問わず売却します。\n納品用ゴッドレアも対象です。所持済み・初期配布等の保護対象は売却しません。",
                skip => ApplyEquipmentAutoSellRule(id, true, skip), "売却対象に指定");
        }

        private void ApplyEquipmentAutoSellRule(string id, bool desired, bool skipConfirmation = false)
        {
            if (equipmentProgress == null) return;
            bool before = equipmentProgress.IsAutoSellEquipment(id);
            if (!equipmentProgress.SetAutoSellEquipment(id, desired)) return;
            bool previousSkip = equipmentProgress.AutoSellSkipConfirmation;
            if (desired && skipConfirmation) equipmentProgress.SetAutoSellSkipConfirmation(true);
            var save = FindFirstObjectByType<SaveManager>();
            if (save == null || !save.SaveGame())
            {
                equipmentProgress.SetAutoSellEquipment(id, before);
                equipmentProgress.SetAutoSellSkipConfirmation(previousSkip);
                autoSellFeedback = "保存できませんでした";
            }
            else autoSellFeedback = before ? "売却指定を解除" : "売却指定を登録";
            RefreshProgress();
            if (grid != null) grid.RefreshVisible();
        }

        private void ProgressChanged()
        {
            if ((selectedMonster != null && !Unlocked(selectedMonster)) ||
                (selectedEquipment != null && !Unlocked(selectedEquipment))) ShowList();
            if (selectedTitle != null) SetTitleSourceInfo(selectedTitle);
            if (kind == EncyclopediaKind.Monster && (monsterAttackTabs?.Value ?? 0) != 0)
            {
                int oldCount = monsters.Count;
                FilterMonsters();
                if (oldCount != monsters.Count)
                {
                    if (sortDropdown != null) sortDropdown.interactable = Count > 0;
                    if (directionButton != null) directionButton.interactable = Count > 1;
                    if (grid != null) grid.SetData(Count, BindCell, resetPosition: false);
                    RefreshProgress();
                    RefreshEmpty();
                    return;
                }
            }
            RefreshProgress();
            if (grid != null) grid.RefreshVisible();
        }

        private void RefreshProgress()
        {
            if (progressText == null) return;
            if (kind == EncyclopediaKind.Equipment)
            {
                int acquired = 0;
                foreach (EquipmentSO item in equipment) if (Unlocked(item)) acquired++;
                string equipmentCount = "獲得済み " + acquired + " / " + equipment.Count;
                if (equipmentProgress != null)
                    equipmentCount = AppendAutoSellProgress(equipmentCount, equipmentProgress.AutoSellEquipmentCount,
                        equipmentProgress.AutoSellEnabled);
                progressText.text = equipmentCount;
                return;
            }
            string countText;
            if (kind == EncyclopediaKind.Title) countText = "称号 " + titles.Count + "種（未公開の姿は非表示）";
            else
            {
                int known = 0;
                foreach (MonsterSO monster in monsters) if (Unlocked(monster)) known++;
                countText = "公開済み " + known + "/" + monsters.Count;
                if ((monsterCategoryTabs?.Value ?? 0) != 0 || (monsterAttackTabs?.Value ?? 0) != 0)
                    countText += "（選択中の条件）";
            }
            if (monsterAcquisitions != null)
            {
                int marked = kind == EncyclopediaKind.Title ? monsterAcquisitions.AutoSellTitleCount : monsterAcquisitions.AutoSellMonsterCount;
                countText = AppendAutoSellProgress(countText, marked, monsterAcquisitions.AutoSellEnabled);
            }
            progressText.text = countText;
        }

        private string AppendAutoSellProgress(string countText, int marked, bool ordinaryEnabled)
        {
            countText += $"　売却指定{marked}　通常自動売却{(ordinaryEnabled ? "ON" : "OFF")}";
            if (!string.IsNullOrEmpty(autoSellFeedback)) countText += "　" + autoSellFeedback;
            countText += "\n長押しで自動売却対象にする（再長押しで解除）／通常自動売却より優先・OFFでも有効";
            progressText.enableAutoSizing = true;
            progressText.fontSizeMin = 22f;
            progressText.fontSizeMax = 28f;
            return countText;
        }

        private void SelectEntry(int index)
        {
            if (index < 0 || index >= Count) return;
            if (kind == EncyclopediaKind.Monster)
            {
                MonsterSO monster = monsters[index];
                // Guard again even if a stale/external button invokes this.
                if (!Unlocked(monster)) return;
                selectedMonster = monster;
                SetIdentity(monster.icon != null ? monster.icon : monster.sprite,
                    EncyclopediaContent.Name(monster.displayName, monster.monsterId),
                    EncyclopediaContent.AttackTypeLabel(monster) + "タイプ" +
                    (string.IsNullOrWhiteSpace(monster.description) ? string.Empty : "\n" + monster.description));
                SetText(statsHeading, "基礎ステータス（Lv.1・補正前）\n(個体値50の値)");
                SetText(statsText, EncyclopediaContent.BaseStats(monster.baseStats));
                if (materialSection != null) materialSection.SetActive(true);
                MaterialSO material = monster.uniqueMaterial;
                SetIcon(materialIcon, material != null ? material.icon : null);
                SetText(materialText, "ドロップ素材\n" + (material != null
                    ? EncyclopediaContent.Name(material.displayName, material.materialId) : "なし"));
                SetText(habitatsText, "生息地\n" + EncyclopediaContent.Habitats(monster, maps));
                ShowLinks(monster);
                ShowRecipes(monster);
            }
            else if (kind == EncyclopediaKind.Title)
            {
                selectedMonster = null;
                selectedEquipment = null;
                TitleSO title = selectedTitle = titles[index];
                SetIdentity(EncyclopediaContent.TitlePortrait(title, GetTitleSources(title), Unlocked, unknownTitlePortrait),
                    EncyclopediaContent.Name(title.displayName, title.titleId), title.description);
                SetText(statsHeading, "ステータス補正");
                SetText(statsText, EncyclopediaContent.Modifiers(title.modifiers));
                if (materialSection != null) materialSection.SetActive(false);
                if (titlesSection != null) titlesSection.SetActive(false);
                if (skillsSection != null) skillsSection.SetActive(false);
                SetTitleSourceInfo(title);
            }
            else
            {
                selectedMonster = null;
                EquipmentSO item = equipment[index];
                if (!Unlocked(item)) return;
                selectedEquipment = item;
                SetIdentity(item.icon, EncyclopediaContent.Name(item.displayName, item.equipmentId), item.description);
                SetText(statsHeading, "ステータス補正（装備Lv.1）");
                SetText(statsText, EncyclopediaContent.Modifiers(item.modifiers));
                if (materialSection != null) materialSection.SetActive(false);
                if (titlesSection != null) titlesSection.SetActive(false);
                if (skillsSection != null) skillsSection.SetActive(false);
                SetText(habitatsText, "入手できるダンジョン\n" + EncyclopediaContent.EquipmentDungeons(item, maps));
            }
            if (listRoot != null) listRoot.SetActive(false);
            if (detailRoot != null) detailRoot.SetActive(true);
            ClosePopup();
            SetText(backLabel, "一覧へ");
            ResetScroll(detailScroll);
        }

        private void SetTitleSourceInfo(TitleSO title)
        {
            var sources = GetTitleSources(title);
            SetIcon(detailIcon, EncyclopediaContent.TitlePortrait(title, sources, Unlocked, unknownTitlePortrait));
            SetText(habitatsText, "称号の元となるモンスター\n" +
                EncyclopediaContent.TitleSources(sources, Unlocked) +
                "\n※ 未公開のモンスターの姿・名前は図鑑公開後に表示されます。" +
                "\n※ 同じ狩場のほかのモンスターにも付くことがあります。");
        }

        private void SetIdentity(Sprite icon, string name, string text)
        {
            SetIcon(detailIcon, icon);
            SetText(detailName, name);
            SetText(description, text ?? string.Empty);
        }

        private void ShowLinks(MonsterSO monster)
        {
            var titles = EncyclopediaContent.Titles(monster);
            var skills = EncyclopediaContent.Skills(monster);
            if (titlesSection != null) titlesSection.SetActive(true);
            if (skillsSection != null) skillsSection.SetActive(true);
            SetText(titlesHeading, titles.Count == 0 ? "称号：なし" : "称号（タップで詳細）");
            SetText(skillsHeading, skills.Count == 0 ? "スキル：なし" : "スキル（タップで詳細）");
            foreach (EncyclopediaLinkUI link in titleLinks) link.Clear();
            foreach (EncyclopediaLinkUI link in skillLinks) link.Clear();
            foreach (EncyclopediaLinkUI link in recipeLinks) link.Clear();
            for (int i = 0; i < titles.Count; i++)
            {
                TitleSO title = titles[i];
                var link = Link(titleLinks, i, titlesRoot);
                if (link != null) link.Bind(EncyclopediaContent.Name(title.displayName, title.titleId), title.icon,
                    () => ShowPopup(title.icon, EncyclopediaContent.Name(title.displayName, title.titleId), EncyclopediaContent.TitleDetails(title)));
            }
            for (int i = 0; i < skills.Count; i++)
            {
                SkillSO skill = skills[i];
                var link = Link(skillLinks, i, skillsRoot);
                if (link != null) link.Bind(EncyclopediaContent.Name(skill.displayName, skill.skillId), skill.icon,
                    () => ShowPopup(skill.icon, EncyclopediaContent.Name(skill.displayName, skill.skillId), EncyclopediaContent.SkillDetails(skill), skillDetails: true));
            }
        }

        private void ShowRecipes(MonsterSO monster)
        {
            var recipes = BreedingGoalContent.ForChild(journal, monster.monsterId);
            if (skillsRoot == null) return;
            if (skillsSection != null) skillsSection.SetActive(true);
            var catalog = MonsterCatalogSO.Load();
            string childId = monster.monsterId;
            int index = 0;
            var reverse = Link(recipeLinks, index++, skillsRoot);
            if (reverse != null) reverse.Bind("配合の逆引き・親の所持状況", null, () => ShowReverse(monster));
            if (recipes.Count == 0) return;
            foreach (var recipe in recipes)
            {
                var link = Link(recipeLinks, index++, skillsRoot);
                if (link == null) continue;
                string title = BreedingGoalContent.KindName(recipe.kind) + "　" +
                    BreedingGoalContent.Name(catalog, recipe.parentAId) + " × " +
                    BreedingGoalContent.Name(catalog, recipe.parentBId);
                link.Bind(title, null, () => ShowPopup(monster.icon, title,
                    BreedingGoalContent.Describe(journal, childId, monsterAcquisitions, catalog, recipe)));
                link.transform.SetAsLastSibling();
            }

            var goal = Link(recipeLinks, index, skillsRoot);
            if (goal == null) return;
            goal.Bind("配合目標に登録", null, () =>
            {
                string result = journal != null && journal.RegisterBreedingGoal(childId, monster.displayName)
                    ? "目標リストに登録しました。"
                    : "目標を登録できませんでした。登録上限は50件です。";
                ShowPopup(monster.icon, "配合目標", result);
            });
            goal.transform.SetAsLastSibling();
        }

        private void ShowReverse(MonsterSO monster)
        {
            if (reversePanel == null) reversePanel = ProgressionPanelUI.Create(transform, "ReverseBreeding");
            var catalog = MonsterCatalogSO.Load();
            var rows = new List<ProgressionPanelUI.Item>();
            foreach (var recipe in BreedingGoalContent.ForChild(journal, monster.monsterId))
            {
                rows.Add(new ProgressionPanelUI.Item(
                    BreedingGoalContent.KindName(recipe.kind) + "\n" +
                    BreedingGoalContent.Name(catalog, recipe.parentAId) + "　" + BreedingGoalContent.ParentState(recipe.parentAId, monsterAcquisitions) + "\n" +
                    BreedingGoalContent.Name(catalog, recipe.parentBId) + "　" + BreedingGoalContent.ParentState(recipe.parentBId, monsterAcquisitions),
                    () => ShowReverseParents(monster, recipe)));
            }
            reversePanel.Show(monster.displayName + " の配合", rows,
                "発見済みレシピを表示します。親の行をタップすると所持個体を確認できます。",
                rows.Count > 0 ? "配合目標に登録" : null, () =>
                {
                    journal?.RegisterBreedingGoal(monster.monsterId, monster.displayName);
                    ShowReverse(monster);
                });
            CollectionWideLayout.Progression(reversePanel);
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.BreedingRecipes, reversePanel.transform);
        }

        private void ShowReverseParents(MonsterSO child, DiscoveredBreedingRecipe recipe)
        {
            var rows = new List<ProgressionPanelUI.Item>();
            var catalog = MonsterCatalogSO.Load();
            if (monsterAcquisitions != null)
                foreach (var record in monsterAcquisitions.OwnedMonsters)
                {
                    bool match = string.Equals(record.monsterId, recipe.parentAId, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(record.monsterId, recipe.parentBId, StringComparison.OrdinalIgnoreCase);
                    if (!match) continue;
                    var species = catalog.GetMonster(record.monsterId);
                    string state = record.level < BreedingManager.MinimumParentLevel ? "Lv不足" :
                        monsterAcquisitions.IsProtectedFromConsumption(record) ? "編成・保護中" : "配合可能";
                    rows.Add(new ProgressionPanelUI.Item(
                        MonsterNameBadge.Format(record, species != null ? species.displayName : record.monsterId) + $"　Lv.{record.level}　{state}" +
                        (record.farmStartLevel > 0 ? $"\nファーム{record.farmPresetIndex + 1}に登録中" : ""),
                        () =>
                        {
                            if (monsterAcquisitions.FindOwnedMonster(record.uniqueId) == null) { ShowReverseParents(child, recipe); return; }
                            if (reverseDetail == null) reverseDetail = GetComponentInChildren<OwnedMonsterDetailUI>(true);
                            if (reverseDetail == null)
                            {
                                var source = Resources.Load<MonsterFarmPanelUI>("UI/MonsterFarmPanel")?.DetailPrefab
                                    ?? FindFirstObjectByType<OwnedMonsterDetailUI>(FindObjectsInactive.Include);
                                if (source == null) return;
                                reverseDetail = Instantiate(source, transform, false);
                            }
                            reverseDetail.transform.SetAsLastSibling();
                            reverseDetail.Show(record, catalog);
                        }, richText: true));
                }
            reversePanel.Show("配合の親を確認", rows,
                BreedingGoalContent.Name(catalog, recipe.parentAId) + " × " + BreedingGoalContent.Name(catalog, recipe.parentBId) +
                (string.Equals(recipe.parentAId, recipe.parentBId, StringComparison.OrdinalIgnoreCase) ? "（異なる2体が必要）" : ""),
                "レシピへ戻る", () => ShowReverse(child));
            CollectionWideLayout.Progression(reversePanel);
        }

        private EncyclopediaLinkUI Link(List<EncyclopediaLinkUI> pool, int index, RectTransform root)
        {
            if (linkPrefab == null || root == null) return null;
            while (pool.Count <= index) pool.Add(Instantiate(linkPrefab, root, false));
            return pool[index];
        }

        private void ShowPopup(Sprite icon, string name, string text, bool skillDetails = false)
        {
            SetIcon(popupIcon, icon);
            SetText(popupName, name);
            if (popupText != null) popupText.richText = true;
            SetText(popupText, text);
            if (skillDetails)
            {
                popupAccordion ??= SkillDetailAccordion.Attach(popupScroll, popupText);
                popupAccordion?.SetVisible(true);
                popupAccordion?.SetText(text, true);
            }
            else popupAccordion?.SetVisible(false);
            if (popupRoot != null) { popupRoot.SetActive(true); popupRoot.transform.SetAsLastSibling(); }
            ResetScroll(popupScroll);
        }

        public void ClosePopup() { if (popupRoot != null) popupRoot.SetActive(false); }

        public void ShowList()
        {
            selectedMonster = null;
            selectedTitle = null;
            selectedEquipment = null;
            ClosePopup();
            if (detailRoot != null) detailRoot.SetActive(false);
            if (listRoot != null) listRoot.SetActive(true);
            SetText(backLabel, "図鑑選択へ");
            RefreshProgress();
        }

        public void Back()
        {
            if (autoSellConfirmation != null && autoSellConfirmation.gameObject.activeSelf)
            { autoSellConfirmation.Close(); return; }
            if (popupRoot != null && popupRoot.activeSelf) { ClosePopup(); return; }
            if (detailRoot != null && detailRoot.activeSelf) { ShowList(); return; }
            Action callback = returnToMenu;
            Hide();
            callback?.Invoke();
        }

        public void Hide()
        {
            ClosePopup();
            selectedMonster = null;
            selectedTitle = null;
            selectedEquipment = null;
            returnToMenu = null;
            gameObject.SetActive(false);
        }

        private static void ResetScroll(ScrollRect scroll)
        {
            if (scroll == null) return;
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
        }
        private static void SetText(TMP_Text text, string value) { if (text != null) text.text = value; }
        private static void SetIcon(Image image, Sprite sprite)
        { if (image != null) { image.sprite = sprite; image.enabled = sprite != null; } }
    }
}
