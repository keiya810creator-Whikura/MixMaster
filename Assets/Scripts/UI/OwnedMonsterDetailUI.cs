using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class OwnedMonsterDetailUI : MonoBehaviour
    {
        [Header("Identity")]
        [SerializeField] private Image monsterIcon;
        [SerializeField] private TMP_Text monsterNameText;
        [SerializeField] private TMP_Text levelText;
        [SerializeField] private TMP_Text elementText;
        [SerializeField] private TMP_Text experienceText;
        [SerializeField] private TMP_Text intimacyText;
        [SerializeField] private TMP_Text titleDescriptionText;

        [Header("Statistics")]
        [SerializeField] private TMP_Text statsText;
        [SerializeField] private Toggle individualValuesToggle;
        [SerializeField] private TMP_Text displayModeText;
        [SerializeField] private TMP_Text resistanceText;
        [SerializeField] private TMP_Text dropBonusText;

        [Header("Training / Equipment")]
        [SerializeField] private TMP_Text skillPointsText;
        [SerializeField] private TMP_Text learnedSkillsText;
        [SerializeField] private TMP_Text equipmentText;
        [SerializeField] private Button equipmentInventoryButton;
        private Button recommendedEquipmentButton;
        [SerializeField] private Button skillSettingsButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button familyTreeButton;
        [SerializeField] private RectTransform familyTreePanel;
        [SerializeField] private Image[] familyIcons = new Image[7];
        [SerializeField] private TMP_Text[] familyNames = new TMP_Text[7];

        [Header("Party")]
        [SerializeField] private Button partyButton;
        [SerializeField] private TMP_Text partyButtonText;
        [SerializeField] private TMP_Text partyStatusText;

        [Header("Behavior")]
        [SerializeField] private TMP_Dropdown behaviorDropdown;
        [SerializeField] private Toggle attackRangeToggle;

        private MonsterManager monsterManager;
        private SkillProgressionManager skillManager;
        [SerializeField] private Button favoriteButton;
        [SerializeField] private Button lockButton;
        [SerializeField] private Button sellButton;
        [SerializeField] private Button farmButton;
        [SerializeField] private TMP_Text farmButtonText;
        [SerializeField] private TMP_Text favoriteButtonText;
        [SerializeField] private TMP_Text lockButtonText;
        [SerializeField] private TMP_Text saleStatusText;
        [SerializeField] private GameObject sellConfirmOverlay;
        [SerializeField] private TMP_Text saleConfirmText;
        [SerializeField] private Button confirmSellButton;
        private bool partySubscribed;

        private OwnedMonsterRecord selectedRecord;
        private string pendingSaleId;
        private MonsterCatalogSO catalog;
        private bool showIndividualValues;
        private bool readOnlyMode;
        [SerializeField] private RectTransform comparisonPanel, nicknamePanel;
        [SerializeField] private TMP_InputField nicknameInput;
        [SerializeField] private Button comparisonLeftFavorite, comparisonLeftLock;
        [SerializeField] private Button comparisonRightFavorite, comparisonRightLock;
        [SerializeField] private TMP_Text comparisonLeft, comparisonRight, comparisonPage;
        [SerializeField] private Button comparisonPrevious, comparisonNext;
        private readonly List<OwnedMonsterRecord> comparisonCandidates = new List<OwnedMonsterRecord>();
        [Header("Editable detail dialogs")]
        [SerializeField] private Button compareButton, renameButton, cancelSellButton, familyCloseButton;
        [SerializeField] private Button nicknameCancelButton, nicknameSaveButton, comparisonCloseButton;
        [SerializeField] private Button comparisonLeftDetails, comparisonRightDetails;
        private int comparisonIndex;
        private Button appearanceButton;
        private RectTransform appearancePanel;
        private TMP_InputField appearanceSearch;
        private TMP_Text appearancePageLabel;
        private Button appearancePrevious, appearanceNext;
        private readonly List<MonsterSO> appearanceCandidates = new List<MonsterSO>();
        private readonly Button[] appearanceRows = new Button[6];
        private readonly TMP_Text[] appearanceNames = new TMP_Text[6];
        private readonly Image[] appearanceIcons = new Image[6];
        private int appearancePage;
        private Color defaultPartyButtonColor = Color.white;
        private InventoryBottomSheet detailSheet;
        private readonly List<RectTransform> sheetSections = new List<RectTransform>();
        private readonly List<RectTransform> sectionChildren = new List<RectTransform>();
        private bool sheetLayoutDirty;
        private float sheetLayoutWidth = -1f;
        private float sheetContentHeight;

        // The accordion changes visibility at the container level. Individual
        // controls retain their own active/interactable state (especially in
        // breeding previews), even while the containing card is collapsed.
        private sealed class DetailFoldout
        {
            internal string Title;
            internal RectTransform Section;
            internal RectTransform Body;
            internal Button Header;
            internal TMP_Text Label;
            internal bool Expanded;
        }
        private readonly List<DetailFoldout> detailFoldouts = new List<DetailFoldout>();
        private DetailFoldout ivFoldout;
        private TMP_Text individualDetailText;
        private TMP_Text familySummaryText;
        private bool usingDetailFoldouts;
        private bool detailFoldoutsInitialized;
        private bool previousInitialIvsRequest;

        public OwnedMonsterRecord SelectedRecord => selectedRecord;

        // A breeding shop can reuse this exact detail prefab without allowing
        // party changes, sales, locking or other mutations while previewing.
        public void SetReadOnlyMode(bool enabled)
        {
            readOnlyMode = enabled;
            if(skillSettingsButton!=null)skillSettingsButton.gameObject.SetActive(!enabled);
            if (equipmentInventoryButton != null)
                equipmentInventoryButton.gameObject.SetActive(!enabled);
            if (recommendedEquipmentButton != null)
                recommendedEquipmentButton.gameObject.SetActive(!enabled);
            if (enabled) RecommendedEquipmentUI.Hide(transform);
            if (partyButton != null)
                partyButton.gameObject.SetActive(!enabled);
            if (behaviorDropdown != null)
                behaviorDropdown.gameObject.SetActive(!enabled);
            if (attackRangeToggle != null)
                attackRangeToggle.gameObject.SetActive(!enabled);
            if (favoriteButton != null)
                favoriteButton.transform.parent.gameObject.SetActive(!enabled);
            if (appearanceButton != null) appearanceButton.gameObject.SetActive(!enabled);
            if (enabled) CloseAppearancePicker();
            if (enabled) CloseSellConfirmation();
            RefreshPartyControls();
            RefreshProtectionControls();
            sheetLayoutDirty = true;
        }

        private void Awake()
        {
            BuildCombatControls();
            EnsureEquipmentButton();
            EnsureRecommendedEquipmentButton();
            EnsureSkillButton();
            if(skillSettingsButton!=null)skillSettingsButton.onClick.AddListener(OpenSkills);
            if (compareButton != null)
            {
                favoriteButton.onClick.AddListener(ToggleFavorite);
                lockButton.onClick.AddListener(ToggleLock);
                sellButton.onClick.AddListener(OpenSellConfirmation);
                farmButton.onClick.AddListener(ToggleFarmRegistration);
                compareButton.onClick.AddListener(OpenComparison);
                renameButton.onClick.AddListener(OpenNicknameEditor);
                EdgeBackNavigation.Bind(cancelSellButton, transform, 30).onClick.AddListener(CloseSellConfirmation);
                confirmSellButton.onClick.AddListener(ConfirmSale);
                EdgeBackNavigation.Bind(familyCloseButton, transform, 30).onClick.AddListener(CloseFamilyTree);
                EdgeBackNavigation.Bind(nicknameCancelButton, transform, 30).onClick.AddListener(() => nicknamePanel.gameObject.SetActive(false));
                nicknameSaveButton.onClick.AddListener(SaveNickname);
                EdgeBackNavigation.Bind(comparisonCloseButton, transform, 30).onClick.AddListener(CloseComparison);
                comparisonPrevious.onClick.AddListener(() => { comparisonIndex--; RefreshComparison(); });
                comparisonNext.onClick.AddListener(() => { comparisonIndex++; RefreshComparison(); });
                comparisonLeftFavorite.onClick.AddListener(() => ToggleComparisonProtection(false, false));
                comparisonLeftLock.onClick.AddListener(() => ToggleComparisonProtection(false, true));
                comparisonRightFavorite.onClick.AddListener(() => ToggleComparisonProtection(true, false));
                comparisonRightLock.onClick.AddListener(() => ToggleComparisonProtection(true, true));
                comparisonLeftDetails.onClick.AddListener(() => OpenComparedDetail(false));
                comparisonRightDetails.onClick.AddListener(() => OpenComparedDetail(true));
            }
            EnsureProtectionControls();
            EnsureAppearanceButton();
            EnsureFamilyTreeButton();
            if (familyTreeButton != null) familyTreeButton.onClick.AddListener(OpenFamilyTree);
            if (equipmentInventoryButton != null)
                equipmentInventoryButton.onClick.AddListener(OpenEquipmentInventory);
            if (behaviorDropdown != null)
                behaviorDropdown.onValueChanged.AddListener(HandleBehaviorChanged);
            if (attackRangeToggle != null)
                attackRangeToggle.onValueChanged.AddListener(HandleAttackRangeChanged);

            if (closeButton != null)
                EdgeBackNavigation.Bind(closeButton, transform).onClick.AddListener(Hide);

            if (partyButton != null)
            {
                if (partyButton.targetGraphic is Image background)
                    defaultPartyButtonColor = background.color;
                partyButton.onClick.AddListener(ToggleParty);
            }

            if (individualValuesToggle != null)
            {
                individualValuesToggle.onValueChanged.AddListener(
                    HandleModeChanged);
            }
        }

        private void OnEnable()
        {
            SubscribeSkills();
            SubscribeParty();
            SubscribeEquipment();
        }

        private void OnDisable()
        {
            detailSheet?.HideImmediate();
            CloseAppearancePicker();
            RecommendedEquipmentUI.Hide(transform);
            CloseSellConfirmation();
            if(skillManager!=null)skillManager.Changed-=Refresh;
            UnsubscribeParty();
            UnsubscribeEquipment();
            CloseFamilyTree();
            CloseComparison();
            if (nicknamePanel != null) nicknamePanel.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (familyTreeButton != null) familyTreeButton.onClick.RemoveListener(OpenFamilyTree);
            if(skillManager!=null)skillManager.Changed-=Refresh;
            if(skillSettingsButton!=null)skillSettingsButton.onClick.RemoveListener(OpenSkills);
            UnsubscribeParty();
            UnsubscribeEquipment();
            if (equipmentInventoryButton != null)
                equipmentInventoryButton.onClick.RemoveListener(OpenEquipmentInventory);
            if (behaviorDropdown != null)
                behaviorDropdown.onValueChanged.RemoveListener(HandleBehaviorChanged);
            if (attackRangeToggle != null)
                attackRangeToggle.onValueChanged.RemoveListener(HandleAttackRangeChanged);

            if (closeButton != null)
                closeButton.onClick.RemoveListener(Hide);

            if (partyButton != null)
                partyButton.onClick.RemoveListener(ToggleParty);

            if (individualValuesToggle != null)
            {
                individualValuesToggle.onValueChanged.RemoveListener(
                    HandleModeChanged);
            }
        }

        public void Show(
            OwnedMonsterRecord record,
            MonsterCatalogSO monsterCatalog,
            bool showIvsInitially = false)
        {
            if (record == null)
                return;

            CloseSellConfirmation();
            CloseFamilyTree();
            CloseComparison();
            CloseAppearancePicker();
            if (nicknamePanel != null) nicknamePanel.gameObject.SetActive(false);
            RecommendedEquipmentUI.Hide(transform);
            selectedRecord = record;
            SubscribeSkills();
            SubscribeParty();
            catalog = monsterCatalog != null
                ? monsterCatalog
                : MonsterCatalogSO.Load();

            showIndividualValues = showIvsInitially;

            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
            SubscribeEquipment();
            EnsureBottomSheet();
            RestoreDetailFoldouts(showIvsInitially);

            if (individualValuesToggle != null)
            {
                individualValuesToggle.SetIsOnWithoutNotify(
                    showIndividualValues);
            }

            Refresh();
            if (detailSheet != null)
            {
                detailSheet.Title.text = readOnlyMode ? "モンスター情報" : "モンスター詳細";
                if (monsterNameText != null) detailSheet.Title.font = monsterNameText.font;
                LayoutBottomSheet();
                detailSheet.Show(sheetContentHeight, true);
            }
            MenuTutorialPanelUI.ShowOnce(readOnlyMode ? MenuTutorialId.MonsterPreview : MenuTutorialId.MonsterDetail, transform);
        }

        // Reuse the serialized controls and all of their existing handlers.
        // Only the old inline scroll's sections move; full-screen comparison,
        // family tree, nickname and sale confirmation stay independent siblings.
        private void EnsureBottomSheet()
        {
            if (detailSheet != null) return;
            Transform root = SafeAreaLayout.ContentRoot(transform);
            var originalScroll = root.Find("ScrollView")?.GetComponent<ScrollRect>();
            if (originalScroll == null || originalScroll.content == null) return;
            detailSheet = InventoryBottomSheet.Create(root, "MonsterDetailSheet", Hide, CanDismissSheet);

            while (originalScroll.content.childCount > 0)
            {
                Transform child = originalScroll.content.GetChild(0);
                child.SetParent(detailSheet.Content, false);
                if (child is RectTransform section) sheetSections.Add(section);
            }
            // Retain root-level party controls inside the identity card.
            Transform identity = monsterNameText != null ? monsterNameText.transform.parent : null;
            if (identity != null)
            {
                if (partyStatusText != null) partyStatusText.transform.SetParent(identity, false);
                if (partyButton != null) partyButton.transform.SetParent(identity, false);
            }
            BuildDetailFoldouts();
            originalScroll.gameObject.SetActive(false);
            Transform heading = root.Find("Heading");
            if (heading != null) heading.gameObject.SetActive(false);
            if (closeButton != null) closeButton.gameObject.SetActive(false);
            if (GetComponent<Image>() is Image originalBackdrop) originalBackdrop.enabled = false;
            sheetLayoutDirty = true;
        }

        private void BuildDetailFoldouts()
        {
            // Fallback to the original mode toggle if an external/custom
            // prefab has no normal statistics section.
            if (statsText == null || !(statsText.transform.parent is RectTransform statsSection) ||
                !sheetSections.Contains(statsSection)) return;
            usingDetailFoldouts = true;

            // Basic stats always stay on screen. IVs now get their own card
            // instead of replacing the currently displayed combat statistics.
            if (individualValuesToggle != null) individualValuesToggle.gameObject.SetActive(false);
            if (displayModeText != null) displayModeText.gameObject.SetActive(false);
            if (statsSection.Find("Header")?.GetComponent<TMP_Text>() is TMP_Text statsHeader)
                statsHeader.text = "基本ステータス";
            int insertion = sheetSections.IndexOf(statsSection) + 1;
            ivFoldout = CreateStandaloneFoldout("IndividualValuesAccordion", "個体値", insertion++);
            individualDetailText = InventoryUiFactory.Text(ivFoldout.Body, "IndividualValues",
                "", Vector2.zero, Vector2.zero, MonsterInventoryLayout.BodyFont);
            ApplyMonsterFont(individualDetailText);
            individualDetailText.richText = true;

            if (resistanceText != null && resistanceText.transform.IsChildOf(detailSheet.Content))
            {
                var resistance = WrapExistingSection(resistanceText.transform.parent, "属性耐性");
                if (resistance == null)
                {
                    resistance = CreateStandaloneFoldout("ResistanceAccordion", "属性耐性", insertion++);
                    resistanceText.transform.SetParent(resistance.Body, false);
                }
            }

            // Preserve the existing controls and handlers. Reuse the authored
            // cards for these groups rather than instantiate duplicate rows.
            WrapExistingSection(skillPointsText != null ? skillPointsText.transform.parent :
                learnedSkillsText != null ? learnedSkillsText.transform.parent : null, "スキル");
            var equipmentFoldout = WrapExistingSection(
                equipmentText != null ? equipmentText.transform.parent : null, "装備");
            if (equipmentFoldout != null) insertion = sheetSections.IndexOf(equipmentFoldout.Section) + 1;

            if (familyTreeButton != null && familyTreeButton.transform.IsChildOf(detailSheet.Content))
            {
                var family = CreateStandaloneFoldout("FamilyAccordion", "配合履歴・家系図", insertion);
                familySummaryText = InventoryUiFactory.Text(family.Body, "FamilySummary",
                    "", Vector2.zero, Vector2.zero, MonsterInventoryLayout.BodyFont);
                ApplyMonsterFont(familySummaryText);
                familyTreeButton.transform.SetParent(family.Body, false);
            }

            // Behavior and sale controls keep their existing read-only rules.
            // Only behavior gets a secondary foldout; protections stay visible.
            if (behaviorDropdown != null)
                WrapExistingSection(behaviorDropdown.transform.parent, "仲間の行動");
        }

        private DetailFoldout CreateStandaloneFoldout(string name, string title, int index)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = detailSheet.Content.gameObject.layer;
            var section = (RectTransform)go.transform;
            section.SetParent(detailSheet.Content, false);
            var background = go.GetComponent<Image>();
            background.color = new Color(.095f, .13f, .19f, .97f);
            background.raycastTarget = false;
            index = Mathf.Clamp(index, 0, sheetSections.Count);
            section.SetSiblingIndex(index);
            sheetSections.Insert(index, section);
            return CreateFoldout(section, title);
        }

        private DetailFoldout WrapExistingSection(Transform container, string title)
        {
            if (!(container is RectTransform section) || !sheetSections.Contains(section) ||
                (statsText != null && statsText.transform.parent == section) ||
                (monsterNameText != null && monsterNameText.transform.parent == section))
                return null;
            if (detailFoldouts.Exists(item => item.Section == section)) return null;

            sectionChildren.Clear();
            foreach (Transform child in section)
                if (child is RectTransform rect) sectionChildren.Add(rect);
            var foldout = CreateFoldout(section, title);
            foreach (var child in sectionChildren)
            {
                child.SetParent(foldout.Body, false);
                // Replaced by the large clickable heading; no duplicate heading.
                if (child.name == "Header") child.gameObject.SetActive(false);
            }
            sectionChildren.Clear();
            return foldout;
        }

        private DetailFoldout CreateFoldout(RectTransform section, string title)
        {
            var bodyObject = new GameObject("AccordionBody", typeof(RectTransform));
            bodyObject.layer = section.gameObject.layer;
            var body = (RectTransform)bodyObject.transform;
            body.SetParent(section, false);
            Button header = InventoryUiFactory.Button(section, "AccordionHeader",
                title + "  ▼", Vector2.zero, new Vector2(600f, 76f));
            var label = header.GetComponentInChildren<TMP_Text>(true);
            ApplyMonsterFont(label);
            header.gameObject.layer = section.gameObject.layer;
            label.gameObject.layer = section.gameObject.layer;
            var foldout = new DetailFoldout
            {
                Title = title, Section = section, Body = body,
                Header = header, Label = label
            };
            header.onClick.AddListener(() =>
            {
                if (detailSheet == null || !detailSheet.IsOpen || !CanDismissSheet()) return;
                SetDetailFoldout(foldout, !foldout.Expanded);
                // Do not reset the scroll on expansion. Clamp only if needed
                // after a collapse, as InventoryBottomSheet.RefreshHeight does.
                detailSheet.Scroll.StopMovement();
                sheetLayoutDirty = true;
            });
            detailFoldouts.Add(foldout);
            SetDetailFoldout(foldout, false);
            return foldout;
        }

        private void SetDetailFoldout(DetailFoldout foldout, bool expanded)
        {
            foldout.Expanded = expanded;
            if (foldout == ivFoldout) showIndividualValues = expanded;
            foldout.Body.gameObject.SetActive(expanded);
            UpdateDetailFoldoutLabel(foldout);
        }

        private void UpdateDetailFoldoutLabel(DetailFoldout foldout)
        {
            string title = foldout.Title;
            if (foldout == ivFoldout && selectedRecord != null)
            {
                int count = MonsterNameBadge.CountMax(selectedRecord.individualValues);
                if (count > 0) title += $"（MAX {count}項目）";
            }
            foldout.Label.text = title + (foldout.Expanded ? "  ▲" : "  ▼");
            if (foldout.Header.targetGraphic is Image image)
                image.color = foldout.Expanded
                    ? new Color(.22f, .37f, .44f, 1f)
                    : new Color(.16f, .25f, .33f, 1f);
        }

        private void RestoreDetailFoldouts(bool expandIvs)
        {
            if (!usingDetailFoldouts) return;

            // A reused detail panel remembers the player's section choices,
            // including explicitly closed sections, when moving between items
            // or closing/reopening the panel. The inventory's IV-view request
            // only opens the IV card on first use or when explicitly switched
            // from the status view; basic status is always visible.
            bool revealIvs = expandIvs &&
                (!detailFoldoutsInitialized || !previousInitialIvsRequest);
            foreach (var foldout in detailFoldouts)
                SetDetailFoldout(foldout, foldout.Expanded ||
                    (foldout == ivFoldout && revealIvs));

            detailFoldoutsInitialized = true;
            previousInitialIvsRequest = expandIvs;
            sheetLayoutDirty = true;
        }

        private float LayoutAccordion(DetailFoldout foldout, float width)
        {
            const float padding = 18f;
            float y = padding;
            float inner = Mathf.Max(200f, width - padding * 2f);
            y += MonsterInventoryLayout.Button(foldout.Header, padding, y, inner);
            foldout.Label.alignment = TextAlignmentOptions.MidlineLeft;
            if (foldout.Expanded)
            {
                float bodyHeight = LayoutDetailSection(foldout.Body, width);
                MonsterInventoryLayout.Place(foldout.Body, 0f, y, width, bodyHeight);
                y += bodyHeight;
            }
            return y + padding;
        }

        private bool CanDismissSheet()
        {
            Transform root = SafeAreaLayout.ContentRoot(transform);
            var feedback = root.Find("RecommendedEquipmentFeedback");
            return !(sellConfirmOverlay != null && sellConfirmOverlay.activeInHierarchy) &&
                !(familyTreePanel != null && familyTreePanel.gameObject.activeInHierarchy) &&
                !(comparisonPanel != null && comparisonPanel.gameObject.activeInHierarchy) &&
                !(nicknamePanel != null && nicknamePanel.gameObject.activeInHierarchy) &&
                !(appearancePanel != null && appearancePanel.gameObject.activeInHierarchy) &&
                !(feedback != null && feedback.gameObject.activeInHierarchy);
        }

        private void LateUpdate()
        {
            if (detailSheet == null || !detailSheet.IsOpen) return;
            float width = MonsterInventoryLayout.Width(detailSheet.Content);
            if (!sheetLayoutDirty && Mathf.Abs(width - sheetLayoutWidth) < .5f) return;
            float previousHeight = sheetContentHeight;
            LayoutBottomSheet();
            if (Mathf.Abs(previousHeight - sheetContentHeight) > .5f)
                detailSheet.RefreshHeight(sheetContentHeight);
        }

        private void LayoutBottomSheet()
        {
            if (detailSheet == null) return;
            sheetLayoutDirty = false;
            float width = MonsterInventoryLayout.Width(detailSheet.Content);
            sheetLayoutWidth = width;
            const float pad = 20f;
            float y = pad;
            foreach (RectTransform section in sheetSections)
            {
                if (section == null) continue;
                if (section.name == "CombatBehaviorSection" ||
                    (behaviorDropdown != null && behaviorDropdown.transform.IsChildOf(section)))
                    section.gameObject.SetActive(!readOnlyMode);
                if (!section.gameObject.activeSelf) continue;

                float sectionWidth = width - pad * 2f;
                DetailFoldout foldout = detailFoldouts.Find(item => item.Section == section);
                float height = foldout != null
                    ? LayoutAccordion(foldout, sectionWidth)
                    : LayoutDetailSection(section, sectionWidth);
                MonsterInventoryLayout.Place(section, pad, y, sectionWidth, height);
                y += height + 16f;
            }
            sheetContentHeight = Mathf.Max(80f, y + pad);
        }

        private float LayoutDetailSection(RectTransform section, float width)
        {
            const float padding = 18f, gap = 8f;
            float inner = Mathf.Max(200f, width - padding * 2f), y = padding;
            sectionChildren.Clear();
            foreach (Transform child in section)
                if (child is RectTransform rect && child.gameObject.activeSelf) sectionChildren.Add(rect);
            sectionChildren.Sort((a, b) =>
            {
                int rank = DetailOrder(a.name).CompareTo(DetailOrder(b.name));
                return rank != 0 ? rank : a.GetSiblingIndex().CompareTo(b.GetSiblingIndex());
            });

            // Identity is the only two-column block. Long titles and nicknames
            // wrap next to the icon, while the rest use the full width.
            bool identity = monsterNameText != null && monsterNameText.transform.parent == section;
            if (identity)
            {
                const float icon = 148f;
                if (monsterIcon != null && monsterIcon.transform.parent == section)
                    MonsterInventoryLayout.Place(monsterIcon.rectTransform, padding, y, icon, icon);
                float left = padding + icon + 18f, available = Mathf.Max(150f, inner - icon - 18f);
                float start = y;
                y += MonsterInventoryLayout.Text(monsterNameText, left, y, available, 40f) + gap;
                y += MonsterInventoryLayout.Text(levelText, left, y, available) + gap;
                y += MonsterInventoryLayout.Text(elementText, left, y, available) + gap;
                y = Mathf.Max(y, start + icon + gap);
            }

            foreach (var child in sectionChildren)
            {
                if (identity && (child == monsterIcon?.rectTransform ||
                    child == monsterNameText?.rectTransform || child == levelText?.rectTransform ||
                    child == elementText?.rectTransform)) continue;
                // The mode caption and checkbox form a single legible row.
                if (individualValuesToggle != null && child == individualValuesToggle.transform) continue;
                if (displayModeText != null && child == displayModeText.rectTransform &&
                    individualValuesToggle != null && individualValuesToggle.gameObject.activeSelf)
                {
                    float h = MonsterInventoryLayout.Text(displayModeText, padding, y, inner - 86f, 32f);
                    h = Mathf.Max(60f, h);
                    MonsterInventoryLayout.Place((RectTransform)individualValuesToggle.transform,
                        padding + inner - 72f, y, 72f, h);
                    y += h + gap;
                    continue;
                }

                float hgt;
                if (child.TryGetComponent(out Button button))
                    hgt = MonsterInventoryLayout.Button(button, padding, y, inner);
                else if (child.TryGetComponent(out TMP_Dropdown dropdown))
                    hgt = MonsterInventoryLayout.Dropdown(dropdown, padding, y, inner);
                else if (child.TryGetComponent(out Toggle toggle))
                {
                    var label = toggle.GetComponentInChildren<TMP_Text>(true);
                    MonsterInventoryLayout.Style(label, MonsterInventoryLayout.ButtonFont, TextAlignmentOptions.MidlineLeft);
                    hgt = Mathf.Max(64f, MonsterInventoryLayout.Measure(label, inner - 80f, 52f) + 12f);
                    MonsterInventoryLayout.Place(child, padding, y, inner, hgt);
                    if (label != null) MonsterInventoryLayout.Stretch(label.rectTransform, 72f, 6f, 8f, 6f);
                }
                else if (child.TryGetComponent(out TMP_Text text))
                    hgt = MonsterInventoryLayout.Text(text, padding, y, inner, child.name == "Header" ? 40f : 36f);
                else
                {
                    hgt = Mathf.Max(60f, child.rect.height);
                    MonsterInventoryLayout.Place(child, padding, y, inner, hgt);
                }
                if (hgt > 0f) y += hgt + gap;
            }
            return y + padding;
        }

        private static int DetailOrder(string name)
        {
            switch (name)
            {
                case "Header": return 0;
                case "MonsterIcon": return 1;
                case "MonsterName": return 2;
                case "Level": return 3;
                case "Element": return 4;
                case "Experience": return 5;
                case "Intimacy": return 6;
                case "TitleDescription": return 7;
                case "PartyStatusText": return 8;
                case "PartyActionButton": return 9;
                case "AppearanceButton": return 10;
                case "FamilySummary": return 9;
                case "OpenFamilyTree": return 10;
                case "DisplayModeText": return 11;
                case "IndividualValuesToggle": return 12;
                case "StatsOrIV": return 13;
                case "ResistanceText": return 14;
                case "DropBonusText": return 15;
                case "SkillPointsText": return 16;
                case "LearnedSkillsText": return 17;
                case "OpenSkillSettings": return 18;
                case "EquipmentText": return 19;
                case "OpenEquipmentInventory": return 20;
                case "RecommendedEquipment": return 21;
                case "CombatBehaviorDropdown": return 22;
                case "AttackRangeToggle": return 23;
                case "FavoriteButton": return 24;
                case "LockButton": return 25;
                case "FarmRegistration": return 26;
                case "CompareSameSpecies": return 27;
                case "RenameMonster": return 28;
                case "SaleStatus": return 29;
                case "SellMonsterButton": return 30;
                default: return 100;
            }
        }

        private void CloseSellConfirmation()
        {
            pendingSaleId = null;
            if (sellConfirmOverlay != null)
                sellConfirmOverlay.SetActive(false);
        }

        public void Hide()
        {
            detailSheet?.HideImmediate();
            CloseSellConfirmation();
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        public void Refresh()
        {
            if (selectedRecord == null)
                return;

            if (comparisonPanel != null && comparisonPanel.gameObject.activeSelf)
                RefreshComparison();

            MonsterSO monster = catalog != null
                ? catalog.GetMonster(selectedRecord.monsterId)
                : null;

            TitleSO title = catalog != null
                ? catalog.GetTitle(selectedRecord.titleId)
                : null;

            string monsterName = monster != null &&
                !string.IsNullOrWhiteSpace(monster.displayName)
                ? monster.displayName
                : selectedRecord.monsterId;

            string titleName = title != null
                ? (!string.IsNullOrWhiteSpace(title.displayName)
                    ? title.displayName
                    : title.titleId)
                : string.Empty;

            if (monsterNameText != null) monsterNameText.richText = true;
            SetText(monsterNameText,
                (title != null ? "《" + titleName + "》" : "") +
                MonsterNameBadge.Format(selectedRecord, monsterName));

            if (monsterIcon != null)
            {
                monsterIcon.sprite = MonsterAppearance.Portrait(selectedRecord, catalog);
                monsterIcon.enabled = monsterIcon.sprite != null;
                monsterIcon.raycastTarget = false;
            }

            if (appearanceButton != null)
            {
                var visualSpecies = MonsterAppearance.Resolve(selectedRecord, catalog);
                bool changed = visualSpecies != null && visualSpecies != monster;
                SetText(appearanceButton.GetComponentInChildren<TMP_Text>(),
                    changed ? "外見：" + (visualSpecies.displayName ?? visualSpecies.monsterId) + "（変更）"
                            : "外見を変更");
                appearanceButton.gameObject.SetActive(!readOnlyMode);
                appearanceButton.interactable = !readOnlyMode && monsterManager != null &&
                    monsterManager.FindOwnedMonster(selectedRecord.uniqueId) == selectedRecord;
            }

            SetText(levelText,
                "Lv." + Mathf.Max(1, selectedRecord.level));

            string elementName = monster != null
                ? GetElementName(monster.baseStats != null
                    ? monster.baseStats.element
                    : ElementType.None)
                : "不明";

            string attackTypeName = monster == null
                ? "不明"
                : (monster.attackType == MonsterAttackType.Ranged
                    ? "遠距離型"
                    : "近距離型");

            // Keep the existing top-row Element TMP reference.
            // This avoids breaking previously generated/customized prefabs.
            SetText(elementText,
                elementName + "属性｜" + attackTypeName);

            long requiredExp =
                ExperienceProgression.RequiredExperience(selectedRecord.level, true);
            SetText(experienceText,
                requiredExp > 0L
                    ? "EXP: " + selectedRecord.experience.ToString("N0") +
                      " / " + requiredExp.ToString("N0")
                    : "EXP: MAX");

            int affectionLevel = MonsterIntimacyBalance.GetLevelFromTotalKills(
                selectedRecord.intimacyKills);
            float affectionPercent = MonsterIntimacyBalance.GetPowerPercent(
                monster, affectionLevel);
            int neededKills = affectionLevel < MonsterIntimacyBalance.MaxLevel
                ? MonsterIntimacyBalance.GetRequiredKillsForNextLevel(affectionLevel)
                : 0;
            int currentKills = MonsterIntimacyBalance.GetKillsWithinLevel(
                selectedRecord.intimacyKills);
            SetText(intimacyText,
                "親密度 Lv." + affectionLevel + "/10（能力" +
                affectionPercent.ToString("0.#") + "%／初期" +
                MonsterIntimacyBalance.GetStartingPercent(monster) +
                "%） " + (affectionLevel >= MonsterIntimacyBalance.MaxLevel
                    ? "MAX" : "討伐 " + currentKills + "/" + neededKills));

            SetText(titleDescriptionText, title != null
                ? (!string.IsNullOrWhiteSpace(title.description)
                    ? "称号効果: " + title.description
                    : "称号: " + titleName)
                : "称号: なし");

            CharacterStats stats = monster != null
                ? StatCalculator.CalculateOwnedMonsterStats(
                    monster, selectedRecord, title, GetEquippedModifiers(),
                    isFieldParty: monsterManager != null && monsterManager.PartyMonsterUniqueIds.Contains(selectedRecord.uniqueId))
                : null;

            // Drop-rate bonus is a shared additive stat (not an
            // equipment-specific drop chance). Show it in both display modes.
            string statLines = showIndividualValues && !usingDetailFoldouts
                ? FormatIndividualValues(selectedRecord.individualValues)
                : FormatStats(stats);

            SetText(statsText,
                statLines + FormatDropRateBonus(stats));

            string displayMode = showIndividualValues ? "表示: 個体値" : "表示: ステータス";
            int maxIvCount = MonsterNameBadge.CountMax(selectedRecord.individualValues);
            SetText(displayModeText, maxIvCount > 0
                ? displayMode + $"　個体値MAX：{maxIvCount}項目"
                : displayMode);
            if (usingDetailFoldouts)
            {
                SetText(individualDetailText, FormatIndividualValues(selectedRecord.individualValues));
                if (ivFoldout != null) UpdateDetailFoldoutLabel(ivFoldout);
                if (familySummaryText != null)
                {
                    string first = FamilyParentName(0);
                    string second = FamilyParentName(1);
                    SetText(familySummaryText, "親A: " + first + "\n親B: " + second);
                }
            }

            SetText(resistanceText, stats != null
                ? FormatResistances(stats.resistances)
                : "モンスターデータなし");

            // Legacy separately positioned field is kept for old
            // prefab references but no longer duplicates the bonus.
            SetText(dropBonusText, string.Empty);

            SetText(skillPointsText,
                "スキルポイント: " + selectedRecord.skillPoints +
                "  (使用済み: " + selectedRecord.spentSkillPoints + ")");

            SetText(learnedSkillsText,
                FormatLearnedSkills(monster, selectedRecord));

            SetText(equipmentText,
                FormatEquipment(selectedRecord));

            RefreshPartyControls();
            RefreshBehaviorDropdown();
            RefreshAttackRangeToggle();
            RefreshProtectionControls();
            sheetLayoutDirty = true;
        }

        private string FamilyParentName(int index)
        {
            string id = selectedRecord.GetAncestor(index)?.monsterId;
            if (string.IsNullOrWhiteSpace(id)) return "記録なし";
            return EncyclopediaContent.Name(catalog != null ? catalog.GetMonster(id)?.displayName : null, id);
        }

        private EquipmentManager equipmentManager;

        private System.Collections.Generic.List<StatPercentageModifiers>
            GetEquippedModifiers()
        {
            if (equipmentManager == null)
                equipmentManager = FindFirstObjectByType<EquipmentManager>();
            return equipmentManager != null && selectedRecord != null
                ? equipmentManager.GetEquippedModifiers(
                    selectedRecord.equippedItemUniqueIds) : null;
        }

        private void SubscribeEquipment()
        {
            if (equipmentManager == null)
                equipmentManager = FindFirstObjectByType<EquipmentManager>();
            if (equipmentManager != null)
            {
                equipmentManager.EquipmentChanged -= HandleEquipmentChanged;
                equipmentManager.EquipmentChanged += HandleEquipmentChanged;
            }
        }

        private void UnsubscribeEquipment()
        {
            if (equipmentManager != null)
                equipmentManager.EquipmentChanged -= HandleEquipmentChanged;
        }

        private void HandleEquipmentChanged()
        {
            if (isActiveAndEnabled && selectedRecord != null)
                Refresh();
        }

        private void OpenEquipmentInventory()
        {
            if (readOnlyMode || selectedRecord == null) return;
            EquipmentInventoryUI inventory =
                FindFirstObjectByType<EquipmentInventoryUI>(
                    FindObjectsInactive.Include);
            if (inventory != null)
                inventory.OpenForMonster(selectedRecord);
            else
                Debug.LogWarning(
                    "[OwnedMonsterDetailUI] 装備インベントリを設置してください。" +
                    "「MixMaster/UI/装備インベントリを作成・接続」を実行します。", this);
        }

        private void SubscribeSkills()
        {
            if(skillManager!=null)skillManager.Changed-=Refresh;
            skillManager=SkillProgressionManager.Instance;
            if(skillManager!=null)skillManager.Changed+=Refresh;
        }
        public void OpenSkills()
        {
            if(readOnlyMode||selectedRecord==null)return;
            if(!SkillScreenUI.OpenForOwner(selectedRecord.uniqueId))Debug.LogWarning("[OwnedMonsterDetailUI] 所持モンスターのスキル設定を開けません。",this);
        }
        private void EnsureSkillButton()
        {
            if(skillSettingsButton!=null)return;
            var section=learnedSkillsText!=null?learnedSkillsText.transform.parent:SafeAreaLayout.ContentRoot(transform).Find("ScrollView/Viewport/Content/Skills");
            if(section==null)return;
            var existing=section.Find("OpenSkillSettings");
            skillSettingsButton=existing!=null?existing.GetComponent<Button>():InventoryUiFactory.Button(section,"OpenSkillSettings","スキル設定",new Vector2(660f,-10f),new Vector2(190f,48f));
            skillSettingsButton.gameObject.SetActive(!readOnlyMode);
        }
        public void SetSkillSettingsButton(Button button) => skillSettingsButton=button;
        private void EnsureFamilyTreeButton()
        {
            if (familyTreeButton != null || monsterNameText == null) return;
            Transform identity = monsterNameText.transform.parent;
            familyTreeButton = InventoryUiFactory.Button(identity, "OpenFamilyTree", "家系図",
                new Vector2(680f, -78f), new Vector2(170f, 46f));
            familyTreeButton.GetComponentInChildren<TMP_Text>().font = monsterNameText.font;
        }

        public void OpenFamilyTree()
        {
            if (selectedRecord == null) return;
            if (familyTreePanel == null) BuildFamilyTree();
            SetFamilyNode(0, selectedRecord.monsterId, selectedRecord);
            for (int i = 0; i < 6; i++)
                SetFamilyNode(i + 1, selectedRecord.GetAncestor(i)?.monsterId);
            familyTreePanel.SetAsLastSibling();
            familyTreePanel.gameObject.SetActive(true);
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.FamilyTree, familyTreePanel);
        }

        private void CloseFamilyTree()
        {
            if (familyTreePanel != null) familyTreePanel.gameObject.SetActive(false);
        }

        private void BuildFamilyTree()
        {
            familyTreePanel = FamilyImage(SafeAreaLayout.ContentRoot(transform), "FamilyTreePanel",
                Vector2.zero, Vector2.one, new Color(.035f, .05f, .09f, .99f)).rectTransform;
            familyTreePanel.GetComponent<Image>().raycastTarget = true;
            FamilyText(familyTreePanel, "Heading", "家系図", new Vector2(.18f, .88f), new Vector2(.82f, .98f), 38f);
            Button close = InventoryUiFactory.Button(familyTreePanel, "Close", "閉じる", Vector2.zero, Vector2.zero);
            FamilyBounds((RectTransform)close.transform, new Vector2(.25f, .04f), new Vector2(.75f, .13f));
            if (monsterNameText != null) close.GetComponentInChildren<TMP_Text>().font = monsterNameText.font;
            EdgeBackNavigation.Bind(close, transform, 30).onClick.AddListener(CloseFamilyTree);

            FamilyBranch(.25f, .75f, .68f, .61f);
            FamilyBranch(.14f, .36f, .41f, .34f);
            FamilyBranch(.64f, .86f, .41f, .34f);
            CreateFamilyNode(0, "本人", .5f, .68f, .87f);
            CreateFamilyNode(1, "親A", .25f, .41f, .61f);
            CreateFamilyNode(2, "親B", .75f, .41f, .61f);
            for (int i = 0; i < 4; i++)
                CreateFamilyNode(i + 3, i < 2 ? "親Aの親 " + (i + 1) : "親Bの親 " + (i - 1),
                    i < 2 ? .14f + .22f * i : .64f + .22f * (i - 2), .14f, .34f);
        }

        private void FamilyBranch(float left, float right, float top, float bottom)
        {
            var color = new Color(.46f, .57f, .72f);
            float middle = (left + right) / 2f;
            float split = (top + bottom) / 2f;
            FamilyImage(familyTreePanel, "Branch", new Vector2(left, split - .001f), new Vector2(right, split + .001f), color);
            FamilyImage(familyTreePanel, "Stem", new Vector2(middle - .001f, split), new Vector2(middle + .001f, top), color);
            FamilyImage(familyTreePanel, "Left", new Vector2(left - .001f, bottom), new Vector2(left + .001f, split), color);
            FamilyImage(familyTreePanel, "Right", new Vector2(right - .001f, bottom), new Vector2(right + .001f, split), color);
        }

        private void CreateFamilyNode(int index, string relation, float x, float bottom, float top)
        {
            Transform node = FamilyImage(familyTreePanel, relation,
                new Vector2(x - .103f, bottom), new Vector2(x + .103f, top),
                new Color(.11f, .17f, .25f)).transform;
            FamilyText(node, "Relation", relation, new Vector2(.03f, .79f), new Vector2(.97f, .98f), 23f);
            familyIcons[index] = FamilyImage(node, "Icon", new Vector2(.12f, .28f), new Vector2(.88f, .78f), Color.white);
            familyIcons[index].preserveAspect = true;
            familyNames[index] = FamilyText(node, "Name", "", new Vector2(.03f, .03f), new Vector2(.97f, .28f), 24f);
        }

        private void SetFamilyNode(int index, string monsterId, OwnedMonsterRecord individual = null)
        {
            bool known = !string.IsNullOrWhiteSpace(monsterId);
            MonsterSO species = known && catalog != null ? catalog.GetMonster(monsterId) : null;
            familyIcons[index].sprite = species != null ? (species.icon != null ? species.icon : species.sprite) : null;
            familyIcons[index].enabled = familyIcons[index].sprite != null;
            familyNames[index].richText = individual != null;
            familyNames[index].text = known
                ? MonsterNameBadge.Format(individual, EncyclopediaContent.Name(species?.displayName, monsterId))
                : "記録なし";
        }

        private TMP_Text FamilyText(Transform parent, string name, string value, Vector2 min, Vector2 max, float size)
        {
            TMP_Text label = InventoryUiFactory.Text(parent, name, value, Vector2.zero, Vector2.zero, size);
            if (monsterNameText != null) label.font = monsterNameText.font;
            label.alignment = TextAlignmentOptions.Center;
            label.richText = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            FamilyBounds(label.rectTransform, min, max);
            return label;
        }

        private static Image FamilyImage(Transform parent, string name, Vector2 min, Vector2 max, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            FamilyBounds(image.rectTransform, min, max);
            return image;
        }

        private static void FamilyBounds(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private void EnsureEquipmentButton()
        {
            if (equipmentInventoryButton != null) return;
            Transform area = SafeAreaLayout.ContentRoot(transform).Find(
                "ScrollView/Viewport/Content/Equipment");
            if (area == null) return;

            Transform existing = area.Find("OpenEquipmentInventory");
            if (existing != null)
            {
                equipmentInventoryButton = existing.GetComponent<Button>();
                return;
            }

            equipmentInventoryButton = InventoryUiFactory.Button(
                area, "OpenEquipmentInventory", "装備変更",
                new Vector2(680f, -10f), new Vector2(180f, 48f));
        }

        private void EnsureRecommendedEquipmentButton()
        {
            if (recommendedEquipmentButton != null || equipmentText == null) return;
            var section = equipmentText.transform.parent;
            if (section.Find("Header") is RectTransform heading && heading.sizeDelta.x > 360f)
                heading.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 360f);
            recommendedEquipmentButton = RecommendedEquipmentUI.Button(section,
                "RecommendedEquipment", "おすすめ装備", new Vector2(390f, -10f),
                new Vector2(235f, 48f), equipmentText, EquipRecommended);
            recommendedEquipmentButton.gameObject.SetActive(!readOnlyMode);
        }

        private void EquipRecommended()
        {
            if (readOnlyMode || selectedRecord == null) return;
            if (equipmentManager == null) equipmentManager = FindFirstObjectByType<EquipmentManager>();
            string message = "装備データを取得できません。";
            if (equipmentManager != null)
                equipmentManager.EquipRecommendedMonster(selectedRecord.uniqueId, out message);
            RecommendedEquipmentUI.Show(transform, equipmentText, message);
        }

        private void HandleBehaviorChanged(int selectedIndex)
        {
            if (readOnlyMode || selectedRecord == null)
                return;

            SubscribeParty();
            if (monsterManager == null)
                return;

            MonsterCombatBehavior behavior;
            switch (selectedIndex)
            {
                case 0: behavior = MonsterCombatBehavior.HostileEnemies; break;
                case 2: behavior = MonsterCombatBehavior.AutoHunt; break;
                case 3: behavior = MonsterCombatBehavior.NoAttack; break;
                case 4: behavior = MonsterCombatBehavior.OwnAttackRange; break;
                default: behavior = MonsterCombatBehavior.PlayerAttackRange; break;
            }
            monsterManager.SetMonsterCombatBehavior(selectedRecord.uniqueId, behavior);
            FindFirstObjectByType<SaveManager>()?.SaveGame();
        }

        private void HandleAttackRangeChanged(bool visible)
        {
            if (readOnlyMode || selectedRecord == null) return;
            SubscribeParty();
            if (monsterManager == null) return;
            if (monsterManager.SetMonsterAttackRangeVisible(selectedRecord.uniqueId, visible))
                FindFirstObjectByType<SaveManager>()?.SaveGame();
            RefreshAttackRangeToggle();
        }

        private void RefreshAttackRangeToggle()
        {
            if (attackRangeToggle == null) return;
            // Global display settings supersede the old individual switch.
            // Keep the serialized control/record for older scenes and saves.
            if (DisplaySettingsManager.Instance != null)
            {
                attackRangeToggle.gameObject.SetActive(false);
                return;
            }
            attackRangeToggle.interactable = !readOnlyMode && selectedRecord != null &&
                monsterManager != null && monsterManager.FindOwnedMonster(selectedRecord.uniqueId) != null;
            attackRangeToggle.SetIsOnWithoutNotify(selectedRecord != null && !selectedRecord.hideAttackRange);
        }

        public void BuildCombatControls()
        {
            EnsureBehaviorDropdown();
            if (attackRangeToggle != null || behaviorDropdown == null) return;
            Transform section = behaviorDropdown.transform.parent;
            Transform existing = section.Find("AttackRangeToggle");
            if (existing != null)
            {
                attackRangeToggle = existing.GetComponent<Toggle>();
                return;
            }
            RectTransform sectionRect = section as RectTransform;
            LayoutElement layout = section.GetComponent<LayoutElement>();
            if (sectionRect != null)
                sectionRect.sizeDelta = new Vector2(sectionRect.sizeDelta.x, 216f);
            if (layout != null) layout.minHeight = layout.preferredHeight = 216f;

            var toggleObject = new GameObject("AttackRangeToggle", typeof(RectTransform), typeof(Toggle));
            toggleObject.transform.SetParent(section, false);
            RectTransform toggleRect = toggleObject.GetComponent<RectTransform>();
            SetTopLeft(toggleRect, new Vector2(16f, -142f), new Vector2(840f, 54f));
            var backgroundObject = new GameObject("Background", typeof(RectTransform), typeof(Image));
            backgroundObject.transform.SetParent(toggleRect, false);
            RectTransform background = backgroundObject.GetComponent<RectTransform>();
            SetTopLeft(background, Vector2.zero, new Vector2(50f, 50f));
            Image backgroundImage = backgroundObject.GetComponent<Image>();
            backgroundImage.color = new Color(0.2f, 0.26f, 0.35f, 1f);
            var markObject = new GameObject("Checkmark", typeof(RectTransform), typeof(Image));
            markObject.transform.SetParent(background, false);
            SetTopLeft(markObject.GetComponent<RectTransform>(), new Vector2(8f, -8f), new Vector2(34f, 34f));
            Image mark = markObject.GetComponent<Image>();
            mark.color = new Color(0.35f, 0.9f, 0.65f, 1f);
            mark.raycastTarget = false;
            TextMeshProUGUI label = CreateBehaviorText(toggleRect, "Label", "攻撃範囲を表示",
                new Vector2(68f, -5f), new Vector2(740f, 44f), 25f);
            label.raycastTarget = true;
            attackRangeToggle = toggleObject.GetComponent<Toggle>();
            attackRangeToggle.targetGraphic = backgroundImage;
            attackRangeToggle.graphic = mark;
            attackRangeToggle.SetIsOnWithoutNotify(true);
        }

        private void RefreshBehaviorDropdown()
        {
            if (behaviorDropdown == null)
                return;

            int selectedIndex = 1; // Default: player attack range.
            if (selectedRecord != null)
            {
                switch (selectedRecord.combatBehavior)
                {
                    case MonsterCombatBehavior.HostileEnemies: selectedIndex = 0; break;
                    case MonsterCombatBehavior.AutoHunt: selectedIndex = 2; break;
                    case MonsterCombatBehavior.NoAttack: selectedIndex = 3; break;
                    case MonsterCombatBehavior.OwnAttackRange: selectedIndex = 4; break;
                }
            }
            behaviorDropdown.SetValueWithoutNotify(selectedIndex);
        }

        private void EnsureBehaviorDropdown()
        {
            if (behaviorDropdown == null)
            {
                behaviorDropdown = GetComponentInChildren<TMP_Dropdown>(true);
            }

            if (behaviorDropdown == null)
                behaviorDropdown = CreateBehaviorDropdown();

            if (behaviorDropdown == null)
                return;

            // Also repair old/prefab-assigned dropdowns, not only runtime
            // generated ones. All five options should remain visible without
            // a scrollbar.
            if (behaviorDropdown.template != null)
            {
                Vector2 size = behaviorDropdown.template.sizeDelta;
                size.y = Mathf.Max(size.y, 280f);
                behaviorDropdown.template.sizeDelta = size;
                ScrollRect existingScroll =
                    behaviorDropdown.template.GetComponent<ScrollRect>();
                if (existingScroll != null)
                {
                    existingScroll.vertical = true;
                    existingScroll.horizontal = false;
                    existingScroll.inertia = false;
                    existingScroll.scrollSensitivity = 32f;
                    existingScroll.movementType = ScrollRect.MovementType.Clamped;
                }
            }

            behaviorDropdown.ClearOptions();
            behaviorDropdown.AddOptions(new System.Collections.Generic.List<string>
            {
                "敵対した敵を攻撃",
                "プレイヤーの攻撃範囲内の敵を攻撃",
                "自動狩りモード（マップ全体）",
                "攻撃しない",
                "自身の攻撃範囲内の敵を攻撃"
            });
            // Default displayed option is the player attack-range behavior.
            behaviorDropdown.SetValueWithoutNotify(1);
        }

        private TMP_Dropdown CreateBehaviorDropdown()
        {
            Transform content = SafeAreaLayout.ContentRoot(transform).Find("ScrollView/Viewport/Content");
            if (content == null)
            {
                Debug.LogWarning(
                    "[OwnedMonsterDetailUI] 行動選択を生成するスクロールContentがありません。", this);
                return null;
            }

            GameObject sectionObject = new GameObject(
                "CombatBehaviorSection",
                typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            sectionObject.transform.SetParent(content, false);
            RectTransform section = sectionObject.GetComponent<RectTransform>();
            section.sizeDelta = new Vector2(900f, 150f);
            LayoutElement layout = sectionObject.GetComponent<LayoutElement>();
            layout.preferredHeight = 150f;
            layout.minHeight = 150f;
            sectionObject.GetComponent<Image>().color =
                new Color(0.095f, 0.13f, 0.19f, 0.97f);
            sectionObject.GetComponent<Image>().raycastTarget = false;

            TextMeshProUGUI header = CreateBehaviorText(
                section, "Header", "仲間の行動",
                new Vector2(16f, -10f), new Vector2(750f, 40f), 28f);

            GameObject dropdownObject = new GameObject(
                "CombatBehaviorDropdown",
                typeof(RectTransform), typeof(Image), typeof(TMP_Dropdown));
            dropdownObject.transform.SetParent(section, false);
            RectTransform rect = dropdownObject.GetComponent<RectTransform>();
            SetTopLeft(rect, new Vector2(16f, -60f), new Vector2(840f, 60f));
            dropdownObject.GetComponent<Image>().color =
                new Color(0.20f, 0.26f, 0.35f, 1f);
            TMP_Dropdown dropdown = dropdownObject.GetComponent<TMP_Dropdown>();

            TextMeshProUGUI caption = CreateBehaviorText(
                rect, "Label", string.Empty,
                new Vector2(18f, -9f), new Vector2(790f, 45f), 24f);
            caption.alignment = TextAlignmentOptions.MidlineLeft;
            dropdown.captionText = caption;

            // TMP_Dropdown needs a fully configured template, with ScrollRect,
            // masked viewport and an item Toggle to clone for every option.
            GameObject templateObject = new GameObject(
                "Template", typeof(RectTransform),
                typeof(Image), typeof(ScrollRect));
            templateObject.transform.SetParent(rect, false);
            RectTransform template = templateObject.GetComponent<RectTransform>();
            template.anchorMin = Vector2.zero;
            template.anchorMax = new Vector2(1f, 0f);
            template.pivot = new Vector2(0.5f, 1f);
            template.anchoredPosition = Vector2.zero;
            template.sizeDelta = new Vector2(0f, 280f);
            templateObject.GetComponent<Image>().color =
                new Color(0.12f, 0.16f, 0.22f, 1f);

            GameObject viewportObject = new GameObject(
                "Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportObject.transform.SetParent(template, false);
            RectTransform viewport = viewportObject.GetComponent<RectTransform>();
            StretchBehaviorRect(viewport);
            viewportObject.GetComponent<Image>().color = Color.white;
            viewportObject.GetComponent<Mask>().showMaskGraphic = false;

            GameObject contentObject = new GameObject(
                "Content", typeof(RectTransform));
            contentObject.transform.SetParent(viewport, false);
            RectTransform itemContent = contentObject.GetComponent<RectTransform>();
            itemContent.anchorMin = new Vector2(0f, 1f);
            itemContent.anchorMax = Vector2.one;
            itemContent.pivot = new Vector2(0.5f, 1f);
            itemContent.sizeDelta = new Vector2(0f, 275f);
            itemContent.anchoredPosition = Vector2.zero;

            GameObject itemObject = new GameObject(
                "Item", typeof(RectTransform),
                typeof(Image), typeof(Toggle));
            itemObject.transform.SetParent(itemContent, false);
            RectTransform itemRect = itemObject.GetComponent<RectTransform>();
            itemRect.anchorMin = new Vector2(0f, 1f);
            itemRect.anchorMax = new Vector2(1f, 1f);
            itemRect.pivot = new Vector2(0.5f, 1f);
            itemRect.anchoredPosition = new Vector2(0f, -27.5f);
            itemRect.sizeDelta = new Vector2(0f, 55f);
            Image itemImage = itemObject.GetComponent<Image>();
            itemImage.color = new Color(0.18f, 0.22f, 0.31f, 1f);
            Toggle toggle = itemObject.GetComponent<Toggle>();
            toggle.targetGraphic = itemImage;
            toggle.isOn = true;

            TextMeshProUGUI itemText = CreateBehaviorText(
                itemRect, "Item Label", "行動",
                new Vector2(18f, -6f), new Vector2(790f, 44f), 23f);
            itemText.alignment = TextAlignmentOptions.MidlineLeft;
            dropdown.itemText = itemText;

            ScrollRect scroller = templateObject.GetComponent<ScrollRect>();
            scroller.viewport = viewport;
            scroller.content = itemContent;
            scroller.horizontal = false;
            // Keep the last option reachable even when the viewport or font size is adjusted.
            scroller.vertical = true;
            scroller.inertia = false;
            scroller.scrollSensitivity = 32f;
            scroller.movementType = ScrollRect.MovementType.Clamped;

            dropdown.template = template;
            ScrollViewLayout.Prepare(scroller);
            templateObject.SetActive(false);
            return dropdown;
        }

        private static TextMeshProUGUI CreateBehaviorText(
            Transform parent, string name, string value,
            Vector2 position, Vector2 size, float fontSize)
        {
            GameObject go = new GameObject(
                name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            SetTopLeft(go.GetComponent<RectTransform>(), position, size);
            TextMeshProUGUI result = go.GetComponent<TextMeshProUGUI>();
            result.text = value;
            result.fontSize = fontSize;
            result.color = Color.white;
            result.raycastTarget = false;
            return result;
        }

        private static void SetTopLeft(
            RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = rect.anchorMin;
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void StretchBehaviorRect(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private void SubscribeParty()
        {
            if (monsterManager == null)
                monsterManager = FindFirstObjectByType<MonsterManager>();

            if (monsterManager == null || partySubscribed)
                return;

            monsterManager.PartyChanged += HandlePartyChanged;
            monsterManager.FarmChanged += RefreshFarmControl;
            monsterManager.MonsterProtectionChanged += HandleProtectionChanged;
            monsterManager.MonsterSold += HandleMonsterSold;
            monsterManager.MonstersBulkSold += HandleMonstersBulkSold;
            monsterManager.MonsterExperienceChanged += HandleExperienceChanged;
            monsterManager.MonsterIntimacyLeveledUp += HandleExperienceChanged;
            monsterManager.MonsterIntimacyChanged += HandleExperienceChanged;
            monsterManager.MonsterAttackRangeDisplayChanged += HandleAttackRangeDisplayChanged;
            monsterManager.MonsterBehaviorChanged += HandleBehaviorSettingChanged;
            partySubscribed = true;
        }

        private void UnsubscribeParty()
        {
            if (!partySubscribed)
                return;

            if (monsterManager != null)
            {
                monsterManager.PartyChanged -= HandlePartyChanged;
                monsterManager.FarmChanged -= RefreshFarmControl;
                monsterManager.MonsterProtectionChanged -= HandleProtectionChanged;
                monsterManager.MonsterSold -= HandleMonsterSold;
                monsterManager.MonstersBulkSold -= HandleMonstersBulkSold;
                monsterManager.MonsterExperienceChanged -= HandleExperienceChanged;
                monsterManager.MonsterIntimacyLeveledUp -= HandleExperienceChanged;
                monsterManager.MonsterIntimacyChanged -= HandleExperienceChanged;
                monsterManager.MonsterAttackRangeDisplayChanged -= HandleAttackRangeDisplayChanged;
                monsterManager.MonsterBehaviorChanged -= HandleBehaviorSettingChanged;
            }

            partySubscribed = false;
        }

        private void HandlePartyChanged()
        {
            RefreshPartyControls();
            RefreshProtectionControls();
        }

        private void HandleAttackRangeDisplayChanged(OwnedMonsterRecord record)
        {
            if (record == selectedRecord) RefreshAttackRangeToggle();
        }

        private void HandleBehaviorSettingChanged(OwnedMonsterRecord record)
        {
            if (record == selectedRecord) RefreshBehaviorDropdown();
        }

        private void HandleProtectionChanged(OwnedMonsterRecord record)
        {
            if (selectedRecord != null && record != null &&
                selectedRecord.uniqueId == record.uniqueId)
                RefreshProtectionControls();
            if (comparisonPanel != null && comparisonPanel.gameObject.activeSelf)
                RefreshComparisonProtection();
        }

        private void HandleMonstersBulkSold()
        {
            if (selectedRecord != null &&
                monsterManager.FindOwnedMonster(selectedRecord.uniqueId) != selectedRecord)
                HandleMonsterSold(selectedRecord.uniqueId);
            else
            {
                RefreshFarmControl();
                if (comparisonPanel != null && comparisonPanel.gameObject.activeSelf)
                    RefreshComparison();
            }
        }

        private void HandleMonsterSold(string uniqueId)
        {
            if (selectedRecord != null &&
                selectedRecord.uniqueId == uniqueId)
            {
                selectedRecord = null;
                Hide();
            }
            else
            {
                RefreshFarmControl();
                if (comparisonPanel != null && comparisonPanel.gameObject.activeSelf)
                    RefreshComparison();
            }
        }

        private void HandleExperienceChanged(OwnedMonsterRecord record)
        {
            if (selectedRecord != null && record != null &&
                selectedRecord.uniqueId == record.uniqueId)
                Refresh();
            else if (comparisonPanel != null && comparisonPanel.gameObject.activeSelf &&
                comparisonCandidates.Count > 0 && record == comparisonCandidates[comparisonIndex])
                comparisonRight.text = "比較する個体\n" + FormatComparison(record);
        }

        private void EnsureProtectionControls()
        {
            if (favoriteButton != null) return;
            Transform content = SafeAreaLayout.ContentRoot(transform).Find("ScrollView/Viewport/Content");
            if (content == null) return;

            GameObject section = new GameObject(
                "MonsterProtectionAndSale", typeof(RectTransform),
                typeof(Image), typeof(LayoutElement));
            section.transform.SetParent(content, false);
            LayoutElement layout = section.GetComponent<LayoutElement>();
            layout.preferredHeight = 315f;
            layout.minHeight = 315f;
            Image image = section.GetComponent<Image>();
            image.color = new Color(0.12f, 0.17f, 0.23f, 1f);
            image.raycastTarget = false;

            favoriteButton = InventoryUiFactory.Button(section.transform,
                "FavoriteButton", "☆ お気に入り",
                new Vector2(15f, -20f), new Vector2(265f, 60f));
            lockButton = InventoryUiFactory.Button(section.transform,
                "LockButton", "ロック",
                new Vector2(294f, -20f), new Vector2(250f, 60f));
            sellButton = InventoryUiFactory.Button(section.transform,
                "SellMonsterButton", "売却",
                new Vector2(557f, -20f), new Vector2(265f, 60f));
            sellButton.GetComponent<Image>().color =
                new Color(0.47f, 0.25f, 0.22f, 1f);
            favoriteButtonText = favoriteButton.GetComponentInChildren<TMP_Text>();
            lockButtonText = lockButton.GetComponentInChildren<TMP_Text>();

            saleStatusText = InventoryUiFactory.Text(
                section.transform, "SaleStatus",
                "売却額: -", new Vector2(18f, -96f),
                new Vector2(805f, 60f), 23f);

            favoriteButton.onClick.AddListener(ToggleFavorite);
            lockButton.onClick.AddListener(ToggleLock);
            sellButton.onClick.AddListener(OpenSellConfirmation);

            farmButton = InventoryUiFactory.Button(section.transform,
                "FarmRegistration", "ファームに送る",
                new Vector2(15f, -166f), new Vector2(420f, 60f));
            farmButtonText = farmButton.GetComponentInChildren<TMP_Text>();
            if (monsterNameText != null)
                farmButtonText.font = monsterNameText.font;
            farmButton.onClick.AddListener(ToggleFarmRegistration);

            Button compareButton = InventoryUiFactory.Button(section.transform,
                "CompareSameSpecies", "同種個体を比較",
                new Vector2(450f, -166f), new Vector2(372f, 60f));
            if (monsterNameText != null)
                compareButton.GetComponentInChildren<TMP_Text>().font = monsterNameText.font;
            compareButton.onClick.AddListener(OpenComparison);
            Button rename = InventoryUiFactory.Button(section.transform, "RenameMonster", "名前を付ける",
                new Vector2(15f, -236f), new Vector2(420f, 60f));
            ApplyMonsterFont(rename.GetComponentInChildren<TMP_Text>());
            rename.onClick.AddListener(OpenNicknameEditor);

            CreateSellConfirmation();
        }

        private void ApplyMonsterFont(TMP_Text label)
        {
            if (monsterNameText != null) label.font = monsterNameText.font;
        }

        private void EnsureAppearanceButton()
        {
            if (appearanceButton != null || monsterNameText == null) return;
            // The bottom sheet measures the original identity card, keeping
            // this control alongside the actual species name and party action.
            appearanceButton = InventoryUiFactory.Button(monsterNameText.transform.parent,
                "AppearanceButton", "外見を変更", Vector2.zero, new Vector2(600f, 64f));
            ApplyMonsterFont(appearanceButton.GetComponentInChildren<TMP_Text>());
            appearanceButton.onClick.AddListener(OpenAppearancePicker);
            appearanceButton.gameObject.SetActive(!readOnlyMode);
        }

        private bool CanChangeAppearance() => !readOnlyMode && selectedRecord != null &&
            monsterManager != null && monsterManager.FindOwnedMonster(selectedRecord.uniqueId) == selectedRecord;

        private void OpenAppearancePicker()
        {
            if (!CanChangeAppearance()) return;
            if (appearancePanel == null) BuildAppearancePicker();
            appearancePage = 0;
            appearanceSearch.SetTextWithoutNotify(string.Empty);
            appearancePanel.SetAsLastSibling();
            appearancePanel.gameObject.SetActive(true);
            RefreshAppearanceCandidates();
        }

        private void CloseAppearancePicker()
        {
            if (appearancePanel != null)
            {
                if (appearanceSearch != null) appearanceSearch.DeactivateInputField();
                appearancePanel.gameObject.SetActive(false);
            }
        }

        private void BuildAppearancePicker()
        {
            Image shade = FamilyImage(SafeAreaLayout.ContentRoot(transform), "AppearancePicker",
                Vector2.zero, Vector2.one, new Color(.035f, .05f, .09f, .98f));
            appearancePanel = shade.rectTransform;
            shade.raycastTarget = true;
            FamilyText(appearancePanel, "Heading", "モンスターの外見変更",
                new Vector2(.04f, .92f), new Vector2(.96f, .99f), 40f);
            FamilyText(appearancePanel, "Explanation", "獲得済みの種族から選択できます。能力・スキル・配合は変わりません。",
                new Vector2(.04f, .84f), new Vector2(.96f, .92f), 30f);

            Image search = FamilyImage(appearancePanel, "Search",
                new Vector2(.05f, .765f), new Vector2(.95f, .835f), new Color(.19f, .25f, .34f));
            search.raycastTarget = true;
            appearanceSearch = search.gameObject.AddComponent<TMP_InputField>();
            appearanceSearch.targetGraphic = search;
            var searchText = FamilyText(search.transform, "Text", "",
                new Vector2(.04f, .08f), new Vector2(.96f, .92f), 32f);
            searchText.alignment = TextAlignmentOptions.MidlineLeft;
            searchText.overflowMode = TextOverflowModes.Masking;
            var placeholder = FamilyText(search.transform, "Placeholder", "名前・番号で検索",
                new Vector2(.04f, .08f), new Vector2(.96f, .92f), 30f);
            placeholder.alignment = TextAlignmentOptions.MidlineLeft;
            placeholder.color = new Color(.7f, .75f, .8f, 1f);
            search.gameObject.AddComponent<RectMask2D>();
            appearanceSearch.textViewport = search.rectTransform;
            appearanceSearch.textComponent = searchText;
            appearanceSearch.placeholder = placeholder;
            appearanceSearch.lineType = TMP_InputField.LineType.SingleLine;
            appearanceSearch.onValueChanged.AddListener(_ => { appearancePage = 0; RefreshAppearanceCandidates(); });

            for (int i = 0; i < appearanceRows.Length; i++)
            {
                int slot = i;
                var row = InventoryUiFactory.Button(appearancePanel, "Species" + i, "",
                    Vector2.zero, Vector2.zero);
                float upper = .75f - i * .084f;
                FamilyBounds((RectTransform)row.transform,
                    new Vector2(.05f, upper - .075f), new Vector2(.95f, upper));
                var label = row.GetComponentInChildren<TMP_Text>();
                ApplyMonsterFont(label);
                label.fontSize = 32f;
                label.fontSizeMin = 24f;
                label.fontSizeMax = 32f;
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.richText = false;
                FamilyBounds(label.rectTransform, new Vector2(.20f, .04f), new Vector2(.96f, .96f));
                var icon = FamilyImage(row.transform, "SpeciesIcon",
                    new Vector2(.02f, .04f), new Vector2(.18f, .96f), Color.white);
                icon.preserveAspect = true;
                row.onClick.AddListener(() => SelectAppearance(slot));
                appearanceRows[i] = row;
                appearanceNames[i] = label;
                appearanceIcons[i] = icon;
            }

            appearancePageLabel = FamilyText(appearancePanel, "Page", "",
                new Vector2(.32f, .175f), new Vector2(.68f, .25f), 32f);
            appearancePrevious = MakeDetailButton(appearancePanel, "Previous", "前へ", .05f, .30f, .175f,
                () => { appearancePage--; RefreshAppearanceRows(); });
            appearanceNext = MakeDetailButton(appearancePanel, "Next", "次へ", .70f, .95f, .175f,
                () => { appearancePage++; RefreshAppearanceRows(); });
            MakeDetailButton(appearancePanel, "Reset", "元の外見に戻す", .05f, .56f, .075f,
                () => ApplyAppearance(string.Empty));
            EdgeBackNavigation.Bind(MakeDetailButton(appearancePanel, "Close", "閉じる", .59f, .95f, .075f, CloseAppearancePicker), appearancePanel, 30);
            appearancePanel.gameObject.SetActive(false);
        }

        private void RefreshAppearanceCandidates()
        {
            appearanceCandidates.Clear();
            if (!CanChangeAppearance() || catalog == null) { RefreshAppearanceRows(); return; }
            string query = appearanceSearch.text.Trim();
            foreach (var species in catalog.Monsters)
            {
                if (!MonsterAppearance.HasWorldSprite(species) ||
                    string.Equals(species.monsterId, selectedRecord.monsterId, StringComparison.OrdinalIgnoreCase) ||
                    !monsterManager.HasAcquiredMonster(species.monsterId)) continue;
                if (query.Length > 0 &&
                    (species.displayName ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (species.monsterId ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                appearanceCandidates.Add(species);
            }
            RefreshAppearanceRows();
        }

        private void RefreshAppearanceRows()
        {
            int pages = Mathf.Max(1, (appearanceCandidates.Count + appearanceRows.Length - 1) / appearanceRows.Length);
            appearancePage = Mathf.Clamp(appearancePage, 0, pages - 1);
            appearancePageLabel.text = appearanceCandidates.Count == 0 ? "対象なし" : (appearancePage + 1) + " / " + pages;
            appearancePrevious.interactable = appearancePage > 0;
            appearanceNext.interactable = appearancePage + 1 < pages;
            for (int i = 0; i < appearanceRows.Length; i++)
            {
                int index = appearancePage * appearanceRows.Length + i;
                bool visible = index < appearanceCandidates.Count;
                appearanceRows[i].gameObject.SetActive(visible);
                if (!visible)
                {
                    appearanceIcons[i].sprite = null;
                    continue;
                }
                var species = appearanceCandidates[index];
                bool selected = selectedRecord != null && species.monsterId == selectedRecord.skinMonsterId;
                appearanceNames[i].text = (selected ? "選択中　" : "") +
                    (species.displayName ?? species.monsterId);
                appearanceIcons[i].sprite = species.icon != null ? species.icon : species.sprite;
            }
        }

        private void SelectAppearance(int slot)
        {
            int index = appearancePage * appearanceRows.Length + slot;
            if (slot < 0 || slot >= appearanceRows.Length || index >= appearanceCandidates.Count) return;
            ApplyAppearance(appearanceCandidates[index].monsterId);
        }

        private void ApplyAppearance(string id)
        {
            if (!CanChangeAppearance()) { CloseAppearancePicker(); return; }
            if (monsterManager.SetMonsterAppearance(selectedRecord.uniqueId, id))
            {
                // Existing save guard prevents overwriting unreadable saves.
                FindFirstObjectByType<SaveManager>()?.SaveGame();
                Refresh();
            }
            CloseAppearancePicker();
        }

        private void OpenNicknameEditor()
        {
            if (readOnlyMode || selectedRecord == null || monsterManager == null ||
                monsterManager.FindOwnedMonster(selectedRecord.uniqueId) != selectedRecord) return;
            if (nicknamePanel == null) BuildNicknameEditor();
            nicknameInput.SetTextWithoutNotify(selectedRecord.nickname ?? "");
            nicknamePanel.SetAsLastSibling();
            nicknamePanel.gameObject.SetActive(true);
            nicknameInput.Select();
            nicknameInput.ActivateInputField();
        }

        private void BuildNicknameEditor()
        {
            Image shade = FamilyImage(SafeAreaLayout.ContentRoot(transform), "MonsterNickname",
                Vector2.zero, Vector2.one, new Color(.035f, .05f, .09f, .98f));
            nicknamePanel = shade.rectTransform;
            shade.raycastTarget = true;
            FamilyText(nicknamePanel, "Heading", "個体名を入力（最大20文字・空欄で解除）",
                new Vector2(.06f, .62f), new Vector2(.94f, .73f), 36f);
            Image input = FamilyImage(nicknamePanel, "Input",
                new Vector2(.08f, .47f), new Vector2(.92f, .60f), new Color(.19f, .25f, .34f));
            input.raycastTarget = true;
            nicknameInput = input.gameObject.AddComponent<TMP_InputField>();
            nicknameInput.targetGraphic = input;
            TMP_Text field = FamilyText(input.transform, "Text", "", new Vector2(.04f, .12f),
                new Vector2(.96f, .88f), 32f);
            field.alignment = TextAlignmentOptions.MidlineLeft;
            field.overflowMode = TextOverflowModes.Masking;
            input.gameObject.AddComponent<RectMask2D>();
            nicknameInput.textViewport = input.rectTransform;
            nicknameInput.textComponent = field;
            nicknameInput.lineType = TMP_InputField.LineType.SingleLine;
            MakeDetailButton(nicknamePanel, "Cancel", "キャンセル", .08f, .47f, .34f,
                () => nicknamePanel.gameObject.SetActive(false));
            MakeDetailButton(nicknamePanel, "Save", "保存", .53f, .92f, .34f, SaveNickname);
        }

        private void SaveNickname()
        {
            if (selectedRecord != null && monsterManager != null &&
                monsterManager.SetNickname(selectedRecord.uniqueId, nicknameInput.text))
            {
                Refresh();
                FindFirstObjectByType<SaveManager>()?.SaveGame();
            }
            nicknamePanel.gameObject.SetActive(false);
        }

        private void OpenComparison()
        {
            if (readOnlyMode || selectedRecord == null || monsterManager == null) return;
            comparisonIndex = 0;
            if (comparisonPanel == null) BuildComparison();
            RefreshComparison();
            comparisonPanel.SetAsLastSibling();
            comparisonPanel.gameObject.SetActive(true);
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.MonsterComparison, comparisonPanel);
        }

        private void CloseComparison()
        {
            if (comparisonPanel != null) comparisonPanel.gameObject.SetActive(false);
            comparisonCandidates.Clear();
        }

        private void BuildComparison()
        {
            Image backdrop = FamilyImage(SafeAreaLayout.ContentRoot(transform),
                "MonsterComparison", Vector2.zero, Vector2.one, new Color(.035f, .05f, .09f, .99f));
            backdrop.raycastTarget = true;
            comparisonPanel = backdrop.rectTransform;
            FamilyText(comparisonPanel, "Heading", "同種個体の比較",
                new Vector2(.08f, .89f), new Vector2(.92f, .98f), 38f);
            comparisonLeft = ComparisonColumn("Selected", .04f, .49f, false);
            comparisonRight = ComparisonColumn("Candidate", .51f, .96f, true);
            comparisonLeftFavorite = ComparisonButton("LeftFavorite", "☆ お気に入り", .04f, .26f, .24f,
                () => ToggleComparisonProtection(false, false));
            comparisonLeftLock = ComparisonButton("LeftLock", "ロック", .27f, .49f, .24f,
                () => ToggleComparisonProtection(false, true));
            comparisonRightFavorite = ComparisonButton("RightFavorite", "☆ お気に入り", .51f, .73f, .24f,
                () => ToggleComparisonProtection(true, false));
            comparisonRightLock = ComparisonButton("RightLock", "ロック", .74f, .96f, .24f,
                () => ToggleComparisonProtection(true, true));

            comparisonPage = FamilyText(comparisonPanel, "Page", "",
                new Vector2(.31f, .15f), new Vector2(.69f, .22f), 26f);
            comparisonPrevious = ComparisonButton("Previous", "前へ", .04f, .30f, .15f,
                () => { comparisonIndex--; RefreshComparison(); });
            comparisonNext = ComparisonButton("Next", "次へ", .70f, .96f, .15f,
                () => { comparisonIndex++; RefreshComparison(); });
            ComparisonButton("Close", "閉じる", .28f, .72f, .04f, CloseComparison);
        }

        private TMP_Text ComparisonColumn(string name, float left, float right, bool other)
        {
            Image column = FamilyImage(comparisonPanel, name,
                new Vector2(left, .32f), new Vector2(right, .88f), new Color(.10f, .16f, .23f));
            column.raycastTarget = true;
            Button detail = column.gameObject.AddComponent<Button>();
            detail.targetGraphic = column;
            detail.onClick.AddListener(() => OpenComparedDetail(other));
            TMP_Text text = FamilyText(column.transform, "Values", "",
                new Vector2(.05f, .03f), new Vector2(.95f, .97f), 26f);
            text.fontSizeMin = 12f;
            text.richText = true;
            text.alignment = TextAlignmentOptions.TopLeft;
            return text;
        }

        private Button ComparisonButton(string name, string caption, float left, float right,
            float bottom, Action click)
            => MakeDetailButton(comparisonPanel, name, caption, left, right, bottom, click);

        private Button MakeDetailButton(Transform parent, string name, string caption, float left, float right,
            float bottom, Action click)
        {
            Button button = InventoryUiFactory.Button(parent, name, caption, Vector2.zero, Vector2.zero);
            FamilyBounds((RectTransform)button.transform, new Vector2(left, bottom), new Vector2(right, bottom + .075f));
            if (monsterNameText != null) button.GetComponentInChildren<TMP_Text>().font = monsterNameText.font;
            button.onClick.AddListener(() => click());
            return button;
        }

        private OwnedMonsterRecord CompareRecord(bool other) => !other ? selectedRecord
            : comparisonIndex >= 0 && comparisonIndex < comparisonCandidates.Count
                ? comparisonCandidates[comparisonIndex] : null;

        private void OpenComparedDetail(bool other)
        {
            var record = CompareRecord(other);
            if (record != null && monsterManager.FindOwnedMonster(record.uniqueId) == record)
                Show(record, catalog, showIndividualValues);
        }

        private void ToggleComparisonProtection(bool other, bool locked)
        {
            var record = CompareRecord(other);
            if (record == null) return;
            bool changed = locked ? monsterManager.SetLocked(record.uniqueId, !record.isLocked)
                : monsterManager.SetFavorite(record.uniqueId, !record.isFavorite);
            if (!changed) return;
            RefreshComparisonProtection();
            FindFirstObjectByType<SaveManager>()?.SaveGame();
        }

        private void RefreshComparisonProtection()
        {
            SetComparisonProtection(CompareRecord(false), comparisonLeftFavorite, comparisonLeftLock);
            SetComparisonProtection(CompareRecord(true), comparisonRightFavorite, comparisonRightLock);
        }

        private static void SetComparisonProtection(OwnedMonsterRecord record, Button favorite, Button locked)
        {
            favorite.interactable = locked.interactable = record != null;
            favorite.GetComponentInChildren<TMP_Text>().text = record?.isFavorite == true ? "★ お気に入り" : "☆ お気に入り";
            locked.GetComponentInChildren<TMP_Text>().text = record?.isLocked == true ? "ロック中" : "ロック";
        }

        private void RefreshComparison()
        {
            comparisonCandidates.Clear();
            foreach (var record in monsterManager.OwnedMonsters)
                if (record != null && record.uniqueId != selectedRecord.uniqueId &&
                    string.Equals(record.monsterId, selectedRecord.monsterId, StringComparison.OrdinalIgnoreCase))
                    comparisonCandidates.Add(record);
            int count = comparisonCandidates.Count;
            comparisonIndex = Mathf.Clamp(comparisonIndex, 0, Mathf.Max(0, count - 1));

            comparisonLeft.text = "選択中の個体\n" + FormatComparison(selectedRecord);
            comparisonRight.text = count == 0 ? "同種の個体がいません"
                : "比較する個体\n" + FormatComparison(comparisonCandidates[comparisonIndex]);
            comparisonPage.text = count == 0 ? "0 / 0" : $"{comparisonIndex + 1} / {count}";
            comparisonPrevious.interactable = comparisonIndex > 0;
            comparisonNext.interactable = comparisonIndex + 1 < count;
            comparisonRight.transform.parent.GetComponent<Button>().interactable = count > 0;
            RefreshComparisonProtection();
        }

        private string FormatComparison(OwnedMonsterRecord record)
        {
            TitleSO title = catalog != null ? catalog.GetTitle(record.titleId) : null;
            var text = new StringBuilder();
            MonsterSO species = catalog != null ? catalog.GetMonster(record.monsterId) : null;
            text.AppendLine(MonsterNameBadge.Format(record, EncyclopediaContent.Name(species?.displayName, record.monsterId)));
            text.Append("Lv.").AppendLine(record.level.ToString());
            text.Append("称号：").AppendLine(title != null ? title.displayName
                : string.IsNullOrWhiteSpace(record.titleId) ? "なし" : record.titleId);
            text.AppendLine().AppendLine("個体値");
            text.AppendLine(FormatIndividualValues(record.individualValues, highlightPerfect: false));
            text.AppendLine().AppendLine("継承候補");
            var skills = skillManager != null
                ? skillManager.InheritanceCandidates(record.uniqueId, null) : null;
            bool hasSkills = false;
            if (skills != null)
                foreach (string id in skills)
                {
                    SkillSO skill = skillManager.Catalog?.Get(id);
                    if (skill == null || !skill.executable) continue;
                    text.AppendLine(EncyclopediaContent.Name(skill.displayName, id));
                    hasSkills = true;
                }
            if (!hasSkills) text.Append("なし");
            return text.ToString();
        }

        private void CreateSellConfirmation()
        {
            if (sellConfirmOverlay != null) return;
            GameObject overlay = new GameObject(
                "MonsterSellConfirmation", typeof(RectTransform), typeof(Image));
            overlay.transform.SetParent(SafeAreaLayout.ContentRoot(transform), false);
            InventoryUiFactory.Stretch(overlay.GetComponent<RectTransform>());
            Image cover = overlay.GetComponent<Image>();
            cover.color = new Color(0.015f, 0.026f, 0.042f, 0.96f);
            cover.raycastTarget = true;

            GameObject box = new GameObject(
                "ConfirmBox", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(overlay.transform, false);
            RectTransform boxRect = box.GetComponent<RectTransform>();
            boxRect.anchorMin = new Vector2(0.08f, 0.32f);
            boxRect.anchorMax = new Vector2(0.92f, 0.69f);
            boxRect.offsetMin = Vector2.zero;
            boxRect.offsetMax = Vector2.zero;
            box.GetComponent<Image>().color =
                new Color(0.12f, 0.18f, 0.26f, 1f);

            saleConfirmText = InventoryUiFactory.Text(
                box.transform, "ConfirmMessage",
                "このモンスターを売却しますか？",
                new Vector2(26f, -32f), new Vector2(740f, 135f), 30f);
            saleConfirmText.enableWordWrapping = true;

            Button cancel = InventoryUiFactory.Button(
                box.transform, "Cancel", "キャンセル",
                new Vector2(30f, -200f), new Vector2(320f, 70f));
            confirmSellButton = InventoryUiFactory.Button(
                box.transform, "ConfirmSell", "売却する",
                new Vector2(385f, -200f), new Vector2(320f, 70f));
            confirmSellButton.GetComponent<Image>().color =
                new Color(0.52f, 0.22f, 0.21f, 1f);

            EdgeBackNavigation.Bind(cancel, transform, 30).onClick.AddListener(CloseSellConfirmation);
            confirmSellButton.onClick.AddListener(ConfirmSale);
            sellConfirmOverlay = overlay;
            overlay.SetActive(false);
        }

        private void RefreshProtectionControls()
        {
            RefreshFarmControl();
            if (favoriteButton == null || selectedRecord == null) return;
            bool protectedFromSale = monsterManager == null ||
                monsterManager.IsProtectedFromConsumption(selectedRecord);
            if (favoriteButtonText != null)
                favoriteButtonText.text = selectedRecord.isFavorite
                    ? "★ お気に入り" : "☆ お気に入り";
            if (lockButtonText != null)
                lockButtonText.text = selectedRecord.isLocked
                    ? "🔒 ロック中" : "ロックする";

            if (saleStatusText != null)
                saleStatusText.text = monsterManager == null
                    ? "売却データを取得できません"
                    : "売却額: " +
                        monsterManager.GetMonsterSaleGold(selectedRecord)
                            .ToString("N0") + " G" +
                        (protectedFromSale
                            ? "　(編成中・ロック・お気に入りは売却不可)"
                            : "");
            if (sellButton != null)
                sellButton.interactable = !readOnlyMode && !protectedFromSale;
        }

        private void RefreshFarmControl()
        {
            sheetLayoutDirty = true;
            if (farmButton == null) return;
            bool owned = monsterManager != null && selectedRecord != null &&
                monsterManager.FindOwnedMonster(selectedRecord.uniqueId) == selectedRecord;
            farmButton.gameObject.SetActive(!readOnlyMode && owned);
            if (!owned) return;

            bool registered = selectedRecord.farmStartLevel > 0;
            bool full = monsterManager.FarmMonsters.Count >= MonsterManager.MaxFarmSize;
            farmButton.interactable = registered || !full;
            farmButtonText.text = registered ? $"ファーム{selectedRecord.farmPresetIndex + 1}から解除"
                : full ? "ファーム満員（20 / 20）" : $"ファーム{monsterManager.ActiveFarmIndex + 1}に送る";
        }

        private void ToggleFarmRegistration()
        {
            if (readOnlyMode || selectedRecord == null || monsterManager == null)
                return;
            if (monsterManager.SetFarmRegistration(selectedRecord.uniqueId,
                    selectedRecord.farmStartLevel == 0))
                FindFirstObjectByType<SaveManager>()?.SaveGame();
        }

        private void ToggleFavorite()
        {
            if (readOnlyMode || monsterManager == null || selectedRecord == null) return;
            monsterManager.SetFavorite(
                selectedRecord.uniqueId, !selectedRecord.isFavorite);
            RefreshProtectionControls();
        }

        private void ToggleLock()
        {
            if (readOnlyMode || monsterManager == null || selectedRecord == null) return;
            monsterManager.SetLocked(
                selectedRecord.uniqueId, !selectedRecord.isLocked);
            RefreshProtectionControls();
        }

        private void OpenSellConfirmation()
        {
            if (readOnlyMode || monsterManager == null || selectedRecord == null ||
                monsterManager.IsProtectedFromConsumption(selectedRecord) ||
                sellConfirmOverlay == null) return;

            MonsterSO monster = catalog != null
                ? catalog.GetMonster(selectedRecord.monsterId) : null;
            string name = monster != null &&
                !string.IsNullOrWhiteSpace(monster.displayName)
                ? monster.displayName : selectedRecord.monsterId;
            if (saleConfirmText != null)
            {
                saleConfirmText.richText = true;
                saleConfirmText.text = MonsterNameBadge.Format(selectedRecord, name) + " (Lv." +
                    selectedRecord.level + ") を売却しますか？\n" +
                    "獲得: " + monsterManager.GetMonsterSaleGold(
                        selectedRecord).ToString("N0") + " G\n" +
                    "※売却した仲間は戻せません。装備品は残ります。";
            }
            pendingSaleId = selectedRecord.uniqueId;
            sellConfirmOverlay.SetActive(true);
            sellConfirmOverlay.transform.SetAsLastSibling();
        }

        private void ConfirmSale()
        {
            // A detail panel can be reused/reopened. Never sell a different
            // selection from the one shown in this confirmation.
            if (readOnlyMode || monsterManager == null || selectedRecord == null ||
                string.IsNullOrEmpty(pendingSaleId) || selectedRecord.uniqueId != pendingSaleId ||
                sellConfirmOverlay == null || !sellConfirmOverlay.activeInHierarchy)
            {
                CloseSellConfirmation();
                return;
            }
            string id = pendingSaleId;
            if (!monsterManager.TrySellMonster(id, out long goldEarned))
            {
                if (saleConfirmText != null)
                    saleConfirmText.text =
                        "売却できません。編成・ロック・お気に入りを確認してください。";
                RefreshProtectionControls();
                return;
            }

            CloseSellConfirmation();
            // Manual sales should survive an immediate app exit, just like bulk sales.
            if (FindFirstObjectByType<SaveManager>()?.SaveGame() != true)
                Debug.LogWarning("[MonsterSale] 売却結果を保存できませんでした。", this);
            // MonsterSold also hides this panel and rebuilds the inventory.
            selectedRecord = null;
            Hide();
        }

        private void ToggleParty()
        {
            if (readOnlyMode || selectedRecord == null)
                return;

            SubscribeParty();

            if (monsterManager == null)
                return;

            bool alreadyMember =
                monsterManager.PartyMonsterUniqueIds.Contains(
                    selectedRecord.uniqueId);

            if (alreadyMember)
                monsterManager.RemoveFromParty(selectedRecord.uniqueId);
            else
                monsterManager.AddToParty(selectedRecord.uniqueId);

            RefreshPartyControls();
        }

        private void RefreshPartyControls()
        {
            sheetLayoutDirty = true;
            if (monsterManager == null)
            {
                if (partyButton != null)
                    partyButton.interactable = false;

                SetText(partyStatusText, "編成情報を取得できません");
                SetText(partyButtonText, "編成する");
                return;
            }

            int current = monsterManager.PartyMonsterUniqueIds.Count;
            int max = monsterManager.MaxPartySize;
            bool selected = selectedRecord != null &&
                monsterManager.PartyMonsterUniqueIds.Contains(
                    selectedRecord.uniqueId);

            SetText(partyStatusText, "パーティ " + current + "/" + max);
            SetText(partyButtonText, selected ? "編成から外す" : "パーティに編成");

            if (partyButton != null)
            {
                partyButton.interactable = !readOnlyMode && (selected || current < max);
                if (partyButton.targetGraphic is Image background)
                {
                    Color color = defaultPartyButtonColor;
                    if (selected)
                    {
                        int order = -1;
                        for (int i = 0; i < monsterManager.PartyMonsterUniqueIds.Count; i++)
                        {
                            if (monsterManager.PartyMonsterUniqueIds[i] == selectedRecord.uniqueId)
                            {
                                order = i;
                                break;
                            }
                        }

                        if (order >= 0 && order < 3)
                        {
                            MaterialDropSourceType source = order == 0
                                ? MaterialDropSourceType.Party1
                                : order == 1
                                    ? MaterialDropSourceType.Party2
                                    : MaterialDropSourceType.Party3;
                            color = MaterialDropLogUI.GetSourceColor(source);
                        }
                    }

                    background.color = color;
                }
            }
        }

        private void HandleModeChanged(bool showIvs)
        {
            showIndividualValues = showIvs;
            Refresh();
        }

        public static string FormatIndividualValues(
            MonsterIndividualValues iv, bool highlightPerfect = true)
        {
            if (iv == null)
                return "個体値データなし";

            return "HP " + FormatIv(iv.hp, highlightPerfect) + "    MP " + FormatIv(iv.mp, highlightPerfect) +
                   "\n攻撃 " + FormatIv(iv.attack, highlightPerfect) + "    魔力 " + FormatIv(iv.magic, highlightPerfect) +
                   "\n防御 " + FormatIv(iv.defense, highlightPerfect) + "    魔防 " + FormatIv(iv.magicDefense, highlightPerfect) +
                   "\nクリ率 " + FormatIv(iv.criticalRate, highlightPerfect) +
                   "    クリ倍率 " + FormatIv(iv.criticalMultiplier, highlightPerfect) +
                   "\n移動速度 " + FormatIv(iv.moveSpeed, highlightPerfect) +
                   "    攻撃速度 " + FormatIv(iv.attackSpeed, highlightPerfect) +
                   "\n攻撃範囲 " + FormatIv(iv.attackRange, highlightPerfect);
        }

        private static string FormatStats(CharacterStats stats)
        {
            if (stats == null)
                return "モンスターデータなし";

            return "HP " + stats.maxHp.ToString("N0") +
                   "    MP " + stats.maxMp.ToString("N0") +
                   "\n攻撃 " + stats.attack.ToString("N0") +
                   "    魔力 " + stats.magic.ToString("N0") +
                   "\n防御 " + stats.defense.ToString("N0") +
                   "    魔防 " + stats.magicDefense.ToString("N0") +
                   "\nクリ率 " + (stats.criticalRate * 100f).ToString("0.##") + "%" +
                   "    クリ倍率 x" + stats.criticalMultiplier.ToString("0.##") +
                   "\n移動速度 " + stats.moveSpeed.ToString("0.##") +
                   "    攻撃速度 " + stats.attackSpeed.ToString("0.##") +
                   "\n攻撃範囲 " + stats.attackRange.ToString("0.##");
        }

        private static string FormatDropRateBonus(CharacterStats stats)
        {
            if (stats == null)
                return "    ドロップ率補正 -";

            // Shared additive percentage; equipment-specific drop rate
            // itself is not implemented in the current data model.
            return "    ドロップ率補正 +" +
                   (stats.dropRateBonus * 100f).ToString("0.##") + "%";
        }

        private static string FormatIv(int value, bool highlightPerfect)
        {
            int iv = MonsterIndividualValues.Clamp(value);

            return highlightPerfect && iv == 100
                ? "<color=#FFD700><b>100</b></color>"
                : iv.ToString();
        }

        private static string FormatResistances(ElementResistanceSet set)
        {
            if (set == null)
                return "耐性データなし";

            return "火 " + FormatResistance(set.fire) +
                   "    水 " + FormatResistance(set.water) +
                   "\n風 " + FormatResistance(set.wind) +
                   "    雷 " + FormatResistance(set.lightning) +
                   "\n光 " + FormatResistance(set.light) +
                   "    闇 " + FormatResistance(set.dark);
        }

        private static string FormatResistance(float value)
        {
            float percent = ElementResistanceSet.Clamp(value) * 100f;
            return (percent >= 0f ? "+" : "") +
                   percent.ToString("0.##") + "%";
        }

        private static string FormatLearnedSkills(
            MonsterSO monster,
            OwnedMonsterRecord record)
        {
            if (record.learnedSkillIds == null ||
                record.learnedSkillIds.Count == 0)
            {
                return "習得スキル: なし";
            }

            StringBuilder builder = new StringBuilder("習得スキル:");

            for (int i = 0; i < record.learnedSkillIds.Count; i++)
            {
                string id = record.learnedSkillIds[i];
                var inherited=SkillProgressionManager.Instance?.Catalog?.Get(id);
                string name = inherited!=null&&!string.IsNullOrWhiteSpace(inherited.displayName)?inherited.displayName:id;

                if (monster != null && monster.availableSkills != null)
                {
                    for (int j = 0; j < monster.availableSkills.Count; j++)
                    {
                        SkillSO skill = monster.availableSkills[j];

                        if (skill != null &&
                            string.Equals(skill.skillId, id,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            name = string.IsNullOrWhiteSpace(skill.displayName)
                                ? skill.skillId
                                : skill.displayName;
                            break;
                        }
                    }
                }

                builder.Append("\n・").Append(name);
            }

            return builder.ToString();
        }

        private static string FormatEquipment(OwnedMonsterRecord record)
        {
            StringBuilder result = new StringBuilder();
            var equipmentManager =
                UnityEngine.Object.FindFirstObjectByType<EquipmentManager>();

            for (int i = 0; i < EquipmentManager.MaxEquipmentSlots; i++)
            {
                if (i > 0)
                    result.Append("\n");

                result.Append("装備").Append(i + 1).Append(": ");

                if (record.equippedItemUniqueIds == null ||
                    i >= record.equippedItemUniqueIds.Count)
                {
                    result.Append("未装備");
                    continue;
                }

                string uniqueId = record.equippedItemUniqueIds[i];
                if (string.IsNullOrWhiteSpace(uniqueId))
                {
                    result.Append("未装備");
                    continue;
                }

                EquipmentRecord item = equipmentManager != null
                    ? equipmentManager.FindEquipment(uniqueId)
                    : null;
                EquipmentSO definition = item != null && equipmentManager != null
                    ? equipmentManager.GetEquipmentDefinition(item.equipmentId)
                    : null;
                string name = definition != null &&
                    !string.IsNullOrWhiteSpace(definition.displayName)
                        ? definition.displayName
                        : item != null ? item.equipmentId : "不明な装備";
                result.Append(name);
                if (item != null) result.Append(" Lv.").Append(item.level);
            }

            return result.ToString();
        }

        private static string GetElementName(ElementType type)
        {
            switch (type)
            {
                case ElementType.Fire: return "火";
                case ElementType.Water: return "水";
                case ElementType.Wind: return "風";
                case ElementType.Lightning: return "雷";
                case ElementType.Light: return "光";
                case ElementType.Dark: return "闇";
                default: return "無";
            }
        }

        private static void SetText(TMP_Text target, string value)
        {
            if (target != null)
                target.text = value;
        }

        public void SetMonsterIcon(Image value) => monsterIcon = value;
        public void SetMonsterNameText(TMP_Text value) => monsterNameText = value;
        public void SetLevelText(TMP_Text value) => levelText = value;
        public void SetElementText(TMP_Text value) => elementText = value;
        public void SetExperienceText(TMP_Text value) => experienceText = value;
        public void SetIntimacyText(TMP_Text value) => intimacyText = value;
        public void SetTitleDescriptionText(TMP_Text value) => titleDescriptionText = value;
        public void SetStatsText(TMP_Text value) => statsText = value;
        public void SetResistanceText(TMP_Text value) => resistanceText = value;
        public void SetDropBonusText(TMP_Text value) => dropBonusText = value;
        public void SetSkillPointsText(TMP_Text value) => skillPointsText = value;
        public void SetLearnedSkillsText(TMP_Text value) => learnedSkillsText = value;
        public void SetEquipmentText(TMP_Text value) => equipmentText = value;
        public void SetDisplayModeText(TMP_Text value) => displayModeText = value;
        public void SetIndividualValuesToggle(Toggle value) => individualValuesToggle = value;
        public void SetCloseButton(Button value) => closeButton = value;
        public void SetPartyButton(Button value) => partyButton = value;
        public void SetPartyButtonText(TMP_Text value) => partyButtonText = value;
        public void SetPartyStatusText(TMP_Text value) => partyStatusText = value;
        public void SetBehaviorDropdown(TMP_Dropdown value) => behaviorDropdown = value;
    }
}
