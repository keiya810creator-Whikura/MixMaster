using System;
using MixMaster.Core;
using MixMaster.World;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>
    /// Dungeon entrance: map-wide title-rate upgrade, challenge and close.
    /// All controls are authored in the scene prefab and reused by the router.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DungeonEntrancePanelUI : MonoBehaviour
    {
        [Header("Optional map override")]
        [SerializeField] private MapSO mapOverride;
        [SerializeField] private string mapIdOverride;

        [Header("Dungeon generation settings")]
        [Tooltip("Enabled: use the DungeonManager default generation settings " +
            "configured in the Manager Settings Prefab Inspector.")]
        [SerializeField] private bool useManagerDungeonSettings = true;
        [SerializeField] private DungeonGenerationSettings generationSettings =
            new DungeonGenerationSettings();

        [Header("UI references")]
        [SerializeField] private TMP_Text mapNameText;
        [SerializeField] private Image materialIcon;
        [SerializeField] private TMP_Text materialNameText;
        [SerializeField] private TMP_Text materialCountText;
        [SerializeField] private TMP_Text levelText;
        [SerializeField] private TMP_Text rateText;
        [SerializeField] private TMP_Text upgradeCostText;
        [SerializeField] private TMP_Text noticeText;
        [SerializeField] private Button upgradeButton;
        [SerializeField] private Button challengeButton;
        [SerializeField] private Button closeButton;

        private AltarManager altar;
        private MaterialInventoryManager materials;
        private MapManager maps;
        private MapSO resolvedMap;
        private string currentMapId = string.Empty;
        private bool listening;
        private bool buttonsWired;
        private FacilityAccordionCard titleRateCard;
        private Button titlePurchaseMax;
        private ScrollRect upgradeScroll;
        private string cardMapId;
        private FacilityUpgradeSheet upgradeDetails;

        [Serializable]
        private sealed class DungeonUpgradeRow
        {
            public DungeonUpgradeType type;
            public TMP_Text heading;
            public TMP_Text effect;
            public TMP_Text cost;
            public TMP_Text applied;
            public Button upgradeButton;
            public Button minButton;
            public Button minusButton;
            public Button plusButton;
            public Button maxButton;
            [NonSerialized] public FacilityAccordionCard card;
            [NonSerialized] public Button purchaseMax;
        }

        [SerializeField] private DungeonUpgradeRow[] dungeonUpgradeRows = Array.Empty<DungeonUpgradeRow>();

        private void Awake()
        {
            WireButtons();
        }

        private void WireButtons()
        {
            if (buttonsWired || upgradeButton == null ||
                challengeButton == null || closeButton == null)
                return;
            ExpandLegacyCard();
            EnsureResearchRow();
            ResizeUpgradeButtons();
            BuildUpgradeCards();
            titlePurchaseMax = MaxUpgradeButton.Beside(upgradeButton, UpgradeTitleMaximum);
            foreach (DungeonUpgradeRow row in dungeonUpgradeRows)
            {
                if (row == null || row.upgradeButton == null) continue;
                DungeonUpgradeType type = row.type;
                row.purchaseMax = MaxUpgradeButton.Beside(row.upgradeButton, () => UpgradeDungeonMaximum(type));
                var applyMaxLabel = row.maxButton?.GetComponentInChildren<TMP_Text>(true);
                if (applyMaxLabel != null) applyMaxLabel.text = "適用MAX";
            }
            var titleUpgradeLabel = upgradeButton.GetComponentInChildren<TMP_Text>(true);
            if (titleUpgradeLabel != null)
                titleUpgradeLabel.text = titleRateCard != null ? "称号付与率を強化（長押し可）" :
                    "ダンジョン素材を投入して強化（長押しで連続レベルアップ）";
            HoldToUpgradeButton.Attach(
                upgradeButton, TryUpgradeTitleRate, SaveUpgradeProgress);
            challengeButton.onClick.AddListener(Challenge);
            EdgeBackNavigation.Bind(closeButton, transform).onClick.AddListener(Close);
            foreach (DungeonUpgradeRow row in dungeonUpgradeRows)
            {
                if (row == null) continue;
                DungeonUpgradeType type = row.type;
                HoldToUpgradeButton.Attach(row.upgradeButton,
                    () => TryUpgradeDungeon(type), SaveUpgradeProgress);
                row.minButton.onClick.AddListener(() => SetDungeonAppliedLevel(type, 0));
                row.minusButton.onClick.AddListener(() => AdjustDungeonAppliedLevel(type, -1));
                row.plusButton.onClick.AddListener(() => AdjustDungeonAppliedLevel(type, 1));
                row.maxButton.onClick.AddListener(() => SetDungeonAppliedLevel(type,
                    altar != null ? altar.GetDungeonUpgradeLevel(currentMapId, type) : 0));
            }
            buttonsWired = true;
        }

        private void ResizeUpgradeButtons()
        {
            // The title-rate button spans the card width. Grow its height
            // into the existing gap above the upgrade list.
            if (upgradeButton.transform is RectTransform titleRect)
                titleRect.sizeDelta = new Vector2(titleRect.sizeDelta.x,
                    Mathf.Max(titleRect.sizeDelta.y, 72f));

            foreach (DungeonUpgradeRow row in dungeonUpgradeRows)
            {
                if (row?.upgradeButton == null ||
                    !(row.upgradeButton.transform is RectTransform buttonRect))
                    continue;

                // Row buttons are right/top anchored; keep the right edge
                // and grow left/down without touching the applied-level controls.
                buttonRect.sizeDelta = new Vector2(Mathf.Max(buttonRect.sizeDelta.x, 180f),
                    Mathf.Max(buttonRect.sizeDelta.y, 62f));

                // Give the cost label the remaining width, including on narrow screens.
                if (row.cost != null && row.cost.transform.parent == buttonRect.parent)
                {
                    RectTransform cost = row.cost.rectTransform;
                    cost.anchorMin = new Vector2(0f, cost.anchorMin.y);
                    cost.anchorMax = new Vector2(1f, cost.anchorMax.y);
                    cost.offsetMin = new Vector2(12f, cost.offsetMin.y);
                    cost.offsetMax = new Vector2(-Mathf.Max(204f, buttonRect.sizeDelta.x + 24f),
                        cost.offsetMax.y);
                }
            }
        }

        private void BuildUpgradeCards()
        {
            var panelCard = transform.Find("DungeonEntrancePanelCard");
            upgradeScroll = panelCard != null ?
                panelCard.Find("DungeonUpgradeScroll")?.GetComponent<ScrollRect>() : null;
            if (upgradeScroll == null || upgradeScroll.content == null ||
                levelText == null || rateText == null || upgradeCostText == null) return;
            RectTransform content = upgradeScroll.content;
            upgradeDetails = new FacilityUpgradeSheet(transform, "DungeonUpgradeSheet");
            FacilityAccordionCard.Stack(content, 12, 10f, true);
            upgradeScroll.horizontal = false;

            // Move the title-rate controls into the same scroll as the other
            // upgrade categories. Challenge, close and notice stay outside it.
            RectTransform titleRoot = FacilityAccordionCard.Rect(content, "TitleRateFoldout");
            titleRoot.SetAsFirstSibling();
            titleRateCard = new FacilityAccordionCard(titleRoot, levelText);
            levelText.gameObject.SetActive(false);
            levelText = titleRateCard.Title;
            FacilityAccordionCard.MoveText(titleRateCard.Body, rateText, 34f);
            FacilityAccordionCard.MoveText(titleRateCard.Body, upgradeCostText, 32f);
            FacilityAccordionCard.Text(titleRateCard.Body, "UpgradeHint", "長押しで連続レベルアップ", 30f, titleRateCard.Title);
            FacilityAccordionCard.MoveButton(titleRateCard.Body, upgradeButton, 76f);
            titleRateCard.UseSheet(upgradeDetails, () => "称号付与率強化");
            if (upgradeScroll.transform is RectTransform listRect)
                listRect.offsetMax = new Vector2(listRect.offsetMax.x, -284f);

            // Every category has its own measured header and body. Reuse the
            // actual authored buttons so all existing long-press / Apply
            // controls and listeners remain wired, including legacy row 7.
            foreach (DungeonUpgradeRow row in dungeonUpgradeRows)
            {
                if (row?.heading == null || !(row.heading.transform.parent is RectTransform root)
                    || root.parent != content) continue;
                row.card = new FacilityAccordionCard(root, row.heading);
                row.heading = row.card.Title;
                FacilityAccordionCard.MoveText(row.card.Body, row.effect, 34f);
                FacilityAccordionCard.MoveText(row.card.Body, row.cost, 32f);
                FacilityAccordionCard.Text(row.card.Body, "UpgradeHint", "長押しで連続レベルアップ", 30f, row.card.Title);
                FacilityAccordionCard.MoveButton(row.card.Body, row.upgradeButton, 68f, 32f, "強化（長押し可）");
                FacilityAccordionCard.MoveText(row.card.Body, row.applied, 32f);
                RectTransform line = FacilityAccordionCard.Line(row.card.Body, "AppliedControls", 70f);
                FacilityAccordionCard.MoveButton(line, row.minButton, 70f);
                FacilityAccordionCard.MoveButton(line, row.minusButton, 70f);
                FacilityAccordionCard.MoveButton(line, row.plusButton, 70f);
                FacilityAccordionCard.MoveButton(line, row.maxButton, 70f);
                // Share the available width; the applied-level controls
                // must remain fully visible on a narrow device.
                foreach (Transform child in line)
                {
                    var element = FacilityAccordionCard.Element((RectTransform)child);
                    element.minWidth = element.preferredWidth = 0f;
                    element.flexibleWidth = 1f;
                }
                row.card.HideUnusedOriginals();
                DungeonUpgradeType type = row.type;
                row.card.UseSheet(upgradeDetails, () => DungeonUpgradeBalance.Name(type));
            }
            ScrollViewLayout.Prepare(upgradeScroll);
        }

        private void ResetCardsForMap()
        {
            if (cardMapId == currentMapId) return;
            cardMapId = currentMapId;
            upgradeDetails?.Hide();
            if (upgradeScroll != null)
            {
                upgradeScroll.StopMovement();
                upgradeScroll.verticalNormalizedPosition = 1f;
            }
        }

        private void ExpandLegacyCard()
        {
            if (!(transform.Find("DungeonEntrancePanelCard") is RectTransform card) ||
                card.anchorMin != card.anchorMax)
                return;

            // Older unpacked copies place every control relative to the top-left.
            Vector2 originalSize = card.rect.size;
            if (originalSize.x <= 0f || originalSize.y <= 0f)
                return;

            Transform list = card.Find("DungeonUpgradeScroll");
            var topLeft = new Vector2(0f, 1f);
            foreach (Transform node in card)
            {
                if (!(node is RectTransform child) || child.anchorMin != topLeft || child.anchorMax != topLeft)
                    continue;

                bool footer = node == challengeButton.transform || node == closeButton.transform ||
                    (noticeText != null && node == noticeText.transform);
                Vector2 min = child.offsetMin;
                Vector2 max = child.offsetMax;
                max.x -= originalSize.x;
                if (footer || node == list) min.y += originalSize.y;
                if (footer) max.y += originalSize.y;

                child.anchorMin = footer || node == list ? Vector2.zero : topLeft;
                child.anchorMax = new Vector2(1f, footer ? 0f : 1f);
                child.offsetMin = min;
                child.offsetMax = max;
            }

            card.anchorMin = Vector2.zero;
            card.anchorMax = Vector2.one;
            card.offsetMin = new Vector2(20f, 24f);
            card.offsetMax = new Vector2(-20f, -24f);
        }

        // Upgrade old unpacked scene panels once; authored prefab rows are preferred.
        private void EnsureResearchRow()
        {
            if (Array.Exists(dungeonUpgradeRows, x => x != null &&
                x.type == DungeonUpgradeType.ReforgeResearch)) return;
            DungeonUpgradeRow template = Array.FindLast(dungeonUpgradeRows,
                x => x != null && x.heading != null);
            if (template == null) return;
            Transform source = template.heading.transform.parent;
            GameObject copy = Instantiate(source.gameObject, source.parent);
            copy.name = "Upgrade_7";
            T CopyComponent<T>(T original) where T : Component
            {
                if (original == null) return null;
                var path = new System.Collections.Generic.List<string>();
                for (Transform t = original.transform; t != source; t = t.parent)
                    path.Insert(0, t.name);
                return copy.transform.Find(string.Join("/", path))?.GetComponent<T>();
            }
            var row = new DungeonUpgradeRow
            {
                type = DungeonUpgradeType.ReforgeResearch,
                heading = CopyComponent(template.heading), effect = CopyComponent(template.effect),
                cost = CopyComponent(template.cost), applied = CopyComponent(template.applied),
                upgradeButton = CopyComponent(template.upgradeButton), minButton = CopyComponent(template.minButton),
                minusButton = CopyComponent(template.minusButton), plusButton = CopyComponent(template.plusButton),
                maxButton = CopyComponent(template.maxButton)
            };
            Array.Resize(ref dungeonUpgradeRows, dungeonUpgradeRows.Length + 1);
            dungeonUpgradeRows[dungeonUpgradeRows.Length - 1] = row;
            RectTransform originalRect = source as RectTransform;
            RectTransform rect = copy.transform as RectTransform;
            if (originalRect != null && rect != null)
            {
                float step = originalRect.rect.height + 10f;
                rect.anchoredPosition = originalRect.anchoredPosition - new Vector2(0f, step);
                var content = source.parent as RectTransform;
                if (content != null) content.sizeDelta += new Vector2(0f, step);
            }
        }

        private void OnEnable()
        {
            WireButtons();
            CacheManagers();
            ResolveMap();
            Subscribe();
            Refresh();
            transform.SetAsLastSibling();
        }

        private void LateUpdate() => upgradeDetails?.Tick();

        private void OnDisable()
        {
            upgradeDetails?.Hide();
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            // HoldToUpgradeButton unregisters its click handler in OnDestroy.
            if (challengeButton != null)
                challengeButton.onClick.RemoveListener(Challenge);
            if (closeButton != null)
                closeButton.onClick.RemoveListener(Close);
        }

        public void SetMapDefinition(MapSO definition)
        {
            mapOverride = definition;
            if (isActiveAndEnabled)
            {
                ResolveMap();
                Refresh();
            }
        }

        public void Refresh()
        {
            CacheManagers();
            if (string.IsNullOrEmpty(currentMapId))
                ResolveMap();
            ResetCardsForMap();

            if (mapNameText != null)
                mapNameText.text = resolvedMap != null &&
                    !string.IsNullOrWhiteSpace(resolvedMap.displayName)
                    ? resolvedMap.displayName + " のダンジョン"
                    : "ダンジョン  " + currentMapId;

            MaterialSO dungeonMaterial =
                resolvedMap != null ? resolvedMap.dungeonMaterial : null;
            long owned = materials != null && dungeonMaterial != null
                ? materials.GetAmount(dungeonMaterial) : 0L;

            if (materialIcon != null)
            {
                materialIcon.sprite =
                    dungeonMaterial != null ? dungeonMaterial.icon : null;
                materialIcon.enabled = materialIcon.sprite != null;
            }
            if (materialNameText != null)
                materialNameText.text = dungeonMaterial != null
                    ? (!string.IsNullOrWhiteSpace(dungeonMaterial.displayName)
                        ? dungeonMaterial.displayName : dungeonMaterial.materialId)
                    : "ダンジョン素材が未設定です";
            if (materialCountText != null)
                materialCountText.text = "所持数  " + owned.ToString("N0");

            int level = altar != null &&
                !string.IsNullOrWhiteSpace(currentMapId)
                ? altar.GetOrCreateMap(currentMapId).titledMonsterRateLevel : 0;
            level = Mathf.Clamp(level, 0, AltarBalance.TitleRateMaxLevel);
            bool maxed = level >= AltarBalance.TitleRateMaxLevel;
            long cost = maxed ? 0L : AltarBalance.GetMapTitleUpgradeCost(level);

            if (levelText != null)
                levelText.text = "称号付与率強化  Lv " + level + " / " +
                    AltarBalance.TitleRateMaxLevel;
            if (rateText != null)
            {
                float collectionBonus = EncyclopediaManager.Instance?.TitleRateBonus ?? 0f;
                float current = AltarBalance.GetMapTitleRate(level, collectionBonus) * 100f;
                if (titleRateCard != null)
                    titleRateCard.Summary.text = "現在 " + current.ToString("0.00") + "%" +
                        (maxed ? "  MAX" : "");
                rateText.text = maxed
                    ? "称号付与率  " + current.ToString("0.00") + "%  MAX"
                    : "称号付与率  " + current.ToString("0.00") +
                      "%  →  " +
                      (AltarBalance.GetMapTitleRate(level + 1, collectionBonus) * 100f)
                      .ToString("0.00") + "%";
            }
            if (upgradeCostText != null)
                upgradeCostText.text = maxed ? "強化完了" :
                    "必要ダンジョン素材  ×" + cost.ToString("N0") +
                    "   （所持 " + owned.ToString("N0") + "）";

            if (upgradeButton != null)
                upgradeButton.interactable =
                    altar != null && materials != null &&
                    dungeonMaterial != null &&
                    !maxed && owned >= cost &&
                    !string.IsNullOrWhiteSpace(currentMapId);
            int titleCount = UpgradeBatchBudget.AffordableLevels(level, AltarBalance.TitleRateMaxLevel, owned,
                AltarBalance.GetMapTitleUpgradeCost, out long titleTotal);
            MaxUpgradeButton.Set(titlePurchaseMax, upgradeButton != null && upgradeButton.interactable ? titleCount : 0,
                "素材 ×" + titleTotal.ToString("N0"));
            if (challengeButton != null)
            {
                DungeonManager dungeon =
                    FindFirstObjectByType<DungeonManager>();
                challengeButton.interactable =
                    !string.IsNullOrWhiteSpace(currentMapId) &&
                    dungeon != null && !dungeon.IsDungeonActive;
            }
            if (noticeText != null)
                noticeText.text = dungeonMaterial == null
                    ? "このマップのMapSOとダンジョン素材を設定してください。"
                    : "項目をタップして強化・適用レベルを設定\n強化はこのマップ専用です。";

            foreach (DungeonUpgradeRow row in dungeonUpgradeRows)
            {
                if (row == null) continue;
                DungeonUpgradeType type = row.type;
                int upgradeLevel = altar != null &&
                    !string.IsNullOrWhiteSpace(currentMapId)
                    ? altar.GetDungeonUpgradeLevel(currentMapId, type) : 0;
                int cap = DungeonUpgradeBalance.MaxLevel(type);
                bool finished = upgradeLevel >= cap;
                long needed = finished ? 0L :
                    DungeonUpgradeBalance.Cost(type, upgradeLevel);
                int appliedLevel = altar != null &&
                    !string.IsNullOrWhiteSpace(currentMapId)
                    ? altar.GetDungeonAppliedLevel(currentMapId, type) : 0;
                row.heading.text = DungeonUpgradeBalance.Name(type) +
                    "  購入Lv " + upgradeLevel + " / " + cap;
                if (row.card != null)
                    row.card.Summary.text = "適用 Lv " + appliedLevel + " ／ " +
                        DungeonUpgradeBalance.EffectText(type, appliedLevel) +
                        (finished ? "  MAX購入済" : "");
                row.applied.text = "適用 Lv " + appliedLevel +
                    " / " + upgradeLevel;
                row.minButton.interactable = appliedLevel > 0;
                row.minusButton.interactable = appliedLevel > 0;
                row.plusButton.interactable = appliedLevel < upgradeLevel;
                row.maxButton.interactable = appliedLevel < upgradeLevel;
                row.effect.text = finished
                    ? DungeonUpgradeBalance.EffectText(type, upgradeLevel) +
                        "  MAX"
                    : DungeonUpgradeBalance.EffectText(type, upgradeLevel) +
                        " → " +
                        DungeonUpgradeBalance.EffectText(type, upgradeLevel + 1);
                row.cost.text = finished ? "最大強化済み" :
                    "素材 ×" + needed.ToString("N0") +
                    "   （所持 " + owned.ToString("N0") + "）";
                row.upgradeButton.interactable =
                    altar != null && materials != null &&
                    dungeonMaterial != null && !finished &&
                    owned >= needed &&
                    !string.IsNullOrWhiteSpace(currentMapId);
                int batchCount = UpgradeBatchBudget.AffordableLevels(upgradeLevel, cap, owned,
                    n => DungeonUpgradeBalance.Cost(type, n), out long batchCost);
                MaxUpgradeButton.Set(row.purchaseMax, row.upgradeButton.interactable ? batchCount : 0,
                    "素材 ×" + batchCost.ToString("N0"));
            }
            upgradeDetails?.Invalidate();
        }

        private void UpgradeDungeonMaximum(DungeonUpgradeType type)
        {
            if (!isActiveAndEnabled || altar == null || materials == null || resolvedMap == null ||
                resolvedMap.dungeonMaterial == null) return;
            int count = altar.TryUpgradeDungeonBatch(currentMapId, type, resolvedMap.dungeonMaterial, materials, true);
            Refresh();
            if (count > 0) { GameAudio.Play(SoundCue.Confirm); SaveUpgradeProgress(); }
        }

        private void UpgradeTitleMaximum()
        {
            if (!isActiveAndEnabled || altar == null || materials == null || resolvedMap == null ||
                resolvedMap.dungeonMaterial == null) return;
            int count = altar.TryUpgradeMapTitleRateBatch(currentMapId, resolvedMap.dungeonMaterial, materials, true);
            Refresh();
            if (count > 0) { GameAudio.Play(SoundCue.Confirm); SaveUpgradeProgress(); }
        }

        private void SetDungeonAppliedLevel(
            DungeonUpgradeType type, int requestedLevel)
        {
            if (altar == null || string.IsNullOrWhiteSpace(currentMapId))
                return;

            if (altar.SetDungeonAppliedLevel(
                currentMapId, type, requestedLevel))
            {
                SaveManager save = FindFirstObjectByType<SaveManager>();
                save?.SaveGame();
            }
            Refresh();
        }

        private void AdjustDungeonAppliedLevel(
            DungeonUpgradeType type, int delta)
        {
            if (altar == null) return;
            int current = altar.GetDungeonAppliedLevel(currentMapId, type);
            SetDungeonAppliedLevel(type, current + delta);
        }

        private bool TryUpgradeDungeon(DungeonUpgradeType type)
        {
            if (altar == null || materials == null || resolvedMap == null ||
                resolvedMap.dungeonMaterial == null) return false;

            bool success = altar.TryUpgradeDungeon(
                currentMapId, type, resolvedMap.dungeonMaterial, materials);
            Refresh();
            return success;
        }

        private bool TryUpgradeTitleRate()
        {
            if (altar == null || materials == null || resolvedMap == null ||
                resolvedMap.dungeonMaterial == null)
                return false;

            bool success = altar.TryUpgradeMapTitleRate(
                currentMapId, resolvedMap.dungeonMaterial, materials);
            Refresh();
            return success;
        }

        private void SaveUpgradeProgress()
        {
            SaveManager save = FindFirstObjectByType<SaveManager>();
            save?.SaveGame();
        }

        private void Challenge()
        {
            DungeonManager dungeon = FindFirstObjectByType<DungeonManager>();
            if (dungeon == null || string.IsNullOrWhiteSpace(currentMapId))
                return;

            // Release the entrance locks before generating the dungeon.
            string entranceMap = currentMapId;

            // Persist the safe field position before switching to the
            // transient dungeon map. In-dungeon autosaves also record this
            // position, so restarting never strands the player in empty space.
            SaveManager save = FindFirstObjectByType<SaveManager>();
            if (save != null)
                save.SaveGame();

            Close();

            // Copy the Inspector settings. DungeonManager fills in a random
            // seed when it is zero; never mutate the serialized template.
            DungeonGenerationSettings source =
                useManagerDungeonSettings
                    ? dungeon.GetDefaultSettings()
                    : (generationSettings ?? new DungeonGenerationSettings());
            var requested = new DungeonGenerationSettings
            {
                roomCount = source.roomCount,
                branchCount = source.branchCount,
                sideBossCount = source.sideBossCount,
                seed = source.seed
            };
            dungeon.BeginDungeon(requested, entranceMap);
        }

        public void Close()
        {
            MapBuildingUIRouter router = MapBuildingUIRouter.Instance;
            if (router == null)
                router = FindFirstObjectByType<MapBuildingUIRouter>();
            if (router != null && router.IsOpen)
                router.CloseAll();
            else
                gameObject.SetActive(false);
        }

        private void CacheManagers()
        {
            if (altar == null) altar = FindFirstObjectByType<AltarManager>();
            if (materials == null)
                materials = FindFirstObjectByType<MaterialInventoryManager>();
            if (maps == null) maps = FindFirstObjectByType<MapManager>();
        }

        private void ResolveMap()
        {
            currentMapId = !string.IsNullOrWhiteSpace(mapIdOverride)
                ? mapIdOverride.Trim()
                : maps != null && !string.IsNullOrWhiteSpace(maps.CurrentMapId)
                    ? maps.CurrentMapId
                    : SceneManager.GetActiveScene().name;

            resolvedMap = mapOverride;
            if (resolvedMap == null)
            {
                TilemapMapRoot[] roots =
                    FindObjectsByType<TilemapMapRoot>(
                        FindObjectsSortMode.None);
                for (int i = 0; i < roots.Length; i++)
                {
                    MapSO candidate = roots[i] != null
                        ? roots[i].MapDefinition : null;
                    if (candidate == null) continue;
                    if (string.Equals(candidate.mapId, currentMapId,
                        StringComparison.Ordinal))
                    {
                        resolvedMap = candidate;
                        break;
                    }
                }
                if (resolvedMap == null && roots.Length == 1 &&
                    roots[0] != null)
                    resolvedMap = roots[0].MapDefinition;
            }

            if (resolvedMap != null &&
                string.IsNullOrWhiteSpace(mapIdOverride) &&
                !string.IsNullOrWhiteSpace(resolvedMap.mapId))
                currentMapId = resolvedMap.mapId;
        }

        private void Subscribe()
        {
            if (listening) return;
            if (altar != null)
                altar.MapAltarProgressChanged += OnMapUpgrade;
            if (materials != null)
                materials.MaterialChanged += OnMaterialChanged;
#if UNITY_EDITOR
            if (materials != null) materials.MaterialsRestored += Refresh;
#endif
            listening = true;
        }

        private void Unsubscribe()
        {
            if (!listening) return;
            if (altar != null)
                altar.MapAltarProgressChanged -= OnMapUpgrade;
            if (materials != null)
                materials.MaterialChanged -= OnMaterialChanged;
#if UNITY_EDITOR
            if (materials != null) materials.MaterialsRestored -= Refresh;
#endif
            listening = false;
        }

        private void OnMapUpgrade(MapAltarProgressRecord record)
        {
            if (record != null && record.mapId == currentMapId)
                Refresh();
        }

        private void OnMaterialChanged(string materialId,
            long delta, long total)
        {
            if (resolvedMap != null && resolvedMap.dungeonMaterial != null &&
                resolvedMap.dungeonMaterial.materialId == materialId)
                Refresh();
        }

    }
}
