using System;
using System.Collections;
using System.Collections.Generic;
using MixMaster.Core;
using MixMaster.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>
    /// Runtime-built, mobile-friendly breeding shop. Select two owned monsters,
    /// preview the deterministic child, then explicitly confirm consumption.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BreedingPanelUI : MonoBehaviour
    {
        private const int PageSize = 10;
        private const int MinimumParentLevel = BreedingManager.MinimumParentLevel;

        [Header("Runtime References")]
        [SerializeField] private MonsterManager monsterManager;
        [SerializeField] private BreedingManager breedingManager;
        [SerializeField] private MonsterCatalogSO monsterCatalog;
        [SerializeField] private MaterialInventoryManager materialInventory;
        [SerializeField] private EquipmentManager equipmentManager;

        [Header("UI")]
        [SerializeField] private TMP_Text parentSelectionHint;
        [SerializeField] private Button parentAButton;
        [SerializeField] private Button parentBButton;
        [SerializeField] private Button parentADetailButton;
        [SerializeField] private Button parentBDetailButton;
        [SerializeField] private TMP_Text parentAText;
        [SerializeField] private TMP_Text parentBText;
        [SerializeField] private Image parentAIcon;
        [SerializeField] private Image parentBIcon;
        [SerializeField] private TMP_Text previewText;
        [SerializeField] private Image previewIcon;
        [SerializeField] private TMP_Text successRateText;
        [SerializeField] private TMP_Text materialAText;
        [SerializeField] private TMP_Text materialBText;
        [SerializeField] private Button materialAPlusButton;
        [SerializeField] private Button materialAMinusButton;
        [SerializeField] private Button materialBPlusButton;
        [SerializeField] private Button materialBMinusButton;
        [SerializeField] private TMP_Text selectionHeader;
        private Toggle recipeOnlyToggle;
        [SerializeField] private Toggle newMonsterToggle;
        private TMP_Text newMonsterToggleLabel;
        private Coroutine discoverySearch;
        private readonly BreedingDiscoveryPriority<OwnedMonsterRecord> discovery =
            new BreedingDiscoveryPriority<OwnedMonsterRecord>();
        private readonly Dictionary<OwnedMonsterRecord, string> discoveryTypes =
            new Dictionary<OwnedMonsterRecord, string>();
        private readonly Dictionary<(string, string), string> discoveryChildren =
            new Dictionary<(string, string), string>();
        private Color parentABackground, parentBBackground;
        private bool parentColorsCaptured;
        private static readonly Color[] DiscoveryColors =
        {
            new Color(0.16f, 0.44f, 0.31f),
            new Color(0.24f, 0.37f, 0.54f),
            new Color(0.43f, 0.28f, 0.43f),
            new Color(0.46f, 0.36f, 0.16f),
            new Color(0.19f, 0.43f, 0.47f),
            new Color(0.48f, 0.25f, 0.22f)
        };
        [SerializeField] private Toggle individualValuesToggle;
        [SerializeField] private TMP_Dropdown sortDropdown;
        [SerializeField] private TMP_Dropdown statFilterDropdown;
        [SerializeField] private TMP_Dropdown thresholdDropdown;
        [SerializeField] private Button sortDirectionButton;
        [SerializeField] private TMP_Text sortDirectionText;
        [SerializeField] private OwnedMonsterDetailUI detailPanel;
        [SerializeField] private TMP_Text pageText;
        [SerializeField] private TMP_Text noticeText;
        [SerializeField] private Button previewButton;
        [SerializeField] private Button breedButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button previousPageButton;
        [SerializeField] private Button nextPageButton;
        [SerializeField] private RectTransform listContent;
        [SerializeField] private ScrollRect listScroll;
        [SerializeField] private GameObject confirmationOverlay;
        [SerializeField] private TMP_Text confirmationText;
        [SerializeField] private Button confirmButton;
        [SerializeField] private Button confirmAdButton;
        [SerializeField] private Button cancelButton;

        private readonly List<OwnedMonsterRecord> candidates = new List<OwnedMonsterRecord>();
        // Serialized into the editable prefab; remains stable even when rows
        // are renamed or repositioned in Prefab Mode.
        [SerializeField] private List<CandidateRow> rows = new List<CandidateRow>();
        private readonly Dictionary<string, CharacterStats> statCache =
            new Dictionary<string, CharacterStats>(StringComparer.Ordinal);
        private bool ascending;
        private string parentAUniqueId;
        private string parentBUniqueId;
        private MonsterSO previewChild;
        private bool previewIsSpecial;
        private int materialStepsA;
        private int materialStepsB;
        private int selectingParent; // 0: A, 1: B
        private int page;
        private bool wired;
        private bool showIndividualValues;
        private bool adPending;
        private bool adAddsChance;
        private int confirmationVersion;
        private string confirmationDescription;
        private Button charmButton;
        private TMP_Text charmLabel;
        private bool useCharm;
        private Button insuranceButton;
        private TMP_Text insuranceLabel;
        private bool useInsurance;
        private long insuranceGold;
        [SerializeField] private Sprite parentInsurancePolicyIcon;
        private static Sprite policySprite;
        private string originalParentSelectionHint;

        [Serializable]
        private sealed class CandidateRow
        {
            public Button button;
            public Button detailButton;
            public TMP_Text label;
            public Image icon;
        }

        private void Awake()
        {
            if (parentSelectionHint == null && successRateText != null)
                parentSelectionHint = successRateText.transform.parent?.Find("Helper")?.GetComponent<TMP_Text>();
            if (parentSelectionHint != null)
                originalParentSelectionHint = parentSelectionHint.text;
            CollectSavedCandidateRows();
            WireButtons();
        }

        private void OnDisable()
        {
            confirmationVersion++;
            CancelDiscoverySearch();
            discoveryChildren.Clear();
            discoveryTypes.Clear();
            discovery.Clear();
            if (monsterManager != null)
            {
                monsterManager.MonsterLeveledUp -= HandleParentLevelUp;
                monsterManager.AcquisitionHistoryChanged -= HandleAcquisitionChanged;
            }
        }

        /// <summary>
        /// Editor-authored Prefabs do not serialize the private CandidateRow
        /// helper list, so rebuild row references from its saved hierarchy.
        /// Buttons/text/icons themselves remain fully editable in the Prefab.
        /// </summary>
        private void CollectSavedCandidateRows()
        {
            if (listContent == null || rows.Count > 0)
                return;

            for (int i = 0; i < PageSize; i++)
            {
                Transform item = listContent.Find("Monster_" + i);
                if (item == null)
                    continue;
                Transform detail = item.Find("DetailsButton");
                Transform label = item.Find("MonsterInfo");
                Transform icon = item.Find("Icon");
                Button itemButton = item.GetComponent<Button>();
                Button detailButton = detail != null ? detail.GetComponent<Button>() : null;
                TMP_Text text = label != null ? label.GetComponent<TMP_Text>() : null;
                Image image = icon != null ? icon.GetComponent<Image>() : null;
                if (itemButton == null || detailButton == null ||
                    text == null || image == null)
                    continue;
                rows.Add(new CandidateRow
                {
                    button = itemButton, detailButton = detailButton,
                    label = text, icon = image
                });
            }
        }

        private void OnEnable()
        {
            WireButtons();
            EnsureRecipeFilter();
            EnsureNewMonsterToggle();
            if (recipeOnlyToggle != null) recipeOnlyToggle.SetIsOnWithoutNotify(false);
            if (newMonsterToggle != null) newMonsterToggle.SetIsOnWithoutNotify(false);
            EnsureReferences();
            if (monsterManager != null)
            {
                monsterManager.MonsterLeveledUp += HandleParentLevelUp;
                monsterManager.AcquisitionHistoryChanged += HandleAcquisitionChanged;
            }
            parentAUniqueId = null;
            parentBUniqueId = null;
            previewChild = null;
            materialStepsA = 0;
            materialStepsB = 0;
            selectingParent = 0;
            page = 0;
            showIndividualValues = false;
            statCache.Clear();
            if (individualValuesToggle != null)
                individualValuesToggle.SetIsOnWithoutNotify(false);
            if (detailPanel != null)
                detailPanel.Hide();
            if (confirmationOverlay != null)
                confirmationOverlay.SetActive(false);
            if (previewText != null)
                previewText.text = "親を2体選んで「結果をプレビュー」を押してください。";
            if (noticeText != null)
                noticeText.text = $"親はLv.{MinimumParentLevel}以上が必要です。編成中・お気に入り・ロック中も選択不可。";
            RefreshAll();
        }

        private void EnsureRecipeFilter()
        {
            if (recipeOnlyToggle != null || selectionHeader == null) return;
            recipeOnlyToggle = CreateIndividualValuesToggle(selectionHeader.transform.parent,
                "RecipeOnlyToggle", "レシピ候補のみ", 185f);
            recipeOnlyToggle.onValueChanged.AddListener(_ => HandleFilterChanged(0));
        }

        private void EnsureNewMonsterToggle()
        {
            if (newMonsterToggle == null && selectionHeader != null)
            {
                Transform header = selectionHeader.transform.parent;
                newMonsterToggle = header.Find("NewMonsterToggle")?.GetComponent<Toggle>();
                if (newMonsterToggle == null)
                    newMonsterToggle = CreateIndividualValuesToggle(header,
                        "NewMonsterToggle", "新モンスター", 185f);
            }
            if (newMonsterToggle == null) return;
            newMonsterToggle.onValueChanged.RemoveListener(HandleNewMonsterToggle);
            newMonsterToggle.onValueChanged.AddListener(HandleNewMonsterToggle);
            newMonsterToggleLabel = newMonsterToggle.GetComponentInChildren<TMP_Text>(true);
        }

        private void HandleNewMonsterToggle(bool enabled) => HandleFilterChanged(0);

        private void HandleAcquisitionChanged()
        {
            if (NewMonsterMode && isActiveAndEnabled) RefreshAll();
        }

        private bool NewMonsterMode => newMonsterToggle != null && newMonsterToggle.isOn;

        private OwnedMonsterRecord SingleSelectedParent()
        {
            if (monsterManager == null ||
                string.IsNullOrEmpty(parentAUniqueId) == string.IsNullOrEmpty(parentBUniqueId))
                return null;
            return monsterManager.FindOwnedMonster(string.IsNullOrEmpty(parentAUniqueId) ? parentBUniqueId : parentAUniqueId);
        }

        private void EnsureReferences()
        {
            if (monsterManager == null)
                monsterManager = FindFirstObjectByType<MonsterManager>();
            if (breedingManager == null)
                breedingManager = FindFirstObjectByType<BreedingManager>();
            if (monsterCatalog == null)
                monsterCatalog = MonsterCatalogSO.Load();
            if (materialInventory == null)
                materialInventory = FindFirstObjectByType<MaterialInventoryManager>();
            if (equipmentManager == null)
                equipmentManager = FindFirstObjectByType<EquipmentManager>();
        }

        private void WireButtons()
        {
            if (wired)
                return;
            if (parentAButton == null || parentBButton == null ||
                parentADetailButton == null || parentBDetailButton == null ||
                individualValuesToggle == null ||
                previewButton == null || breedButton == null || closeButton == null ||
                previousPageButton == null || nextPageButton == null ||
                confirmButton == null || cancelButton == null ||
                materialAPlusButton == null || materialAMinusButton == null ||
                materialBPlusButton == null || materialBMinusButton == null)
                return;

            parentAButton.onClick.AddListener(ChooseParentA);
            parentBButton.onClick.AddListener(ChooseParentB);
            parentADetailButton.onClick.AddListener(OpenParentADetail);
            parentBDetailButton.onClick.AddListener(OpenParentBDetail);
            individualValuesToggle.onValueChanged.AddListener(ChangeIvDisplay);
            previewButton.onClick.AddListener(Preview);
            breedButton.onClick.AddListener(OpenConfirmation);
            closeButton.onClick.AddListener(Close);
            previousPageButton.onClick.AddListener(PreviousPage);
            nextPageButton.onClick.AddListener(NextPage);
            confirmButton.onClick.AddListener(Confirm);
            if (confirmAdButton != null) confirmAdButton.onClick.AddListener(ConfirmWithAd);
            cancelButton.onClick.AddListener(CancelConfirmation);
            materialAPlusButton.onClick.AddListener(AddMaterialA);
            materialAMinusButton.onClick.AddListener(RemoveMaterialA);
            materialBPlusButton.onClick.AddListener(AddMaterialB);
            materialBMinusButton.onClick.AddListener(RemoveMaterialB);
            if (sortDropdown != null)
            {
                OwnedMonsterListUI.EnsureSortOptions(sortDropdown);
                sortDropdown.onValueChanged.AddListener(HandleFilterChanged);
            }
            if (statFilterDropdown != null)
                statFilterDropdown.onValueChanged.AddListener(HandleStatFilterChanged);
            if (thresholdDropdown != null)
                thresholdDropdown.onValueChanged.AddListener(HandleFilterChanged);
            if (sortDirectionButton != null)
                sortDirectionButton.onClick.AddListener(ChangeSortDirection);
            RefreshThresholdInteractable();
            wired = true;
        }

        private void OnDestroy()
        {
            if (!wired)
                return;
            parentAButton.onClick.RemoveListener(ChooseParentA);
            parentBButton.onClick.RemoveListener(ChooseParentB);
            parentADetailButton.onClick.RemoveListener(OpenParentADetail);
            parentBDetailButton.onClick.RemoveListener(OpenParentBDetail);
            individualValuesToggle.onValueChanged.RemoveListener(ChangeIvDisplay);
            previewButton.onClick.RemoveListener(Preview);
            breedButton.onClick.RemoveListener(OpenConfirmation);
            closeButton.onClick.RemoveListener(Close);
            previousPageButton.onClick.RemoveListener(PreviousPage);
            nextPageButton.onClick.RemoveListener(NextPage);
            confirmButton.onClick.RemoveListener(Confirm);
            if (confirmAdButton != null) confirmAdButton.onClick.RemoveListener(ConfirmWithAd);
            cancelButton.onClick.RemoveListener(CancelConfirmation);
            materialAPlusButton.onClick.RemoveListener(AddMaterialA);
            materialAMinusButton.onClick.RemoveListener(RemoveMaterialA);
            materialBPlusButton.onClick.RemoveListener(AddMaterialB);
            materialBMinusButton.onClick.RemoveListener(RemoveMaterialB);
            if (sortDropdown != null)
                sortDropdown.onValueChanged.RemoveListener(HandleFilterChanged);
            if (statFilterDropdown != null)
                statFilterDropdown.onValueChanged.RemoveListener(HandleStatFilterChanged);
            if (thresholdDropdown != null)
                thresholdDropdown.onValueChanged.RemoveListener(HandleFilterChanged);
            if (sortDirectionButton != null)
                sortDirectionButton.onClick.RemoveListener(ChangeSortDirection);
        }

        private void HandleFilterChanged(int value)
        {
            page = 0;
            RefreshAll();
            if (listScroll != null)
                listScroll.verticalNormalizedPosition = 1f;
        }

        private void HandleStatFilterChanged(int value)
        {
            RefreshThresholdInteractable();
            HandleFilterChanged(value);
        }

        private void RefreshThresholdInteractable()
        {
            if (thresholdDropdown == null || statFilterDropdown == null)
                return;
            int filter = statFilterDropdown.value;
            thresholdDropdown.interactable = filter > 0 &&
                filter < InventoryStatFilter.Labels.Length;
        }

        private void ChangeSortDirection()
        {
            ascending = !ascending;
            if (sortDirectionText != null)
                sortDirectionText.text = ascending ? "昇順" : "降順";
            page = 0;
            RefreshAll();
            if (listScroll != null)
                listScroll.verticalNormalizedPosition = 1f;
        }

        private void ChangeIvDisplay(bool enabled)
        {
            showIndividualValues = enabled;
            // Changing the mode also changes stat rankings and thresholds.
            page = 0;
            RefreshAll();
            if (listScroll != null)
                listScroll.verticalNormalizedPosition = 1f;
        }

        private void OpenParentADetail() { OpenMonsterDetail(parentAUniqueId); }
        private void OpenParentBDetail() { OpenMonsterDetail(parentBUniqueId); }

        private void OpenMonsterDetail(string uniqueId)
        {
            EnsureReferences();
            OwnedMonsterRecord record = monsterManager != null
                ? monsterManager.FindOwnedMonster(uniqueId) : null;
            if (record == null)
                return;
            if (detailPanel == null)
            {
                ShowNotice("モンスター詳細Prefabが見つかりません。");
                return;
            }

            detailPanel.SetReadOnlyMode(true);
            detailPanel.Show(record, monsterCatalog, showIndividualValues);
            detailPanel.SetReadOnlyMode(true);
            detailPanel.transform.SetAsLastSibling();
        }

        private void AddMaterialA() { ChangeMaterialSteps(true, 1); }
        private void RemoveMaterialA() { ChangeMaterialSteps(true, -1); }
        private void AddMaterialB() { ChangeMaterialSteps(false, 1); }
        private void RemoveMaterialB() { ChangeMaterialSteps(false, -1); }

        private void ChangeMaterialSteps(bool forA, int delta)
        {
            EnsureReferences();
            if (breedingManager == null)
                return;
            int nextA = materialStepsA + (forA ? delta : 0);
            int nextB = materialStepsB + (forA ? 0 : delta);
            if (!breedingManager.TryGetOffer(
                    parentAUniqueId, parentBUniqueId, nextA, nextB,
                    out _, out string error))
            {
                ShowNotice(error);
                return;
            }

            materialStepsA = nextA;
            materialStepsB = nextB;
            if (previewChild != null)
                Preview(); // Keep the preview's displayed rate in sync with steps.
            else
            {
                ShowNotice("投入素材を設定しました。確定時に消費します。");
                RefreshAll();
            }
        }

        private void ChooseParentA() { SetActiveParent(0); }
        private void ChooseParentB() { SetActiveParent(1); }
        private void PreviousPage() { SetPage(page - 1); }
        private void NextPage() { SetPage(page + 1); }
        private void CancelConfirmation()
        {
            if (adPending) return;
            if (confirmationOverlay != null)
                confirmationOverlay.SetActive(false);
        }

        private void SetActiveParent(int index)
        {
            selectingParent = index == 0 ? 0 : 1;
            page = 0;
            RefreshAll();
            if (listScroll != null)
                listScroll.verticalNormalizedPosition = 1f;
        }

        private void SetPage(int next)
        {
            page = Mathf.Clamp(next, 0, Mathf.Max(0, (candidates.Count - 1) / PageSize));
            RefreshCandidateRows();
            if (listScroll != null)
                listScroll.verticalNormalizedPosition = 1f;
        }

        private void SelectCandidate(string uniqueId)
        {
            EnsureReferences();
            if (monsterManager == null)
                return;

            OwnedMonsterRecord selected = monsterManager.FindOwnedMonster(uniqueId);
            if (selected == null || selected.level < MinimumParentLevel ||
                monsterManager.IsProtectedFromConsumption(selected) || BreedingManager.IsRaidBoss(selected.monsterId))
            {
                GameAudio.Play(SoundCue.Error);
                ShowNotice(selected != null && selected.level < MinimumParentLevel
                    ? $"親として選択するにはLv.{MinimumParentLevel}以上が必要です。"
                    : "このモンスターは選択できません。");
                RefreshAll();
                return;
            }

            if ((selectingParent == 0 && uniqueId == parentBUniqueId) ||
                (selectingParent == 1 && uniqueId == parentAUniqueId))
            {
                GameAudio.Play(SoundCue.Error);
                ShowNotice("同じ個体は2回選択できません。");
                return;
            }

            GameAudio.Play(SoundCue.Confirm);
            if (selectingParent == 0)
            {
                parentAUniqueId = uniqueId;
                if (string.IsNullOrEmpty(parentBUniqueId))
                    selectingParent = 1;
            }
            else
            {
                parentBUniqueId = uniqueId;
            }

            materialStepsA = 0;
            materialStepsB = 0;
            InvalidatePreview();
            if (NewMonsterMode) page = 0;
            RefreshAll();
            if (listScroll != null)
                listScroll.verticalNormalizedPosition = 1f;
        }

        private void InvalidatePreview()
        {
            previewChild = null;
            previewIsSpecial = false;
            if (previewText != null)
                previewText.text = "結果はまだ確定していません。「結果をプレビュー」を押してください。";
            SetIcon(previewIcon, null);
        }

        private void Preview()
        {
            EnsureReferences();
            if (breedingManager == null)
            {
                ShowNotice("BreedingManagerが見つかりません。");
                return;
            }

            if (!breedingManager.TryGetOffer(
                    parentAUniqueId, parentBUniqueId,
                    materialStepsA, materialStepsB,
                    out BreedingMaterialOffer offer, out string error))
            {
                InvalidatePreview();
                ShowNotice(error);
                RefreshAll();
                return;
            }

            MonsterSO child = offer.child;
            previewChild = child;
            previewIsSpecial = offer.isSpecial;
            string mode = offer.isSpecial
                ? FormatRecipeKind(offer.recipeKind)
                : "通常配合";
            string newMarker = monsterManager != null && !monsterManager.HasAcquiredMonster(child.monsterId)
                ? "<color=#FFE24A>NEW</color>  " : string.Empty;
            previewText.richText = true;
            previewText.text = mode + "\n" + newMarker + child.displayName +
                "   (Stage " + child.appearanceStage + ")" +
                "\n配合値 " + child.breedingValue +
                "  /  成功率 " + offer.successPercent + "％" +
                (breedingManager.ProtectParentsOnFailure
                    ? "\n※失敗時も親2体は保護されます。"
                    : "\n※失敗しても親2体は消費されます。");
            SetIcon(previewIcon, child.icon != null ? child.icon : child.sprite);
            ShowNotice("プレビュー完了。「この結果で配合」を押して最終確認してください。");
            RefreshAll();
        }

        private void OpenConfirmation()
        {
            EnsureReferences();
            if (adPending || previewChild == null || breedingManager == null)
                return;

            if (!breedingManager.TryGetOffer(
                    parentAUniqueId, parentBUniqueId,
                    materialStepsA, materialStepsB,
                    out BreedingMaterialOffer offer, out string error) ||
                offer.child != previewChild || offer.isSpecial != previewIsSpecial)
            {
                InvalidatePreview();
                RefreshAll();
                ShowNotice(string.IsNullOrEmpty(error)
                    ? "配合結果が変わりました。もう一度プレビューしてください。" : error);
                return;
            }

            OwnedMonsterRecord a = monsterManager.FindOwnedMonster(parentAUniqueId);
            OwnedMonsterRecord b = monsterManager.FindOwnedMonster(parentBUniqueId);
            if (a == null || b == null)
            {
                InvalidatePreview();
                RefreshAll();
                ShowNotice("親モンスターが所持一覧に見つかりません。");
                return;
            }

            useCharm = false;
            useInsurance = false;
            insuranceGold = offer.insuranceGold;
            EnsureCharmButton();
            EnsureInsuranceButton();
            var adLabel = confirmAdButton != null ? confirmAdButton.GetComponentInChildren<TMP_Text>(true) : null;
            if (adLabel != null) adLabel.text = RewardedAdManager.CanSkip ? "＋15％で配合" : "広告を見て＋15％で配合";
            float adRate = BreedingManager.GetRewardedAdSuccessPercent(offer.successPercent);
            adAddsChance = adRate > offer.successPercent;
            confirmationDescription =
                $"配合成功率 {offer.successPercent}％ ／ ＋15補正後 {adRate}％\n\n" +
                FormatMonster(a) + "\n＋\n" + FormatMonster(b) +
                "\n\n" + FormatMaterialCost(offer.materialA, offer.requiredA) +
                "\n" + FormatMaterialCost(offer.materialB, offer.requiredB) +
                "\n\n成功: 【" + offer.child.displayName + "】獲得";
            ShowConfirmationStatus(null);
            confirmationVersion++;
            confirmationOverlay.SetActive(true);
            UpdateConfirmationButtons();
        }

        private void ConfirmWithAd()
        {
            if (adPending || confirmationOverlay == null || !confirmationOverlay.activeInHierarchy)
                return;

            if (!ValidateConfirmation(out BreedingMaterialOffer offer)) return;
            if (useInsurance && (offer.insuranceGold != insuranceGold || !CanPayInsurance()))
            {
                insuranceGold = offer.insuranceGold;
                UpdateConfirmationButtons();
                ShowConfirmationStatus("保険料または所持ゴールドを確認してください。");
                return;
            }
            if (offer.successPercent >= 100)
            {
                adAddsChance = false;
                UpdateConfirmationButtons();
                ShowConfirmationStatus("成功率はすでに100％です。");
                return;
            }

            var ads = RewardedAdManager.Instance;
            if (ads == null)
            {
                ShowConfirmationStatus("広告を利用できません。");
                return;
            }

            int version = confirmationVersion;
            string parentA = parentAUniqueId;
            string parentB = parentBUniqueId;
            adPending = true;
            UpdateConfirmationButtons();
            ShowConfirmationStatus(null);
            if (ads.TryShow(message =>
            {
                if (this == null) return;
                adPending = false;
                UpdateConfirmationButtons();
                if (!isActiveAndEnabled || version != confirmationVersion ||
                    confirmationOverlay == null || !confirmationOverlay.activeInHierarchy)
                    return;
                if (parentA != parentAUniqueId || parentB != parentBUniqueId ||
                    offer.stepsA != materialStepsA || offer.stepsB != materialStepsB ||
                    offer.child != previewChild || offer.isSpecial != previewIsSpecial)
                {
                    ShowConfirmationStatus("配合内容が変わりました。もう一度確認してください。");
                    return;
                }
                if (message == null) Confirm(true);
                else ShowConfirmationStatus(message);
            }, out string error)) return;

            adPending = false;
            UpdateConfirmationButtons();
            ShowConfirmationStatus(error);
        }

        private void UpdateConfirmationButtons()
        {
            bool canPay = !useInsurance || CanPayInsurance();
            bool canUseCharm = !useCharm || (PurchaseManager.Instance?.Charms ?? 0L) > 0L;
            if (confirmButton != null) confirmButton.interactable = !adPending && canPay && canUseCharm;
            if (cancelButton != null) cancelButton.interactable = !adPending;
            if (confirmAdButton != null) confirmAdButton.interactable = !adPending && adAddsChance && canPay && canUseCharm;
            if (charmButton != null)
            {
                long owned = PurchaseManager.Instance?.Charms ?? 0L;
                charmButton.interactable = !adPending && (useCharm || owned > 0L);
                charmLabel.text = $"配合のお守り（所持 {owned:N0}） {(useCharm ? "使用する" : "使用しない")}";
            }
            if (insuranceButton != null)
            {
                bool affordable = CanPayInsurance();
                insuranceButton.interactable = !adPending && (useInsurance || affordable);
                string cost = insuranceGold > 0L ? $"{insuranceGold:N0}G" : "利用不可";
                string state = useInsurance ? "加入する" : affordable ? "加入しない" : "ゴールド不足";
                insuranceLabel.text = $"{BreedingManager.ParentInsuranceName}（両親保護{MonsterGoldRules.InsurancePercent}％）\n保険料 {cost} ／ {state}";
                insuranceButton.GetComponent<Image>().color = useInsurance
                    ? new Color(0.34f, 0.51f, 0.31f, 1f) : new Color(0.39f, 0.31f, 0.18f, 1f);
            }
        }

        private bool CanPayInsurance() => insuranceGold > 0L && GameManager.Instance != null &&
            GameManager.Instance.Gold >= insuranceGold;

        private void EnsureCharmButton()
        {
            if (charmButton != null || confirmButton == null) return;
            var parent = confirmButton.transform.parent.parent;
            charmButton = ActionButton(parent, "UseBreedingCharm", "", 64f);
            charmLabel = charmButton.GetComponentInChildren<TMP_Text>(true);
            charmLabel.font = confirmationText.font;
            charmButton.onClick.AddListener(() =>
            {
                if (adPending || (!useCharm && !(PurchaseManager.Instance?.Charms > 0))) return;
                useCharm = !useCharm;
                if (useCharm) useInsurance = false;
                UpdateConfirmationButtons();
                ShowConfirmationStatus(null);
            });
        }

        private void EnsureInsuranceButton()
        {
            if (insuranceButton != null || confirmButton == null) return;
            var parent = confirmButton.transform.parent.parent;
            // Both the runtime-created card and the saved prefab use a vertical layout.
            // Make space for the extra choice without shrinking the confirmation actions.
            if (parent is RectTransform card && parent.GetComponent<VerticalLayoutGroup>() != null)
            {
                card.anchorMin = new Vector2(0.08f, 0.18f);
                card.anchorMax = new Vector2(0.92f, 0.82f);
                card.offsetMin = Vector2.zero;
                card.offsetMax = Vector2.zero;
                var textLayout = confirmationText.GetComponent<LayoutElement>();
                if (textLayout != null)
                {
                    textLayout.minHeight = 0f;
                    textLayout.preferredHeight = 300f;
                    textLayout.flexibleHeight = 1f;
                }
                confirmationText.enableAutoSizing = true;
                confirmationText.fontSizeMin = 18f;
                confirmationText.fontSizeMax = 27f;
            }
            insuranceButton = ActionButton(parent, "UseParentInsurance", "", 86f);
            insuranceLabel = insuranceButton.GetComponentInChildren<TMP_Text>(true);
            insuranceLabel.font = confirmationText.font;
            insuranceLabel.enableAutoSizing = true;
            insuranceLabel.fontSizeMin = 16f;
            insuranceLabel.fontSizeMax = 22f;
            insuranceLabel.rectTransform.offsetMin = new Vector2(76f, 3f);
            insuranceLabel.rectTransform.offsetMax = new Vector2(-8f, -3f);
            // A parchment insurance policy with a red wax seal, rendered as a crisp UI sprite.
            var icon = MakeRectObject("InsurancePolicyIcon", insuranceButton.transform, typeof(Image));
            var rect = icon.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(12f, 0f);
            rect.sizeDelta = new Vector2(56f, 56f);
            var image = icon.GetComponent<Image>();
            image.sprite = parentInsurancePolicyIcon != null ? parentInsurancePolicyIcon : PolicySprite();
            image.preserveAspect = true;
            image.raycastTarget = false;
            // Options precede the final confirm/cancel and rewarded-ad actions.
            charmButton.transform.SetSiblingIndex(confirmButton.transform.parent.GetSiblingIndex());
            insuranceButton.transform.SetSiblingIndex(confirmButton.transform.parent.GetSiblingIndex());
            insuranceButton.onClick.AddListener(() =>
            {
                if (adPending || (!useInsurance && !CanPayInsurance())) return;
                useInsurance = !useInsurance;
                if (useInsurance) useCharm = false;
                UpdateConfirmationButtons();
                ShowConfirmationStatus(null);
            });
        }

        private static Sprite PolicySprite()
        {
            if (policySprite != null) return policySprite;
            const int size = 32;
            var pixels = new Color32[size * size];
            void Fill(int x0, int y0, int x1, int y1, Color32 color)
            {
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++) pixels[y * size + x] = color;
            }
            Fill(4, 3, 27, 29, new Color32(80, 48, 29, 255));
            Fill(5, 4, 26, 28, new Color32(238, 200, 131, 255));
            Fill(7, 6, 24, 26, new Color32(255, 240, 191, 255));
            Fill(9, 23, 21, 24, new Color32(116, 75, 38, 255));
            Fill(9, 19, 22, 20, new Color32(176, 130, 70, 255));
            Fill(9, 16, 22, 17, new Color32(176, 130, 70, 255));
            Fill(9, 13, 18, 14, new Color32(176, 130, 70, 255));
            Fill(20, 2, 21, 8, new Color32(146, 45, 39, 255));
            Fill(24, 2, 25, 8, new Color32(146, 45, 39, 255));
            for (int y = 4; y <= 14; y++)
                for (int x = 17; x <= 29; x++)
                {
                    int dx = x - 23, dy = y - 9;
                    int d = dx * dx + dy * dy;
                    if (d <= 36) pixels[y * size + x] = d > 20
                        ? new Color32(126, 34, 33, 255) : new Color32(202, 66, 45, 255);
                    if (d <= 6) pixels[y * size + x] = new Color32(255, 194, 95, 255);
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = "ParentInsurancePolicy";
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            policySprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            policySprite.name = "ParentInsurancePolicy";
            return policySprite;
        }

        private void ShowConfirmationStatus(string message)
        {
            string parents = useCharm
                ? "成功・失敗どちらでも、お守り1個で親2体を保護します。"
                : useInsurance
                    ? $"親縁保険：{insuranceGold:N0}Gを消費。成功・失敗を問わず{MonsterGoldRules.InsurancePercent}％で親2体を保護します。お守りとの併用不可。"
                : breedingManager.ProtectParentsOnFailure
                    ? "成功時は親2体を消費し、失敗時は親2体を保護します。"
                    : "成功・失敗どちらでも親2体を消費します（装備は戻ります）。";
            confirmationText.richText = true;
            confirmationText.text = confirmationDescription + "\n失敗: 子の獲得なし\n" + parents;
            if (useCharm || useInsurance)
                confirmationText.text += "\n成功して親が残ると、親のSP（使用済み含む）は子へ継承されて0になります。Lv・習得/強化済みスキルは維持。";
            if (!string.IsNullOrEmpty(message)) confirmationText.text += "\n\n" + message;
        }

        private bool ValidateConfirmation(out BreedingMaterialOffer offer)
        {
            EnsureReferences();
            string error = string.Empty;
            offer = null;
            if (breedingManager != null && breedingManager.TryGetOffer(
                    parentAUniqueId, parentBUniqueId, materialStepsA, materialStepsB, out offer, out error) &&
                previewChild != null && previewChild == offer.child && previewIsSpecial == offer.isSpecial)
                return true;

            confirmationOverlay.SetActive(false);
            InvalidatePreview();
            ShowNotice("選択状態が変更されました。" +
                (string.IsNullOrEmpty(error) ? "再度プレビューしてください。" : error));
            RefreshAll();
            return false;
        }

        private void Confirm() => Confirm(false);

        private void Confirm(bool rewardedByAd)
        {
            if (adPending || confirmationOverlay == null || !confirmationOverlay.activeInHierarchy ||
                !ValidateConfirmation(out BreedingMaterialOffer offer)) return;
            if (useInsurance && (offer.insuranceGold != insuranceGold || !CanPayInsurance()))
            {
                insuranceGold = offer.insuranceGold;
                UpdateConfirmationButtons();
                ShowConfirmationStatus("保険料または所持ゴールドを確認してください。");
                return;
            }
            confirmationOverlay.SetActive(false);
            bool usedCharm = useCharm;
            bool usedInsurance = useInsurance;
            if (!breedingManager.TryBreed(
                    parentAUniqueId, parentBUniqueId,
                    materialStepsA, materialStepsB, rewardedByAd,
                    out OwnedMonsterRecord newborn, out bool succeeded, out string error,
                    out bool protectedParents, usedCharm, usedInsurance))
            {
                GameAudio.Play(SoundCue.Error);
                InvalidatePreview();
                ShowNotice(error);
                RefreshAll();
                return;
            }

            MonsterSO bornSpecies = previewChild;
            useCharm = false;
            useInsurance = false;
            parentAUniqueId = null;
            parentBUniqueId = null;
            previewChild = null;
            previewIsSpecial = false;
            materialStepsA = 0;
            materialStepsB = 0;
            selectingParent = 0;
            page = 0;
            if (succeeded)
            {
                TitleSO inheritedTitle = monsterCatalog != null && newborn != null
                    ? monsterCatalog.GetTitle(newborn.titleId) : null;
                string titleLabel = inheritedTitle != null
                    ? "継承称号: " + inheritedTitle.displayName
                    : "継承称号: なし";
                previewText.richText = true;
                previewText.text = "配合成功！\n" + MonsterNameBadge.Format(newborn, bornSpecies.displayName) +
                    " が仲間になりました！\n" + titleLabel +
                    " / 個体値は親から継承" +
                    (protectedParents ? "\n保護された親のSPは0になりました（Lv維持）" : string.Empty);
                SetIcon(previewIcon, bornSpecies.icon != null
                    ? bornSpecies.icon : bornSpecies.sprite);
                ShowNotice(usedCharm
                    ? "成功！新しい仲間を獲得し、お守りで親2体を保護しました。"
                    : usedInsurance
                        ? (protectedParents ? "成功！親縁保険で親2体も保護しました。" : "成功！親縁保険は外れ、親2体を消費しました。")
                        : "成功！仲間一覧に追加しました。");
            }
            else
            {
                previewText.text = protectedParents
                    ? "配合失敗…\n素材を失いましたが、親2体は保護されました。"
                    : "配合失敗…\n素材と親2体を失いました。";
                SetIcon(previewIcon, null);
                ShowNotice(usedInsurance
                    ? (protectedParents ? "配合失敗。親2体は保護されました（保険料消費）。" : "配合失敗。親縁保険は外れ、親2体を消費しました。")
                    : protectedParents ? "配合失敗。親2体は保護されました。" : "失敗しました。親2体は消費されました。");
            }
            RefreshAll();
        }

        private string FormatMonster(OwnedMonsterRecord record)
        {
            MonsterSO species = monsterCatalog != null
                ? monsterCatalog.GetMonster(record.monsterId) : null;
            TitleSO title = monsterCatalog != null
                ? monsterCatalog.GetTitle(record.titleId) : null;
            string titleName = title != null ? "《" + title.displayName + "》" : "";
            return titleName +
                MonsterNameBadge.Format(record, species != null ? species.displayName : record.monsterId) +
                " Lv." + record.level + "（個体値 " + GetTotalIv(record) + "）";
        }

        private static int GetTotalIv(OwnedMonsterRecord record)
        {
            MonsterIndividualValues iv = record != null
                ? record.individualValues : null;
            if (iv == null)
                return 0;
            return iv.hp + iv.mp + iv.attack + iv.magic +
                iv.defense + iv.magicDefense + iv.criticalRate +
                iv.criticalMultiplier + iv.moveSpeed +
                iv.attackSpeed + iv.attackRange;
        }

        private static string FormatMaterialCost(MaterialSO material, long amount)
        {
            return (material != null ? material.displayName : "素材なし") +
                " × " + amount.ToString("N0");
        }

        private void RefreshMaterialControls()
        {
            if (successRateText != null)
                successRateText.text = "配合成功率: " +
                    BreedingManager.GetEffectiveSuccessPercent(materialStepsA, materialStepsB).ToString("0.#") +
                    "％ （素材" + BreedingManager.EffectiveMaterialCostPerStep.ToString("N0") +
                    "個につき＋2%）";

            RefreshMaterialLine(true);
            RefreshMaterialLine(false);
        }

        private void RefreshMaterialLine(bool forA)
        {
            string id = forA ? parentAUniqueId : parentBUniqueId;
            MonsterSO species = null;
            if (monsterManager != null && monsterCatalog != null)
            {
                OwnedMonsterRecord record = monsterManager.FindOwnedMonster(id);
                if (record != null)
                    species = monsterCatalog.GetMonster(record.monsterId);
            }

            MaterialSO material = species != null ? species.uniqueMaterial : null;
            int steps = forA ? materialStepsA : materialStepsB;
            long amount = material != null && materialInventory != null
                ? materialInventory.GetAmount(material.materialId) : 0L;
            TMP_Text label = forA ? materialAText : materialBText;
            if (label != null)
            {
                label.text = (forA ? "親A素材: " : "親B素材: ") +
                    (material != null ? material.displayName : "未設定") +
                    "\n所持: " + amount.ToString("N0") +
                    " / 投入: " + (steps * BreedingManager.EffectiveMaterialCostPerStep).ToString("N0") +
                    "（" + steps + "/5）";
            }

            Button minus = forA ? materialAMinusButton : materialBMinusButton;
            Button plus = forA ? materialAPlusButton : materialBPlusButton;
            if (minus != null)
                minus.interactable = steps > 0;

            bool canAdd = false;
            if (species != null && material != null && breedingManager != null &&
                steps < BreedingManager.MaxMaterialStepsPerParent)
            {
                canAdd = breedingManager.TryGetOffer(
                    parentAUniqueId, parentBUniqueId,
                    materialStepsA + (forA ? 1 : 0),
                    materialStepsB + (forA ? 0 : 1),
                    out _, out _);
            }
            if (plus != null)
                plus.interactable = canAdd;
        }

        private void RefreshAll()
        {
            EnsureReferences();
            RefreshMaterialControls();
            OwnedMonsterRecord a = monsterManager != null ? monsterManager.FindOwnedMonster(parentAUniqueId) : null;
            OwnedMonsterRecord b = monsterManager != null ? monsterManager.FindOwnedMonster(parentBUniqueId) : null;
            UpdateSelectedCard(a, parentAText, parentAIcon, "親Aを選択");
            UpdateSelectedCard(b, parentBText, parentBIcon, "親Bを選択");
            RefreshParentLevelBonus(a, b);
            if (parentADetailButton != null)
                parentADetailButton.interactable = a != null;
            if (parentBDetailButton != null)
                parentBDetailButton.interactable = b != null;
            if (selectionHeader != null)
                selectionHeader.text = (selectingParent == 0 ? "親A" : "親B") +
                    (newMonsterToggle != null ? "を選択" : "を選択（各個体をタップ）");
            if (previewButton != null)
                previewButton.interactable =
                    !string.IsNullOrEmpty(parentAUniqueId) &&
                    !string.IsNullOrEmpty(parentBUniqueId) &&
                    breedingManager != null;
            if (breedButton != null)
                breedButton.interactable = previewChild != null;
            if (recipeOnlyToggle != null)
            {
                bool available = SingleSelectedParent() != null;
                recipeOnlyToggle.gameObject.SetActive(available);
                if (!available) recipeOnlyToggle.SetIsOnWithoutNotify(false);
            }
            CancelDiscoverySearch();
            discoveryTypes.Clear();
            discovery.Clear();
            RestoreParentColors();
            BuildCandidateSnapshot();
            if (NewMonsterMode && breedingManager != null && monsterManager != null)
                discoverySearch = StartCoroutine(PrioritizeNewMonsters());
            RefreshCandidateRows();
        }

        private void HandleParentLevelUp(OwnedMonsterRecord monster)
        {
            if (monster.uniqueId == parentAUniqueId || monster.uniqueId == parentBUniqueId ||
                (NewMonsterMode && monster.level == MinimumParentLevel))
                RefreshAll();
        }

        private void RefreshParentLevelBonus(OwnedMonsterRecord a, OwnedMonsterRecord b)
        {
            if (parentSelectionHint == null) return;
            if (a == null || b == null)
            {
                parentSelectionHint.text = originalParentSelectionHint;
                return;
            }

            long totalLevel = BreedingIndividualValueBonus.TotalLevel(a, b);
            int points = BreedingIndividualValueBonus.GetPoints(totalLevel);
            int targets = BreedingIndividualValueBonus.GetMaxTargetCount(a, b, points);
            string bonus = targets > 0 ? $"あり（最大{targets}項目に各＋{points}）" : "なし";
            parentSelectionHint.text = $"親の合計Lv.{totalLevel:N0}　個体値ボーナス{bonus}";
        }

        private void UpdateSelectedCard(
            OwnedMonsterRecord record, TMP_Text text, Image icon, string fallback)
        {
            if (record == null)
            {
                if (text != null) text.text = fallback;
                SetIcon(icon, null);
                return;
            }
            if (text != null)
            {
                text.richText = true;
                text.text = FormatMonster(record);
            }
            MonsterSO species = monsterCatalog != null
                ? monsterCatalog.GetMonster(record.monsterId) : null;
            SetIcon(icon, species == null ? null :
                species.icon != null ? species.icon : species.sprite);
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
            if (record == null)
                return null;
            string key = record.uniqueId ?? string.Empty;
            if (!statCache.TryGetValue(key, out CharacterStats stats))
            {
                MonsterSO monster = monsterCatalog != null
                    ? monsterCatalog.GetMonster(record.monsterId) : null;
                TitleSO title = monsterCatalog != null
                    ? monsterCatalog.GetTitle(record.titleId) : null;
                stats = StatCalculator.CalculateOwnedMonsterStats(
                    monster, record, title,
                    equipmentManager != null
                        ? equipmentManager.GetEquippedModifiers(
                            record.equippedItemUniqueIds)
                        : null);
                statCache[key] = stats;
            }
            return stats;
        }

        private void BuildCandidateSnapshot()
        {
            candidates.Clear();
            if (monsterManager == null)
                return;

            // Eligibility takes priority over the selected sort: eligible
            // monsters first, then protected monsters and low-level monsters.
            IReadOnlyList<OwnedMonsterRecord> owned = monsterManager.OwnedMonsters;
            int sortValue = sortDropdown != null ? sortDropdown.value : 0;
            int filterValue = statFilterDropdown != null
                ? statFilterDropdown.value : 0;
            int thresholdValue = thresholdDropdown != null
                ? thresholdDropdown.value : 0;

            OwnedMonsterRecord recipeParent = recipeOnlyToggle != null && recipeOnlyToggle.isOn
                ? SingleSelectedParent() : null;
            var matchingSpecies = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var filteredIndices = new List<int>(owned.Count);
            for (int i = 0; i < owned.Count; i++)
            {
                OwnedMonsterRecord record = owned[i];
                if (recipeParent != null && record != null)
                {
                    if (record.uniqueId == recipeParent.uniqueId || string.IsNullOrEmpty(record.monsterId))
                        continue;
                    bool matches;
                    if (BreedingManager.IsRaidBaby(recipeParent.monsterId) &&
                        string.Equals(recipeParent.monsterId, record.monsterId, StringComparison.OrdinalIgnoreCase))
                        matches = breedingManager != null && breedingManager.GetRecipeKind(recipeParent, record) ==
                            BreedingRecipeKind.RaidLineage;
                    else if (!matchingSpecies.TryGetValue(record.monsterId, out matches))
                    {
                        matches = breedingManager != null &&
                            breedingManager.GetRecipeKind(recipeParent.monsterId, record.monsterId) !=
                                BreedingRecipeKind.Unspecified;
                        matchingSpecies.Add(record.monsterId, matches);
                    }
                    if (!matches) continue;
                }
                if (record != null &&
                    InventoryProtectionIcons.MatchesCombinedStatFilter(
                        filterValue, record.isFavorite, record.isLocked))
                    filteredIndices.Add(i);
            }

            if (filterValue > 0 &&
                filterValue < InventoryStatFilter.Labels.Length &&
                filteredIndices.Count > 0)
            {
                InventoryStat selected = (InventoryStat)filterValue;
                if (thresholdValue < 3)
                {
                    var scores = new List<double>(filteredIndices.Count);
                    foreach (int index in filteredIndices)
                        scores.Add(GetValueForSorting(owned[index], selected));

                    scores.Sort((x, y) => y.CompareTo(x));
                    float fraction = thresholdValue == 0 ? 0.25f :
                        thresholdValue == 1 ? 0.5f : 0.75f;
                    int cutoff = Mathf.Clamp(
                        Mathf.CeilToInt(scores.Count * fraction) - 1,
                        0, scores.Count - 1);
                    double minimum = scores[cutoff];
                    filteredIndices.RemoveAll(index =>
                        GetValueForSorting(owned[index], selected) < minimum);
                }
                else
                {
                    filteredIndices.RemoveAll(index =>
                        Math.Abs(GetValueForSorting(owned[index], selected)) < 0.000001d);
                }
            }

            int[] stages = sortValue == OwnedMonsterListUI.StageSortIndex
                ? OwnedMonsterListUI.GetStageSortKeys(owned, filteredIndices, monsterCatalog) : null;
            filteredIndices.Sort((a, b) =>
            {
                OwnedMonsterRecord left = owned[a];
                OwnedMonsterRecord right = owned[b];
                int groupLeft = left.level < MinimumParentLevel ? 2 :
                    monsterManager.IsProtectedFromConsumption(left) ? 1 : 0;
                int groupRight = right.level < MinimumParentLevel ? 2 :
                    monsterManager.IsProtectedFromConsumption(right) ? 1 : 0;
                if (groupLeft != groupRight)
                    return groupLeft.CompareTo(groupRight);

                if (stages != null)
                    return OwnedMonsterListUI.CompareStage(stages[a], stages[b], a, b, ascending);

                int cmp;
                if (sortValue == 0)
                    cmp = b.CompareTo(a);
                else if (sortValue == 1)
                    cmp = right.level.CompareTo(left.level);
                else if (sortValue == InventoryStatFilter.Labels.Length + 1)
                    cmp = right.isFavorite.CompareTo(left.isFavorite);
                else if (sortValue == InventoryStatFilter.Labels.Length + 2)
                    cmp = right.isLocked.CompareTo(left.isLocked);
                else
                {
                    InventoryStat stat = (InventoryStat)(sortValue - 1);
                    cmp = GetValueForSorting(right, stat).CompareTo(
                        GetValueForSorting(left, stat));
                }

                if (cmp == 0) cmp = b.CompareTo(a);
                return ascending ? -cmp : cmp;
            });

            for (int i = 0; i < filteredIndices.Count; i++)
                candidates.Add(owned[filteredIndices[i]]);

            page = Mathf.Clamp(page, 0,
                Mathf.Max(0, (candidates.Count - 1) / PageSize));
        }

        private bool IsEligibleForDiscovery(OwnedMonsterRecord record) =>
            record != null && !string.IsNullOrEmpty(record.monsterId) &&
            record.level >= MinimumParentLevel &&
            !monsterManager.IsProtectedFromConsumption(record) &&
            !BreedingManager.IsRaidBoss(record.monsterId);

        private string DiscoveryType(OwnedMonsterRecord record)
        {
            if (discoveryTypes.TryGetValue(record, out string key)) return key;
            // Only a same-species raid-baby pair depends on individual ancestry.
            // Separate fully qualified babies from ordinary copies.
            bool lineage = BreedingManager.IsRaidBaby(record.monsterId);
            for (int i = 0; lineage && i < 2; i++)
                lineage = string.Equals(record.GetAncestor(i)?.monsterId, record.monsterId,
                    StringComparison.OrdinalIgnoreCase);
            key = record.monsterId.ToUpperInvariant() + (lineage ? ":LINEAGE" : "");
            discoveryTypes.Add(record, key);
            return key;
        }

        private bool ProducesUnacquiredMonster(OwnedMonsterRecord a, OwnedMonsterRecord b)
        {
            if (!IsEligibleForDiscovery(a) || !IsEligibleForDiscovery(b) ||
                a.uniqueId == b.uniqueId ||
                monsterManager.FindOwnedMonster(a.uniqueId) != a ||
                monsterManager.FindOwnedMonster(b.uniqueId) != b) return false;
            string first = DiscoveryType(a), second = DiscoveryType(b);
            if (string.CompareOrdinal(first, second) > 0)
                (first, second) = (second, first);
            var key = (first, second);
            if (!discoveryChildren.TryGetValue(key, out string childId))
            {
                childId = breedingManager.TryPreviewOwned(a.uniqueId, b.uniqueId,
                    out MonsterSO child, out _, out _) ? child.monsterId : null;
                // Cache only successful deterministic predictions, with a
                // bound to avoid excessive memory use on late-game inventories.
                if (childId != null && discoveryChildren.Count < 32768)
                    discoveryChildren[key] = childId;
            }
            // Acquisition history is deliberately evaluated live, not cached.
            return !string.IsNullOrEmpty(childId) && !monsterManager.HasAcquiredMonster(childId);
        }

        private void CancelDiscoverySearch()
        {
            if (discoverySearch != null)
            {
                StopCoroutine(discoverySearch);
                discoverySearch = null;
            }
            if (newMonsterToggleLabel != null) newMonsterToggleLabel.text = "新モンスター";
        }

        private bool HasUnacquiredSpecies()
        {
            if (monsterCatalog == null || monsterCatalog.Monsters == null) return true;
            foreach (MonsterSO species in monsterCatalog.Monsters)
                if (species != null && !string.IsNullOrEmpty(species.monsterId) &&
                    !monsterManager.HasAcquiredMonster(species.monsterId))
                    return true;
            return false;
        }

        private IEnumerator PrioritizeNewMonsters()
        {
            var eligible = candidates.FindAll(IsEligibleForDiscovery);
            // When replacing/selecting either slot, match the fixed opposite
            // parent (also when both slots have already been selected).
            string fixedId = selectingParent == 0 ? parentBUniqueId : parentAUniqueId;
            OwnedMonsterRecord fixedParent = monsterManager.FindOwnedMonster(fixedId);
            if (newMonsterToggleLabel != null) newMonsterToggleLabel.text = "検索中…";
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var plan = new BreedingDiscoveryPriority<OwnedMonsterRecord>();
            if (fixedParent != null)
            {
                if (IsEligibleForDiscovery(fixedParent))
                    foreach (OwnedMonsterRecord candidate in eligible)
                    {
                        if (ProducesUnacquiredMonster(fixedParent, candidate))
                            plan.SetPartner(candidate);
                        if (timer.ElapsedMilliseconds >= 6)
                        {
                            yield return null;
                            timer.Restart();
                        }
                    }
            }
            else if (HasUnacquiredSpecies())
            {
                // Group by result-affecting species/lineage rather than trying
                // every individual pair. Slice expensive searches across frames.
                foreach (int _ in plan.Scan(eligible, DiscoveryType, ProducesUnacquiredMonster))
                {
                    if (timer.ElapsedMilliseconds >= 6)
                    {
                        yield return null;
                        timer.Restart();
                    }
                }
            }

            // Publish atomically, so paging never observes an incomplete plan.
            discovery.CopyFrom(plan);
            discovery.Promote(candidates);
            page = 0;
            ApplyDiscoveryParentColors(fixedParent);
            if (newMonsterToggleLabel != null) newMonsterToggleLabel.text = "新モンスター";
            RefreshCandidateRows();
            if (listScroll != null) listScroll.verticalNormalizedPosition = 1f;
            discoverySearch = null;
        }

        private void RestoreParentColors()
        {
            Image a = parentAButton != null ? parentAButton.GetComponent<Image>() : null;
            Image b = parentBButton != null ? parentBButton.GetComponent<Image>() : null;
            if (!parentColorsCaptured && a != null && b != null)
            {
                parentABackground = a.color;
                parentBBackground = b.color;
                parentColorsCaptured = true;
            }
            if (parentColorsCaptured)
            {
                if (a != null) a.color = parentABackground;
                if (b != null) b.color = parentBBackground;
            }
        }

        private void ApplyDiscoveryParentColors(OwnedMonsterRecord fixedParent)
        {
            if (!IsEligibleForDiscovery(fixedParent)) return;
            Button fixedButton = selectingParent == 0 ? parentBButton : parentAButton;
            Button otherButton = selectingParent == 0 ? parentAButton : parentBButton;
            Image fixedImage = fixedButton != null ? fixedButton.GetComponent<Image>() : null;
            if (fixedImage != null && discovery.Matches.Count > 0) fixedImage.color = DiscoveryColors[0];
            OwnedMonsterRecord other = monsterManager.FindOwnedMonster(
                selectingParent == 0 ? parentAUniqueId : parentBUniqueId);
            if (other != null && IsEligibleForDiscovery(other) &&
                ProducesUnacquiredMonster(fixedParent, other))
            {
                if (fixedImage != null) fixedImage.color = DiscoveryColors[0];
                Image otherImage = otherButton != null ? otherButton.GetComponent<Image>() : null;
                if (otherImage != null) otherImage.color = DiscoveryColors[0];
            }
        }

        private static (string label, string color, Color background) GetRecipeVisuals(
            BreedingRecipeKind kind)
        {
            switch (kind)
            {
                case BreedingRecipeKind.UpperVariant:
                    return ("上位種変異配合", "#8BE7FF", new Color(0.16f, 0.35f, 0.43f));
                case BreedingRecipeKind.Special:
                    return ("特殊配合", "#E4BCFF", new Color(0.35f, 0.23f, 0.45f));
                case BreedingRecipeKind.RaidLineage:
                    return ("レイド血統配合", "#FFBE83", new Color(0.42f, 0.25f, 0.16f));
                case BreedingRecipeKind.UltraSpecial:
                    return ("超特殊配合", "#FFE388", new Color(0.42f, 0.32f, 0.15f));
                default:
                    return (string.Empty, string.Empty, new Color(0.19f, 0.27f, 0.35f));
            }
        }

        private static string FormatRecipeKind(BreedingRecipeKind kind)
        {
            var visual = GetRecipeVisuals(kind);
            return $"<color={visual.color}>★ {visual.label}</color>";
        }

        private void RefreshCandidateRows()
        {
            OwnedMonsterRecord singleParent = SingleSelectedParent();
            var partyIds = monsterManager != null
                ? new HashSet<string>(monsterManager.PartyMonsterUniqueIds)
                : null;
            var unavailableReasons = new List<string>(5);
            int start = page * PageSize;
            for (int i = 0; i < rows.Count; i++)
            {
                CandidateRow row = rows[i];
                int index = start + i;
                if (index >= candidates.Count)
                {
                    row.button.gameObject.SetActive(false);
                    continue;
                }

                row.button.gameObject.SetActive(true);
                OwnedMonsterRecord record = candidates[index];
                bool protectedMonster = monsterManager.IsProtectedFromConsumption(record);
                bool tooLow = record.level < MinimumParentLevel;
                bool raidBoss = BreedingManager.IsRaidBoss(record.monsterId);
                bool sameAsOtherParent = record.uniqueId ==
                    (selectingParent == 0 ? parentBUniqueId : parentAUniqueId);
                bool selected = record.uniqueId ==
                    (selectingParent == 0 ? parentAUniqueId : parentBUniqueId);
                MonsterSO species = monsterCatalog != null
                    ? monsterCatalog.GetMonster(record.monsterId) : null;
                string name = MonsterNameBadge.Format(record, species != null ? species.displayName : record.monsterId);
                unavailableReasons.Clear();
                if (partyIds != null && partyIds.Contains(record.uniqueId))
                    unavailableReasons.Add("パーティ編成中");
                if (record.isLocked) unavailableReasons.Add("ロック");
                if (record.isFavorite) unavailableReasons.Add("お気に入り");
                if (raidBoss) unavailableReasons.Add("レイドボス");
                if (tooLow) unavailableReasons.Add($"LV.{MinimumParentLevel}未満");
                if (sameAsOtherParent) unavailableReasons.Add("もう一方の親");
                string status = unavailableReasons.Count > 0
                    ? $"\n<color=#FF6B6B>[{string.Join("・", unavailableReasons)}]</color>"
                    : selected ? " [選択中]" : string.Empty;
                BreedingRecipeKind recipeKind = singleParent != null &&
                    record.uniqueId != singleParent.uniqueId && breedingManager != null
                    ? breedingManager.GetRecipeKind(singleParent, record)
                    : BreedingRecipeKind.Unspecified;
                bool hasRecipe = recipeKind != BreedingRecipeKind.Unspecified;
                TitleSO title = monsterCatalog != null
                    ? monsterCatalog.GetTitle(record.titleId) : null;
                string titlePrefix = title != null
                    ? "《" + title.displayName + "》" : "";
                string stageAndIvSummary = "Stage " +
                    (species != null ? species.appearanceStage : 0) +
                    " / 個体値合計 " + GetTotalIv(record);
                int sortValue = sortDropdown != null ? sortDropdown.value : 0;
                InventoryStat sortedStat = InventorySortVisuals.SelectedStat(sortValue);
                string levelLabel = sortValue == 1
                    ? InventorySortVisuals.Highlight(record.level.ToString())
                    : record.level.ToString();
                string header = titlePrefix + name + " Lv." + levelLabel + status;
                if (hasRecipe)
                    header += "\n" + FormatRecipeKind(recipeKind);
                bool newCandidate = discovery.Matches.TryGetValue(record, out int pairNumber);
                if (newCandidate)
                    header += pairNumber == BreedingDiscoveryPriority<OwnedMonsterRecord>.SharedPartner
                        ? "\n<color=#FFE24A>NEW候補（相手は選択後）</color>"
                        : $"\n<color=#FFE24A>NEW候補 #{pairNumber}</color>";
                string sortMetric = sortedStat == InventoryStat.All
                    ? string.Empty
                    : InventorySortVisuals.SortMetricLine(sortedStat,
                        GetValueForSorting(record, sortedStat), showIndividualValues);
                if (showIndividualValues)
                {
                    string ivText = OwnedMonsterDetailUI.FormatIndividualValues(
                        record.individualValues);
                    if (InventoryStatFilter.SupportsIndividualValues(sortedStat))
                        ivText = InventorySortVisuals.HighlightDisplayedStat(
                            ivText, sortedStat, true);
                    row.label.text = header + "\n" + ivText +
                        "\n" + stageAndIvSummary +
                        (InventoryStatFilter.SupportsIndividualValues(sortedStat) ||
                            sortMetric.Length == 0 ? "" : "\n" + sortMetric);
                }
                else
                {
                    row.label.text = header + "\n" + stageAndIvSummary +
                        (sortMetric.Length == 0 ? "" : "\n" + sortMetric);
                }
                float rowHeight = showIndividualValues
                    ? (sortMetric.Length > 0 &&
                        !InventoryStatFilter.SupportsIndividualValues(sortedStat)
                        ? 310f : 272f)
                    : (sortMetric.Length > 0 ? 137f : 104f);
                if (unavailableReasons.Count > 0)
                    rowHeight += 32f;
                if (hasRecipe)
                    rowHeight += 32f;
                if (newCandidate)
                    rowHeight += 32f;
                row.button.GetComponent<LayoutElement>().preferredHeight = rowHeight;
                row.label.GetComponent<LayoutElement>().preferredHeight =
                    rowHeight - 18f;
                SetIcon(row.icon, species != null
                    ? (species.icon != null ? species.icon : species.sprite) : null);
                row.button.interactable =
                    !tooLow && !protectedMonster && !sameAsOtherParent && !raidBoss;
                row.button.GetComponent<Image>().color = newCandidate
                    ? pairNumber == BreedingDiscoveryPriority<OwnedMonsterRecord>.SharedPartner
                        ? new Color(0.32f, 0.35f, 0.26f)
                        : DiscoveryColors[(pairNumber - 1) % DiscoveryColors.Length]
                    : selected
                        ? new Color(0.24f, 0.47f, 0.37f, 1f)
                        : GetRecipeVisuals(recipeKind).background;
                string capturedId = record.uniqueId;
                row.button.onClick.RemoveAllListeners();
                row.button.onClick.AddListener(() => SelectCandidate(capturedId));
                row.detailButton.onClick.RemoveAllListeners();
                row.detailButton.onClick.AddListener(() => OpenMonsterDetail(capturedId));
                row.detailButton.interactable = true;
            }

            int totalPages = Mathf.Max(1, (candidates.Count + PageSize - 1) / PageSize);
            if (pageText != null)
                pageText.text = (page + 1) + " / " + totalPages +
                    " （表示 " + candidates.Count + " / 所持 " +
                    (monsterManager != null ? monsterManager.OwnedMonsters.Count : 0) +
                    "体）";
            if (previousPageButton != null)
                previousPageButton.interactable = page > 0;
            if (nextPageButton != null)
                nextPageButton.interactable = page + 1 < totalPages;
        }

        private static void SetIcon(Image image, Sprite sprite)
        {
            if (image == null)
                return;
            image.sprite = sprite;
            image.enabled = sprite != null;
            image.preserveAspect = true;
        }

        private void ShowNotice(string message)
        {
            if (noticeText != null)
                noticeText.text = message ?? string.Empty;
        }

        public void Close()
        {
            GameAudio.Play(SoundCue.Back);
            MapBuildingUIRouter router = MapBuildingUIRouter.Instance;
            if (router != null && router.IsOpen &&
                router.CurrentBuilding == MapBuildingType.BreedingShop)
                router.CloseAll();
            else
                gameObject.SetActive(false);
            MapBuildingAccess.SuppressOpenFor(0.5f);
        }

        // The panel is a scene-placed prefab. Runtime creation is intentionally
        // disabled; this builder exists only to initially author the prefab.
#if UNITY_EDITOR
        // Editor-only asset creator also uses this initial construction code.
        // In normal gameplay CreateRuntime instantiates the saved Prefab.
        public static BreedingPanelUI BuildPrototype(Transform host)
        {
            // A town-only scene may not have any UI EventSystem yet.
            // The project uses the new Unity Input System.
            if (Application.isPlaying && EventSystem.current == null)
            {
                new GameObject("BreedingShopEventSystem",
                    typeof(EventSystem), typeof(InputSystemUIInputModule));
            }

            Canvas canvas = host != null ? host.GetComponentInParent<Canvas>() : null;
            if (canvas == null)
            {
                Canvas[] all = FindObjectsByType<Canvas>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i].isRootCanvas &&
                        all[i].gameObject.activeInHierarchy &&
                        all[i].isActiveAndEnabled &&
                        all[i].renderMode != RenderMode.WorldSpace)
                    {
                        canvas = all[i];
                        break;
                    }
                }
            }
            if (canvas == null)
            {
                GameObject canvasGo = new GameObject("BreedingShopCanvas",
                    typeof(RectTransform), typeof(Canvas),
                    typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 630;
                CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080f, 1920f);
                scaler.matchWidthOrHeight = 1f;
            }

            GameObject overlay = MakeRectObject("BreedingShopPanel", canvas.transform,
                typeof(Image), typeof(Canvas), typeof(GraphicRaycaster));
            overlay.SetActive(false);
            InventoryUiFactory.Stretch(overlay.GetComponent<RectTransform>());
            Image shade = overlay.GetComponent<Image>();
            shade.color = new Color(0.015f, 0.025f, 0.045f, 0.96f);
            shade.raycastTarget = true;
            Canvas top = overlay.GetComponent<Canvas>();
            top.overrideSorting = true;
            top.sortingOrder = 650;

            BreedingPanelUI panel = overlay.AddComponent<BreedingPanelUI>();

            GameObject card = MakeRectObject("BreedingCard", overlay.transform,
                typeof(Image), typeof(VerticalLayoutGroup));
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.045f, 0.065f);
            cardRect.anchorMax = new Vector2(0.955f, 0.935f);
            cardRect.offsetMin = Vector2.zero;
            cardRect.offsetMax = Vector2.zero;
            card.GetComponent<Image>().color = new Color(0.095f, 0.16f, 0.24f, 1f);
            VerticalLayoutGroup layout = card.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 12, 12);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            TMP_Text heading = Label(card.transform, "Heading", "モンスター配合屋", 31f, 43f);
            heading.alignment = TextAlignmentOptions.Center;
            panel.parentSelectionHint = Label(card.transform, "Helper",
                "親2体を選び、結果を確認して配合します", 18f, 30f);
            panel.parentSelectionHint.alignment = TextAlignmentOptions.Center;

            GameObject parentRow = LayoutRow(card.transform, "Parents", 88f);
            panel.parentAButton = ParentButton(parentRow.transform, "ParentA",
                "親Aを選択", out panel.parentAText, out panel.parentAIcon,
                out panel.parentADetailButton);
            panel.parentBButton = ParentButton(parentRow.transform, "ParentB",
                "親Bを選択", out panel.parentBText, out panel.parentBIcon,
                out panel.parentBDetailButton);

            GameObject preview = LayoutRow(card.transform, "Preview", 100f);
            preview.GetComponent<Image>().color = new Color(0.13f, 0.24f, 0.31f, 1f);
            panel.previewIcon = Icon(preview.transform, "ChildIcon", 66f);
            panel.previewText = Label(preview.transform, "ChildPreview",
                "親を2体選択してください。", 18f, 90f);
            LayoutElement previewTextLayout = panel.previewText.gameObject.GetComponent<LayoutElement>();
            previewTextLayout.flexibleWidth = 1f;
            panel.previewText.alignment = TextAlignmentOptions.MidlineLeft;

            panel.successRateText = Label(card.transform, "SuccessRate",
                "配合成功率: 80％", 22f, 38f);
            panel.successRateText.alignment = TextAlignmentOptions.Center;

            BuildMaterialInput(card.transform, "ParentAMaterials", "親A素材",
                out panel.materialAText, out panel.materialAMinusButton,
                out panel.materialAPlusButton);
            BuildMaterialInput(card.transform, "ParentBMaterials", "親B素材",
                out panel.materialBText, out panel.materialBMinusButton,
                out panel.materialBPlusButton);

            GameObject selectionBar = LayoutRow(card.transform,
                "SelectionAndIvToggle", 47f, false);
            panel.selectionHeader = Label(selectionBar.transform, "SelectionHeader",
                "親Aを選択", 21f, 39f);
            panel.selectionHeader.GetComponent<LayoutElement>().flexibleWidth = 1f;
            panel.selectionHeader.alignment = TextAlignmentOptions.MidlineLeft;
            panel.individualValuesToggle = CreateIndividualValuesToggle(
                selectionBar.transform);
            panel.newMonsterToggle = CreateIndividualValuesToggle(selectionBar.transform,
                "NewMonsterToggle", "新モンスター", 185f);

            // TMP dropdown templates are pre-generated by the editor baker,
            // using the same definitions as the owned monster inventory.
            GameObject filtersPrefab = Resources.Load<GameObject>(
                "UI/BreedingFilterControls");
            if (filtersPrefab != null)
            {
                GameObject filters = Instantiate(filtersPrefab, card.transform, false);
                filters.name = "BreedingFilterControls";
                Transform topFilters = filters.transform.Find("TopRow");
                Transform bottomFilters = filters.transform.Find("BottomRow");
                panel.sortDropdown = topFilters != null
                    ? topFilters.Find("SortDropdown")?.GetComponent<TMP_Dropdown>() : null;
                panel.statFilterDropdown = topFilters != null
                    ? topFilters.Find("StatFilter")?.GetComponent<TMP_Dropdown>() : null;
                panel.thresholdDropdown = bottomFilters != null
                    ? bottomFilters.Find("ThresholdFilter")?.GetComponent<TMP_Dropdown>() : null;
                panel.sortDirectionButton = bottomFilters != null
                    ? bottomFilters.Find("SortDirection")?.GetComponent<Button>() : null;
                panel.sortDirectionText = panel.sortDirectionButton != null
                    ? panel.sortDirectionButton.GetComponentInChildren<TMP_Text>() : null;
            }
            else
            {
                Debug.LogWarning(
                    "[BreedingPanelUI] 配合フィルターPrefabがありません。" +
                    " MixMaster/UI/配合フィルターPrefabを再生成 を実行してください。");
            }

            GameObject scrollBox = MakeRectObject("CandidateScroll", card.transform,
                typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollBox.GetComponent<Image>().color = new Color(0.065f, 0.105f, 0.155f, 1f);
            LayoutElement scrollSize = scrollBox.GetComponent<LayoutElement>();
            scrollSize.minHeight = 150f;
            scrollSize.flexibleHeight = 1f;
            scrollSize.preferredHeight = 540f;
            panel.listScroll = scrollBox.GetComponent<ScrollRect>();
            panel.listScroll.horizontal = false;
            panel.listScroll.vertical = true;
            panel.listScroll.inertia = true;
            panel.listScroll.scrollSensitivity = 28f;
            panel.listScroll.movementType = ScrollRect.MovementType.Clamped;

            GameObject viewport = MakeRectObject("Viewport", scrollBox.transform,
                typeof(Image), typeof(Mask));
            InventoryUiFactory.Stretch(viewport.GetComponent<RectTransform>());
            viewport.GetComponent<Image>().color = Color.white;
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            panel.listScroll.viewport = viewport.GetComponent<RectTransform>();

            GameObject content = MakeRectObject("Content", viewport.transform,
                typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = Vector2.zero;
            VerticalLayoutGroup listLayout = content.GetComponent<VerticalLayoutGroup>();
            listLayout.padding = new RectOffset(6, 6, 6, 6);
            listLayout.spacing = 7f;
            listLayout.childControlWidth = true;
            listLayout.childControlHeight = true;
            listLayout.childForceExpandWidth = true;
            listLayout.childForceExpandHeight = false;
            ContentSizeFitter sizeFitter = content.GetComponent<ContentSizeFitter>();
            sizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            panel.listContent = contentRect;
            panel.listScroll.content = contentRect;
            ScrollViewLayout.Prepare(panel.listScroll);

            for (int i = 0; i < PageSize; i++)
                panel.rows.Add(CreateCandidateRow(content.transform, i));

            GameObject paging = LayoutRow(card.transform, "Pages", 49f, false);
            panel.previousPageButton = ActionButton(paging.transform, "Previous", "◀ 前", 43f);
            panel.pageText = Label(paging.transform, "PageNumber", "1 / 1", 20f, 43f);
            panel.pageText.alignment = TextAlignmentOptions.Center;
            panel.pageText.GetComponent<LayoutElement>().flexibleWidth = 1f;
            panel.nextPageButton = ActionButton(paging.transform, "Next", "次 ▶", 43f);

            panel.noticeText = Label(card.transform, "Notice", "", 17f, 52f);
            panel.noticeText.color = new Color(1f, 0.87f, 0.65f, 1f);
            panel.noticeText.alignment = TextAlignmentOptions.Center;
            panel.noticeText.enableWordWrapping = true;

            GameObject controls = LayoutRow(card.transform, "Actions", 59f);
            panel.previewButton = ActionButton(
                controls.transform, "PreviewButton", "結果をプレビュー", 50f);
            panel.breedButton = ActionButton(
                controls.transform, "BreedButton", "この結果で配合", 50f);
            panel.breedButton.GetComponent<Image>().color =
                new Color(0.19f, 0.43f, 0.32f, 1f);
            panel.closeButton = ActionButton(card.transform, "CloseButton", "閉じる", 43f);

            GameObject confirmation = MakeRectObject("ConfirmOverlay", overlay.transform,
                typeof(Image));
            InventoryUiFactory.Stretch(confirmation.GetComponent<RectTransform>());
            confirmation.GetComponent<Image>().color =
                new Color(0f, 0f, 0f, 0.83f);
            confirmation.transform.SetAsLastSibling();
            GameObject popup = MakeRectObject("ConfirmCard", confirmation.transform,
                typeof(Image), typeof(VerticalLayoutGroup));
            RectTransform popupRect = popup.GetComponent<RectTransform>();
            popupRect.anchorMin = new Vector2(0.12f, 0.27f);
            popupRect.anchorMax = new Vector2(0.88f, 0.73f);
            popupRect.offsetMin = Vector2.zero;
            popupRect.offsetMax = Vector2.zero;
            popup.GetComponent<Image>().color = new Color(0.14f, 0.20f, 0.27f, 1f);
            VerticalLayoutGroup popupLayout = popup.GetComponent<VerticalLayoutGroup>();
            popupLayout.padding = new RectOffset(25, 25, 28, 25);
            popupLayout.spacing = 17f;
            popupLayout.childControlWidth = true;
            popupLayout.childControlHeight = true;
            popupLayout.childForceExpandWidth = true;
            popupLayout.childForceExpandHeight = false;
            panel.confirmationText = Label(popup.transform,
                "ConfirmDescription", "", 27f, 400f);
            panel.confirmationText.alignment = TextAlignmentOptions.Center;
            panel.confirmationText.GetComponent<LayoutElement>().flexibleHeight = 1f;
            GameObject confirmButtons = LayoutRow(popup.transform, "ConfirmActions", 85f);
            panel.confirmButton = ActionButton(confirmButtons.transform,
                "Confirm", "配合を確定", 85f);
            panel.confirmButton.GetComponent<Image>().color =
                new Color(0.26f, 0.50f, 0.33f, 1f);
            panel.cancelButton = ActionButton(confirmButtons.transform,
                "Cancel", "キャンセル", 85f);
            panel.confirmAdButton = ActionButton(popup.transform,
                "ConfirmWithAd", "広告を見て＋15％で配合", 72f);
            panel.confirmAdButton.GetComponent<Image>().color = new Color(0.27f, 0.38f, 0.54f, 1f);
            confirmation.SetActive(false);
            panel.confirmationOverlay = confirmation;

            // The standard monster detail prefab is reused as a top-most modal.
            GameObject detailPrefab = Resources.Load<GameObject>(
                "UI/BreedingMonsterDetailPanel");
            if (detailPrefab != null)
            {
                GameObject detailObject =
                    Instantiate(detailPrefab, overlay.transform, false);
                detailObject.name = "BreedingMonsterDetail";
                detailObject.transform.SetAsLastSibling();
                panel.detailPanel = detailObject.GetComponent<OwnedMonsterDetailUI>();
                detailObject.SetActive(false);
            }
            else
            {
                Debug.LogWarning(
                    "[BreedingPanelUI] Resources/UI/BreedingMonsterDetailPanel.prefab がありません。");
            }
            panel.WireButtons();
            return panel;
        }
#endif

        private static Toggle CreateIndividualValuesToggle(Transform parent,
            string name = "IndividualValuesToggle", string label = "個体値表示", float width = 280f)
        {
            GameObject root = MakeRectObject(name, parent,
                typeof(Image), typeof(Toggle), typeof(HorizontalLayoutGroup),
                typeof(LayoutElement));
            Image background = root.GetComponent<Image>();
            background.color = new Color(0.19f, 0.28f, 0.36f, 1f);
            LayoutElement element = root.GetComponent<LayoutElement>();
            element.preferredWidth = width;
            element.minWidth = width - 40f;
            element.flexibleWidth = 0f;
            element.preferredHeight = 40f;

            HorizontalLayoutGroup group = root.GetComponent<HorizontalLayoutGroup>();
            group.padding = new RectOffset(8, 8, 6, 6);
            group.spacing = 8f;
            group.childAlignment = TextAnchor.MiddleCenter;
            group.childControlWidth = true;
            group.childControlHeight = true;
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = false;

            GameObject checkbox = MakeRectObject("Checkbox", root.transform,
                typeof(Image), typeof(LayoutElement));
            Image checkboxImage = checkbox.GetComponent<Image>();
            checkboxImage.color = new Color(0.08f, 0.12f, 0.17f, 1f);
            LayoutElement checkboxLayout = checkbox.GetComponent<LayoutElement>();
            checkboxLayout.preferredWidth = 30f;
            checkboxLayout.preferredHeight = 30f;
            checkboxLayout.flexibleWidth = 0f;

            GameObject check = MakeRectObject("Checkmark", checkbox.transform,
                typeof(Image));
            RectTransform checkRect = check.GetComponent<RectTransform>();
            InventoryUiFactory.Stretch(checkRect);
            checkRect.offsetMin = new Vector2(8f, 8f);
            checkRect.offsetMax = new Vector2(-8f, -8f);
            Image checkImage = check.GetComponent<Image>();
            checkImage.color = new Color(0.40f, 0.91f, 0.56f, 1f);

            TMP_Text caption = Label(root.transform, "Label", label, 19f, 35f);
            caption.alignment = TextAlignmentOptions.Center;
            caption.GetComponent<LayoutElement>().flexibleWidth = 1f;

            Toggle toggle = root.GetComponent<Toggle>();
            toggle.targetGraphic = checkboxImage;
            toggle.graphic = checkImage;
            toggle.SetIsOnWithoutNotify(false);
            // Let Toggle control the checkmark graphic alpha; disabling the
            // GameObject here would prevent the tick from ever appearing.
            return toggle;
        }

        private static void BuildMaterialInput(
            Transform parent, string name, string caption,
            out TMP_Text label, out Button minus, out Button plus)
        {
            GameObject row = LayoutRow(parent, name, 46f);
            row.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(9, 9, 4, 4);
            label = Label(row.transform, "MaterialInfo", caption, 17f, 38f);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.GetComponent<LayoutElement>().flexibleWidth = 1f;
            minus = ActionButton(row.transform, "Decrease", "－", 34f);
            plus = ActionButton(row.transform, "Increase", "＋", 34f);
            foreach (Button button in new[] { minus, plus })
            {
                LayoutElement element = button.GetComponent<LayoutElement>();
                element.preferredWidth = 52f;
                element.flexibleWidth = 0f;
            }
        }

        private static GameObject MakeRectObject(
            string name, Transform parent, params Type[] extras)
        {
            Type[] components = new Type[extras.Length + 1];
            components[0] = typeof(RectTransform);
            Array.Copy(extras, 0, components, 1, extras.Length);
            GameObject go = new GameObject(name, components);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void SetHeight(GameObject go, float height)
        {
            LayoutElement layout = go.GetComponent<LayoutElement>() ??
                go.AddComponent<LayoutElement>();
            layout.preferredHeight = height;
        }

        private static TMP_Text Label(
            Transform parent, string name, string value, float fontSize, float height)
        {
            TMP_Text label = InventoryUiFactory.Text(parent, name,
                value, Vector2.zero, new Vector2(700f, height), fontSize);
            SetHeight(label.gameObject, height);
            label.enableWordWrapping = true;
            return label;
        }

        private static GameObject LayoutRow(
            Transform parent, string name, float height, bool colored = true)
        {
            GameObject row = MakeRectObject(name, parent,
                typeof(Image), typeof(HorizontalLayoutGroup),
                typeof(LayoutElement));
            SetHeight(row, height);
            row.GetComponent<Image>().color = colored
                ? new Color(0.16f, 0.23f, 0.30f, 1f) : new Color(0f, 0f, 0f, 0f);
            row.GetComponent<Image>().raycastTarget = false;
            HorizontalLayoutGroup group = row.GetComponent<HorizontalLayoutGroup>();
            group.padding = new RectOffset(9, 9, 7, 7);
            group.spacing = 12f;
            group.childControlWidth = true;
            group.childControlHeight = true;
            group.childForceExpandWidth = true;
            group.childForceExpandHeight = true;
            group.childAlignment = TextAnchor.MiddleCenter;
            return row;
        }

        private static Button ActionButton(
            Transform parent, string name, string title, float height)
        {
            Button button = InventoryUiFactory.Button(parent, name, title,
                Vector2.zero, new Vector2(340f, height));
            SetHeight(button.gameObject, height);
            return button;
        }

        private static Image Icon(Transform parent, string name, float width)
        {
            GameObject iconGo = MakeRectObject(name, parent, typeof(Image),
                typeof(LayoutElement));
            Image img = iconGo.GetComponent<Image>();
            img.enabled = false;
            img.preserveAspect = true;
            img.raycastTarget = false;
            LayoutElement le = iconGo.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
            le.preferredHeight = width;
            le.flexibleWidth = 0f;
            return img;
        }

        private static Button ParentButton(
            Transform parent, string name, string caption,
            out TMP_Text label, out Image icon, out Button details)
        {
            GameObject objectGo = MakeRectObject(name, parent,
                typeof(Image), typeof(Button),
                typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            Image img = objectGo.GetComponent<Image>();
            img.color = new Color(0.23f, 0.32f, 0.40f, 1f);
            Button button = objectGo.GetComponent<Button>();
            button.targetGraphic = img;
            objectGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
            HorizontalLayoutGroup group = objectGo.GetComponent<HorizontalLayoutGroup>();
            group.spacing = 8f;
            group.padding = new RectOffset(4, 4, 3, 3);
            group.childControlWidth = true;
            group.childControlHeight = true;
            group.childForceExpandWidth = true;
            group.childForceExpandHeight = true;
            icon = Icon(objectGo.transform, "SpeciesIcon", 43f);
            label = Label(objectGo.transform, "SpeciesLabel", caption, 16f, 73f);
            label.GetComponent<LayoutElement>().flexibleWidth = 1f;
            label.alignment = TextAlignmentOptions.Center;
            details = ActionButton(objectGo.transform, "ShowParentDetail", "詳細", 45f);
            LayoutElement buttonLayout = details.GetComponent<LayoutElement>();
            buttonLayout.preferredWidth = 73f;
            buttonLayout.flexibleWidth = 0f;
            return button;
        }

        private static CandidateRow CreateCandidateRow(Transform parent, int rowNumber)
        {
            GameObject row = MakeRectObject("Monster_" + rowNumber, parent,
                typeof(Image), typeof(Button),
                typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.GetComponent<Image>().color = new Color(0.19f, 0.27f, 0.35f, 1f);
            Button button = row.GetComponent<Button>();
            button.targetGraphic = row.GetComponent<Image>();
            SetHeight(row, 104f);
            HorizontalLayoutGroup group = row.GetComponent<HorizontalLayoutGroup>();
            group.padding = new RectOffset(9, 9, 6, 6);
            group.spacing = 15f;
            group.childAlignment = TextAnchor.MiddleLeft;
            group.childControlWidth = true;
            group.childControlHeight = true;
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = false;
            Image icon = Icon(row.transform, "Icon", 85f);
            TMP_Text label = Label(row.transform, "MonsterInfo", "", 24f, 86f);
            label.GetComponent<LayoutElement>().flexibleWidth = 1f;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            Button details = ActionButton(row.transform, "DetailsButton", "詳細", 76f);
            LayoutElement detailsLayout = details.GetComponent<LayoutElement>();
            detailsLayout.preferredWidth = 116f;
            detailsLayout.flexibleWidth = 0f;
            return new CandidateRow
            {
                button = button, detailButton = details, icon = icon, label = label
            };
        }
    }
}
