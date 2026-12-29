using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>Reusable modal; existing inventory prefabs require no rebaking.</summary>
    [DisallowMultipleComponent]
    public sealed class EquipmentEnhancementPanelUI : MonoBehaviour
    {
        private EquipmentManager equipment;
        private GameManager game;
        private MaterialInventoryManager materials;
        private string uniqueId;
        [SerializeField] private TMP_Text equipmentName;
        [SerializeField] private TMP_Text levelText;
        [SerializeField] private TMP_Text mapText;
        [SerializeField] private TMP_Text goldText;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_Text noticeText;
        [SerializeField] private Button upgradeButton;
        [SerializeField] private TMP_Text upgradeLabel;
        [SerializeField] private TMP_Text reforgeText;
        [SerializeField] private Button reforgeButton;
        private InventoryBulkSaleDialog reforgeConfirmation;
        private Button maxUpgradeButton;
        private EquipmentInventoryUI ownerInventory;
        [SerializeField] private TMP_Text[] materialTexts = new TMP_Text[6];
        [SerializeField] private Image[] materialIcons = new Image[6];
        [SerializeField] private TMP_Text[] reforgeMaterialTexts = new TMP_Text[6];
        [SerializeField] private Image[] reforgeMaterialIcons = new Image[6];
        [SerializeField] private Button closeButton;
        private bool bound;
        private void Awake() => BindView();
        private void BindView()
        {
            if (bound || closeButton == null) return;
            bound = true;
            EdgeBackNavigation.Bind(closeButton, transform).onClick.AddListener(Close);
            reforgeButton.onClick.AddListener(ConfirmReforge);
            HoldToUpgradeButton.Attach(upgradeButton, TryUpgrade, SaveProgress);
            maxUpgradeButton = MaxUpgradeButton.Beside(upgradeButton, UpgradeMaximum);
        }
        private static readonly Color Enough = new Color32(190, 224, 209, 255);
        private static readonly Color Missing = new Color32(255, 98, 98, 255);

        public static EquipmentEnhancementPanelUI Ensure(Transform parent)
        {
            var existing = parent.GetComponentInChildren<EquipmentEnhancementPanelUI>(true);
            if (existing != null) { existing.BindView(); return existing; }
            var prefab = Resources.Load<EquipmentEnhancementPanelUI>("UI/ScenePanels/EquipmentEnhancementPanel");
            if (prefab != null) return Instantiate(prefab, parent, false);
            GameObject root = new GameObject("EquipmentEnhancementOverlay",
                typeof(RectTransform), typeof(Image));
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            InventoryUiFactory.Stretch(root.GetComponent<RectTransform>());
            root.GetComponent<Image>().color = new Color(0.015f, 0.025f, 0.045f, 0.97f);
            var panel = root.AddComponent<EquipmentEnhancementPanelUI>();
            panel.Build();
            return panel;
        }

        public void Open(EquipmentManager manager, string equipmentUniqueId)
        {
            BindView();
            ownerInventory = GetComponentInParent<EquipmentInventoryUI>();
            if (ownerInventory == null || !ownerInventory.isActiveAndEnabled ||
                !ownerInventory.EnhancementAllowed) return;
            // Flush an unfinished hold before switching the selected item.
            if (gameObject.activeSelf) Close();
            equipment = manager;
            uniqueId = equipmentUniqueId;
            game = manager != null ? manager.GetComponent<GameManager>() : null;
            if (game == null) game = FindFirstObjectByType<GameManager>();
            materials = manager != null ? manager.GetComponent<MaterialInventoryManager>() : null;
            if (materials == null) materials = FindFirstObjectByType<MaterialInventoryManager>();
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.EquipmentEnhancement, transform);
        }

        public void Close() => gameObject.SetActive(false);

        private void OnEnable()
        {
            if (equipment != null) equipment.InventoryChanged += Refresh;
            if (game != null) game.GoldChanged += OnGoldChanged;
            if (materials != null) materials.MaterialChanged += OnMaterialChanged;
#if UNITY_EDITOR
            if (materials != null) materials.MaterialsRestored += Refresh;
#endif
            Refresh();
        }

        private void OnDisable()
        {
            if (equipment != null) equipment.InventoryChanged -= Refresh;
            if (game != null) game.GoldChanged -= OnGoldChanged;
            if (materials != null) materials.MaterialChanged -= OnMaterialChanged;
#if UNITY_EDITOR
            if (materials != null) materials.MaterialsRestored -= Refresh;
#endif
            if (reforgeConfirmation != null) reforgeConfirmation.Close();
            // The child HoldToUpgradeButton flushes its dirty batch on disable.
        }

        private void OnGoldChanged(long _) => Refresh();
        private void OnMaterialChanged(string id, long delta, long after) => Refresh();

        private bool TryUpgrade()
        {
            if (equipment == null || !isActiveAndEnabled || ownerInventory == null ||
                !ownerInventory.isActiveAndEnabled || !ownerInventory.EnhancementAllowed)
                return false;
            bool success = equipment.TryEnhanceEquipment(uniqueId, out string error);
            Refresh();
            if (!success && !string.IsNullOrEmpty(error)) noticeText.text = error;
            return success;
        }

        private void UpgradeMaximum()
        {
            if (equipment == null || !isActiveAndEnabled || ownerInventory == null ||
                !ownerInventory.isActiveAndEnabled || !ownerInventory.EnhancementAllowed) return;
            int count = equipment.TryEnhanceMaximum(uniqueId, out string error);
            if (count > 0) { SaveProgress(); GameAudio.Play(SoundCue.Confirm); }
            Refresh();
            noticeText.text = count > 0 ? "一括強化 ＋" + count.ToString("N0") + " 完了" : error;
        }

        private void ConfirmReforge()
        {
            if (equipment == null || !isActiveAndEnabled || ownerInventory == null ||
                !ownerInventory.isActiveAndEnabled || !ownerInventory.EnhancementAllowed) return;
            if (!equipment.CanReforgeEquipment(uniqueId, out EquipmentEnhancementCost reforgeCost, out string error))
            { Refresh(); noticeText.text = error; return; }
            EquipmentRecord record = equipment.FindEquipment(uniqueId);
            string selectedId = uniqueId;
            int previousLevel = EquipmentEnhancement.OriginalLevel(record);
            int previousBonus = record.reforgeDropRatePercent;
            if (reforgeConfirmation == null)
                reforgeConfirmation = InventoryBulkSaleDialog.Ensure(transform);
            reforgeConfirmation.Show("強化と同じ素材6種を各50,000個\n（合計300,000個）消費します。\n強化前Lv." +
                previousLevel + " → " + EquipmentReforging.MinimumLevel(record) + "〜" +
                EquipmentReforging.MaximumLevel(record) + "\nドロップ率＋" + equipment.GetReforgeMinimumPercent(record) + "〜100％を再抽選。\n" +
                "強化＋" + EquipmentEnhancement.Count(record) + "は維持します。\n" +
                "現在の再錬成補正は上書きされ、元に戻せません。", () =>
            {
                if (!isActiveAndEnabled || ownerInventory == null ||
                    !ownerInventory.isActiveAndEnabled || !ownerInventory.EnhancementAllowed ||
                    uniqueId != selectedId || equipment.FindEquipment(selectedId) != record) return;
                if (EquipmentEnhancement.OriginalLevel(record) != previousLevel ||
                    record.reforgeDropRatePercent != previousBonus)
                { Refresh(); noticeText.text = "装備が変更されました。もう一度確認してください。"; return; }
                if (!equipment.TryReforgeEquipment(selectedId, out string failure))
                { Refresh(); noticeText.text = failure; return; }
                SaveProgress();
                Refresh();
                noticeText.text = "再錬成完了：強化前Lv." + record.originalLevel +
                    " ／ ドロップ率＋" + record.reforgeDropRatePercent + "％";
            }, "再錬成する");
        }

        private void SaveProgress()
        {
            if (equipment == null) return;
            SaveManager save = equipment.GetComponent<SaveManager>() ??
                FindFirstObjectByType<SaveManager>();
            if (save != null) save.SaveGame();
        }

        private void Refresh()
        {
            if (upgradeButton == null) return;
            EquipmentRecord record = equipment != null ? equipment.FindEquipment(uniqueId) : null;
            if (record == null)
            {
                upgradeButton.interactable = false;
                MaxUpgradeButton.Set(maxUpgradeButton, 0, "");
                if (reforgeButton != null) reforgeButton.interactable = false;
                noticeText.text = "装備を選択してください。";
                return;
            }

            EquipmentSO definition = equipment.GetEquipmentDefinition(record.equipmentId);
            equipmentName.text = definition != null ? definition.displayName : record.equipmentId;
            int count = EquipmentEnhancement.Count(record);
            int level = EquipmentEnhancement.Level(record);
            bool max = count >= EquipmentEnhancement.MaxEnhancements;
            levelText.text = "Lv." + level + (max ? "　MAX" : " → Lv." + (level + 1)) +
                "　強化 ＋" + count + "/50\n強化前 Lv." + EquipmentEnhancement.OriginalLevel(record) +
                " ／ 上限 Lv." + (EquipmentEnhancement.OriginalLevel(record) + 50);
            bool affordable = equipment.CanEnhanceEquipment(uniqueId,
                out EquipmentEnhancementCost cost, out string error);
            MapSO map = cost != null ? cost.map : equipment.ResolveEnhancementMap(record);
            mapText.text = "対象マップ：" + (map != null ? map.displayName : "未設定");
            upgradeButton.interactable = affordable;
            EquipmentEnhancementCost maxCost = null;
            int batchCount = affordable ? equipment.GetMaximumEnhancement(uniqueId, out maxCost, out _) : 0;
            MaxUpgradeButton.Set(maxUpgradeButton, batchCount, maxCost == null ? "" :
                maxCost.gold.ToString("N0") + " G／各素材×" + maxCost.amountPerMaterial.ToString("N0"));
            upgradeLabel.text = max ? "強化完了 ＋50" : "Lvを1上げる";
            goldText.text = cost != null
                ? "必要ゴールド " + cost.gold.ToString("N0") + " G ／ 所持 " +
                    (game != null ? game.Gold : 0L).ToString("N0") + " G"
                : max ? "最大強化に到達しました" : "必要費用を取得できません";
            goldText.color = cost != null && (game == null || game.Gold < cost.gold) ? Missing : Enough;
            for (int i = 0; i < materialTexts.Length; i++)
            {
                bool show = cost != null && i < cost.materials.Count;
                materialTexts[i].transform.parent.gameObject.SetActive(show);
                if (!show) continue;
                MaterialSO material = cost.materials[i];
                long owned = materials != null ? materials.GetAmount(material) : 0L;
                materialIcons[i].sprite = material.icon;
                materialIcons[i].enabled = material.icon != null;
                materialTexts[i].text = (material.icon == null ? material.displayName + "\n" : "") +
                    "×" + cost.amountPerMaterial.ToString("N0") + "\n所持 " + owned.ToString("N0");
                materialTexts[i].color = owned >= cost.amountPerMaterial ? Enough : Missing;
            }
            statusText.text = "現在の補正\n" + InventoryStatFilter.FormatEquipmentModifiers(
                equipment, record) + (max ? "" : "\n\n強化後の補正\n" +
                InventoryStatFilter.FormatEquipmentModifiers(equipment, record, level + 1));
            noticeText.text = affordable ? "長押しで連続強化 ／ MAXで一括" : error;
            bool canReforge = equipment.CanReforgeEquipment(uniqueId,
                out EquipmentEnhancementCost reforgeCost, out string reforgeError);
            reforgeButton.interactable = canReforge;
            reforgeText.text = reforgeCost != null
                ? "再錬成：6種を各50,000個\n強化前Lv." +
                    EquipmentReforging.MinimumLevel(record) + "〜" +
                    EquipmentReforging.MaximumLevel(record) +
                    " ／ ドロップ率＋" + equipment.GetReforgeMinimumPercent(record) + "〜100％（上書き）"
                : reforgeError;
            for (int i = 0; i < reforgeMaterialTexts.Length; i++)
            {
                bool show = reforgeCost != null && i < reforgeCost.materials.Count;
                reforgeMaterialTexts[i].transform.parent.gameObject.SetActive(show);
                if (!show) continue;
                MaterialSO material = reforgeCost.materials[i];
                long owned = materials != null ? materials.GetAmount(material) : 0L;
                reforgeMaterialIcons[i].sprite = material.icon;
                reforgeMaterialIcons[i].enabled = material.icon != null;
                reforgeMaterialTexts[i].text = (material.icon == null ? material.displayName + "\n" : "") +
                    "×50,000\n所持 " + owned.ToString("N0");
                reforgeMaterialTexts[i].color = owned >= reforgeCost.amountPerMaterial ? Enough : Missing;
            }
            reforgeText.color = canReforge ? Enough : Missing;
        }

        private void Build()
        {
            GameObject card = new GameObject("EnhancementCard", typeof(RectTransform), typeof(Image),
                typeof(VerticalLayoutGroup));
            card.transform.SetParent(transform, false);
            RectTransform rect = card.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.04f, 0.04f);
            rect.anchorMax = new Vector2(0.96f, 0.96f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            card.GetComponent<Image>().color = new Color(0.08f, 0.13f, 0.20f, 1f);
            VerticalLayoutGroup layout = card.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 18, 18);
            layout.spacing = 10f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            Label(card.transform, "Heading", "装備強化", 36f, 54f).color =
                new Color(1f, 0.83f, 0.47f);
            equipmentName = Label(card.transform, "EquipmentName", "", 30f, 50f);
            levelText = Label(card.transform, "Level", "", 25f, 76f);
            mapText = Label(card.transform, "SourceMap", "", 22f, 36f);
            goldText = Label(card.transform, "GoldCost", "", 24f, 44f);

            GameObject grid = new GameObject("MaterialCosts", typeof(RectTransform),
                typeof(GridLayoutGroup), typeof(LayoutElement));
            grid.transform.SetParent(card.transform, false);
            GridLayoutGroup cells = grid.GetComponent<GridLayoutGroup>();
            cells.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            cells.constraintCount = 2;
            cells.spacing = new Vector2(10f, 8f);
            cells.cellSize = new Vector2(400f, 78f);
            grid.GetComponent<LayoutElement>().preferredHeight = 250f;
            // Responsive cell width is updated from the laid-out parent.
            for (int i = 0; i < 6; i++)
            {
                GameObject row = new GameObject("Material" + i, typeof(RectTransform), typeof(Image));
                row.transform.SetParent(grid.transform, false);
                row.GetComponent<Image>().color = new Color(0.11f, 0.19f, 0.27f, 1f);
                GameObject icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                icon.transform.SetParent(row.transform, false);
                InventoryUiFactory.TopLeft(icon.GetComponent<RectTransform>(),
                    new Vector2(8f, -8f), new Vector2(58f, 58f));
                materialIcons[i] = icon.GetComponent<Image>();
                materialIcons[i].preserveAspect = true;
                materialIcons[i].raycastTarget = false;
                TMP_Text text = InventoryUiFactory.Text(row.transform, "Amount", "",
                    Vector2.zero, Vector2.zero, 21f);
                InventoryUiFactory.Stretch(text.rectTransform);
                text.rectTransform.offsetMin = new Vector2(74f, 4f);
                text.rectTransform.offsetMax = new Vector2(-6f, -4f);
                text.enableWordWrapping = true;
                materialTexts[i] = text;
            }
            GameObject scroll = new GameObject("StatPreview", typeof(RectTransform), typeof(Image),
                typeof(ScrollRect), typeof(LayoutElement));
            scroll.transform.SetParent(card.transform, false);
            scroll.GetComponent<Image>().color = new Color(0.045f, 0.075f, 0.12f, 1f);
            LayoutElement scrollSize = scroll.GetComponent<LayoutElement>();
            scrollSize.minHeight = 80f;
            scrollSize.flexibleHeight = 1f;
            GameObject viewport = new GameObject("Viewport", typeof(RectTransform),
                typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scroll.transform, false);
            InventoryUiFactory.Stretch(viewport.GetComponent<RectTransform>());
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            statusText = InventoryUiFactory.Text(viewport.transform, "Modifiers", "",
                Vector2.zero, Vector2.zero, 23f);
            RectTransform textRect = statusText.rectTransform;
            textRect.anchorMin = new Vector2(0f, 1f);
            textRect.anchorMax = Vector2.one;
            textRect.pivot = new Vector2(0.5f, 1f);
            textRect.sizeDelta = new Vector2(-24f, 0f);
            textRect.anchoredPosition = new Vector2(0f, -10f);
            statusText.richText = true;
            statusText.enableAutoSizing = false;
            statusText.enableWordWrapping = true;
            ContentSizeFitter fitter = statusText.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            ScrollRect scrolling = scroll.GetComponent<ScrollRect>();
            scrolling.viewport = viewport.GetComponent<RectTransform>();
            scrolling.content = textRect;
            ScrollViewLayout.Prepare(scrolling);
            scrolling.horizontal = false;
            scrolling.movementType = ScrollRect.MovementType.Clamped;
            scrolling.scrollSensitivity = 40f;
            noticeText = Label(card.transform, "Notice", "", 22f, 50f);
            noticeText.alignment = TextAlignmentOptions.Center;
            upgradeButton = InventoryUiFactory.Button(card.transform, "Upgrade", "Lvを1上げる",
                Vector2.zero, new Vector2(400f, 68f));
            upgradeButton.gameObject.AddComponent<LayoutElement>().preferredHeight = 68f;
            upgradeLabel = upgradeButton.GetComponentInChildren<TMP_Text>(true);
            upgradeButton.GetComponent<Image>().color = new Color(0.14f, 0.43f, 0.33f, 1f);
            reforgeText = Label(card.transform, "ReforgeCost", "", 21f, 64f);
            BuildReforgeMaterials(card.transform);
            reforgeButton = InventoryUiFactory.Button(card.transform, "Reforge", "再錬成",
                Vector2.zero, new Vector2(400f, 60f));
            reforgeButton.gameObject.AddComponent<LayoutElement>().preferredHeight = 60f;
            reforgeButton.GetComponent<Image>().color = new Color(0.12f, 0.38f, 0.50f, 1f);
            closeButton = InventoryUiFactory.Button(card.transform, "Close", "装備一覧に戻る",
                Vector2.zero, new Vector2(400f, 60f));
            closeButton.gameObject.AddComponent<LayoutElement>().preferredHeight = 60f;
            BindView();
        }

        private void BuildReforgeMaterials(Transform parent)
        {
            var grid = new GameObject("ReforgeMaterials", typeof(RectTransform),
                typeof(GridLayoutGroup), typeof(LayoutElement));
            grid.transform.SetParent(parent, false);
            var layout = grid.GetComponent<GridLayoutGroup>();
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 2;
            layout.spacing = new Vector2(10f, 6f);
            layout.cellSize = new Vector2(400f, 64f);
            grid.GetComponent<LayoutElement>().preferredHeight = 204f;
            for (int i = 0; i < reforgeMaterialTexts.Length; i++)
            {
                var row = new GameObject("Material" + i, typeof(RectTransform), typeof(Image));
                row.transform.SetParent(grid.transform, false);
                row.GetComponent<Image>().color = new Color(0.11f, 0.19f, 0.27f, 1f);
                var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                icon.transform.SetParent(row.transform, false);
                InventoryUiFactory.TopLeft(icon.GetComponent<RectTransform>(),
                    new Vector2(8f, -8f), new Vector2(48f, 48f));
                reforgeMaterialIcons[i] = icon.GetComponent<Image>();
                reforgeMaterialIcons[i].preserveAspect = true;
                reforgeMaterialIcons[i].raycastTarget = false;
                TMP_Text label = InventoryUiFactory.Text(row.transform, "Amount", "",
                    Vector2.zero, Vector2.zero, 20f);
                InventoryUiFactory.Stretch(label.rectTransform);
                label.rectTransform.offsetMin = new Vector2(66f, 4f);
                label.rectTransform.offsetMax = new Vector2(-6f, -4f);
                label.enableWordWrapping = true;
                reforgeMaterialTexts[i] = label;
            }
        }

        [SerializeField] private bool fitMaterialColumns = true;
        private void LateUpdate()
        {
            if (!fitMaterialColumns) return;
            GridLayoutGroup grid = materialTexts[0] != null
                ? materialTexts[0].transform.parent.parent.GetComponent<GridLayoutGroup>() : null;
            if (grid == null) return;
            float width = ((RectTransform)grid.transform).rect.width;
            Vector2 size = new Vector2(Mathf.Max(1f, (width - grid.spacing.x) / 2f), 78f);
            if (grid.cellSize != size) grid.cellSize = size;
            GridLayoutGroup reforgeGrid = reforgeMaterialTexts[0] != null
                ? reforgeMaterialTexts[0].transform.parent.parent.GetComponent<GridLayoutGroup>() : null;
            if (reforgeGrid != null)
            {
                float reforgeWidth = ((RectTransform)reforgeGrid.transform).rect.width;
                Vector2 reforgeSize = new Vector2(Mathf.Max(1f,
                    (reforgeWidth - reforgeGrid.spacing.x) / 2f), 64f);
                if (reforgeGrid.cellSize != reforgeSize) reforgeGrid.cellSize = reforgeSize;
            }
        }

        private static TMP_Text Label(Transform parent, string name, string value,
            float fontSize, float height)
        {
            TMP_Text label = InventoryUiFactory.Text(parent, name, value,
                Vector2.zero, Vector2.zero, fontSize);
            label.enableWordWrapping = true;
            label.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return label;
        }
    }
}
