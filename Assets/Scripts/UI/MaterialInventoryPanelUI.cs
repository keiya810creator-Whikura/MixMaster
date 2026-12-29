using System.Collections.Generic;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class MaterialInventoryPanelUI : MonoBehaviour
    {
        public const string ResourcePath = "UI/MaterialInventory/MaterialInventoryPanel";
        [SerializeField] private EncyclopediaGridUI grid;
        [SerializeField] private GameObject listRoot, detailRoot;
        [SerializeField] private Button backButton;
        [SerializeField] private TMP_Text backLabel, countText, emptyText;
        [SerializeField] private ScrollRect detailScroll;
        [SerializeField] private Image detailIcon;
        [SerializeField] private TMP_Text detailName, amountText, sourcesText;
        private MaterialInventoryManager inventory;
        private MaterialInventoryContent definitions;
        private List<MaterialInventoryContent.Entry> items = new List<MaterialInventoryContent.Entry>();
        private string selectedId;
        private bool opened, dirty;
        private int category;
        private readonly Button[] categoryButtons = new Button[3];
        private float retryAt;
        private const int MaterialColumns = 5;
        private const float MaterialFontSize = 38f;
        private const float GridGap = 8f;
        private TMP_Text measureCaption;
        private readonly Dictionary<string, float> captionHeights = new Dictionary<string, float>();
        private RectTransform card;
        private float measuredWidth = -1f, detailWidth = -1f, materialIconSize = 132f;
        private string measuredCount;
        private float quantityFont = MaterialFontSize, quantityHeight = 52f;
        private bool largeLayoutReady;

        private void Awake() { if (backButton != null) backButton.onClick.AddListener(Back); }
        private void Start() { if (!opened) gameObject.SetActive(false); }
        private void OnDestroy() { if (backButton != null) backButton.onClick.RemoveListener(Back); }
        private void OnDisable() { Unsubscribe(); opened = false; }
        private void LateUpdate()
        {
            if (!opened) return;
            if (inventory == null && Time.unscaledTime >= retryAt) { retryAt = Time.unscaledTime + .5f; BindInventory(); dirty = true; }
            if (dirty) { dirty = false; Refresh(false); }
            // SafeAreaLayout may finish its first resize after Open, or the
            // viewport width may change with device size. Reflow only on change.
            if (selectedId == null)
            {
                if (ConfigureMaterialGrid(false)) grid.RefreshVisible();
            }
            else if (detailRoot != null && detailRoot.transform is RectTransform detail &&
                Mathf.Abs(detail.rect.width - detailWidth) > .5f)
                LayoutDetail();
        }

        public static MaterialInventoryPanelUI OpenDefault(Transform parent)
        {
            if (parent == null) return null;
            var screen = parent.GetComponentInChildren<MaterialInventoryPanelUI>(true);
            if (screen == null) screen = FindFirstObjectByType<MaterialInventoryPanelUI>(FindObjectsInactive.Include);
            if (screen == null)
            {
                var prefab = Resources.Load<GameObject>(ResourcePath);
                if (prefab == null) { Debug.LogWarning("[MaterialInventory] 素材インベントリPrefabが見つかりません。"); return null; }
                screen = Instantiate(prefab, parent, false).GetComponent<MaterialInventoryPanelUI>();
                if (screen != null) InventoryUiFactory.Stretch((RectTransform)screen.transform);
            }
            if (screen != null) screen.Open();
            return screen;
        }

        public void Open()
        {
            gameObject.SetActive(true); transform.SetAsLastSibling(); opened = true;
            BindInventory();
            EnsureLargeLayout();
            EnsureCategoryChips();
            definitions = new MaterialInventoryContent(MonsterCatalogSO.Load(), MapCatalogSO.Load());
            selectedId = null;
            category = 0; RefreshCategoryChips();
            ShowList(); Refresh(true); dirty = false;
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.MaterialInventory, transform);
        }

        private void BindInventory()
        {
            Unsubscribe();
            inventory = FindFirstObjectByType<MaterialInventoryManager>();
            if (inventory == null) return;
            inventory.MaterialChanged += MaterialChanged;
            inventory.MaterialsRestored += MarkDirty;
        }
        private void Unsubscribe()
        {
            if (inventory != null) { inventory.MaterialChanged -= MaterialChanged; inventory.MaterialsRestored -= MarkDirty; }
            inventory = null;
        }
        private void MaterialChanged(string _, long delta, long total) => MarkDirty();
        private void MarkDirty() => dirty = true;

        private void Refresh(bool reset)
        {
            if (definitions == null) return;
            var next = definitions.Owned(inventory != null ? inventory.Records : null);
            int total = next.Count;
            if (category != 0) next.RemoveAll(x => !definitions.MatchesCategory(x.Id, category));
            bool changed = reset || next.Count != items.Count;
            if (!changed) for (int i = 0; i < next.Count; i++) if (next[i].Id != items[i].Id) { changed = true; break; }
            items = next;
            if (countText != null) countText.text = "所持素材 " + items.Count.ToString("N0") + " / " + total.ToString("N0") + "種";
            if (emptyText != null)
            {
                emptyText.text = inventory == null ? "素材データを読み込み中です" : category == 0 ? "所持している素材はありません" : "該当する所持素材はありません";
                emptyText.gameObject.SetActive(items.Count == 0);
            }
            if (grid != null)
            {
                ConfigureMaterialGrid(changed);
                if (changed) grid.SetData(items.Count, BindCell); else grid.RefreshVisible();
            }
            if (selectedId != null)
            {
                int index = items.FindIndex(x => x.Id == selectedId);
                if (index < 0) ShowList(); else ShowDetail(index, false);
            }
        }

        private static void Stretch(RectTransform rect, float left, float top, float right, float bottom)
        {
            if (rect == null) return;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom); rect.offsetMax = new Vector2(-right, -top);
        }

        private static void TopBand(RectTransform rect, float left, float top, float right, float height)
        {
            if (rect == null) return;
            rect.anchorMin = new Vector2(0f, 1f); rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(.5f, 1f);
            rect.offsetMin = new Vector2(left, -(top + height)); rect.offsetMax = new Vector2(-right, -top);
        }

        private static void FixedText(TMP_Text label, float size, TextAlignmentOptions alignment)
        {
            if (label == null) return;
            InventoryTextStyle.Fixed(label, size);
            label.enableWordWrapping = true;
            label.overflowMode = TextOverflowModes.Overflow;
            label.alignment = alignment;
            label.margin = Vector4.zero;
        }

        private void EnsureLargeLayout()
        {
            if (largeLayoutReady || listRoot == null || grid == null) return;
            card = listRoot.transform.parent as RectTransform;
            if (card == null) return;
            // Keep the full-screen backdrop outside the safe frame. Old scene
            // copies and the existing prefab need no editor-side regeneration.
            var safe = card.parent != null ? card.parent.GetComponent<SafeAreaLayout>() : null;
            if (safe == null)
            {
                var frame = new GameObject("SafeArea", typeof(RectTransform));
                frame.layer = card.gameObject.layer;
                var rect = (RectTransform)frame.transform;
                rect.SetParent(card.parent, false);
                rect.SetSiblingIndex(card.GetSiblingIndex());
                Stretch(rect, 0, 0, 0, 0);
                card.SetParent(rect, false);
                safe = frame.AddComponent<SafeAreaLayout>();
            }
            safe.Apply();
            Stretch(card, 8f, 12f, 8f, 12f);
            var heading = card.Find("Heading")?.GetComponent<TMP_Text>();
            if (heading != null)
            {
                FixedText(heading, 44f, TextAlignmentOptions.MidlineLeft);
                TopBand(heading.rectTransform, 16f, 12f, 174f, 68f);
            }
            if (backButton != null)
            {
                RectTransform backRect = (RectTransform)backButton.transform;
                backRect.anchorMin = backRect.anchorMax = Vector2.one;
                backRect.pivot = Vector2.one;
                backRect.anchoredPosition = new Vector2(-12f, -12f);
                backRect.sizeDelta = new Vector2(150f, 74f);
            }
            FixedText(backLabel, 34f, TextAlignmentOptions.Center);
            Stretch((RectTransform)listRoot.transform, 12f, 98f, 12f, 12f);
            Stretch(detailRoot != null ? detailRoot.transform as RectTransform : null, 12f, 98f, 12f, 12f);
            FixedText(countText, 36f, TextAlignmentOptions.MidlineLeft);
            TopBand(countText != null ? countText.rectTransform : null, 4f, 0f, 4f, 54f);
            FixedText(emptyText, 36f, TextAlignmentOptions.Center);
            TopBand(emptyText != null ? emptyText.rectTransform : null, 12f, 166f, 12f, 108f);
            var scroll = grid.GetComponentInParent<ScrollRect>(true);
            if (scroll != null && scroll.transform.parent == listRoot.transform)
            {
                Stretch((RectTransform)scroll.transform, 0f, 144f, 0f, 0f);
                if (scroll.viewport != null && scroll.viewport.parent == scroll.transform)
                    Stretch(scroll.viewport, 2f, 2f, 2f, 2f);
            }
            if (detailIcon != null) detailIcon.preserveAspect = true;
            FixedText(detailName, 42f, TextAlignmentOptions.TopLeft);
            FixedText(amountText, 36f, TextAlignmentOptions.TopLeft);
            if (amountText != null) amountText.textWrappingMode = TextWrappingModes.NoWrap;
            FixedText(sourcesText, 38f, TextAlignmentOptions.TopLeft);
            if (sourcesText != null) sourcesText.margin = new Vector4(10f, 8f, 10f, ScrollViewLayout.DefaultEndPadding);

            // A single inactive text probe uses the same font and wrapping as
            // the real pooled cells. Cache measured names until width changes.
            var probe = new GameObject("MaterialCaptionMeasure", typeof(RectTransform));
            probe.layer = card.gameObject.layer;
            probe.transform.SetParent(card, false);
            probe.SetActive(false);
            measureCaption = probe.AddComponent<TextMeshProUGUI>();
            measureCaption.font = grid.CaptionFont != null ? grid.CaptionFont : (detailName != null ? detailName.font : TMP_Settings.defaultFontAsset);
            FixedText(measureCaption, MaterialFontSize, TextAlignmentOptions.Top);
            measureCaption.richText = false;
            largeLayoutReady = true;
        }

        private void EnsureCategoryChips()
        {
            if (categoryButtons[0] != null || listRoot == null) return;
            var names = new[] { "すべて", "モンスター素材", "ダンジョン素材" };
            for (int i = 0; i < categoryButtons.Length; i++)
            {
                int value = i;
                Button button = InventoryUiFactory.Button(listRoot.transform, "MaterialCategory" + i,
                    names[i], Vector2.zero, new Vector2(100f, 72f));
                var rect = (RectTransform)button.transform;
                rect.anchorMin = new Vector2(i / 3f, 1f);
                rect.anchorMax = new Vector2((i + 1) / 3f, 1f);
                rect.pivot = new Vector2(.5f, 1f);
                rect.offsetMin = new Vector2(4f, -132f);
                rect.offsetMax = new Vector2(-4f, -60f);
                var label = button.GetComponentInChildren<TMP_Text>();
                FixedText(label, 34f, TextAlignmentOptions.Center);
                button.onClick.AddListener(() => {
                    if (category == value) return;
                    category = value; RefreshCategoryChips(); Refresh(true);
                });
                categoryButtons[i] = button;
            }
        }

        private bool ConfigureMaterialGrid(bool itemsChanged)
        {
            if (grid == null || measureCaption == null || grid.Viewport == null) return false;
            float viewportWidth = grid.Viewport.rect.width;
            if (viewportWidth < 100f) return false;
            float width = Mathf.Floor((viewportWidth - GridGap * (MaterialColumns - 1)) / MaterialColumns);
            if (width <= 20f) return false;
            bool widthChanged = Mathf.Abs(width - measuredWidth) > .5f;
            if (!widthChanged && !itemsChanged) return false;
            // Standard holdings are capped at 999,999; if an old/extended save
            // contains more digits, account for them rather than clipping.
            string count = "888,888";
            foreach (var entry in items)
                if (entry.Count.Length > count.Length)
                {
                    var chars = entry.Count.ToCharArray();
                    for (int i = 0; i < chars.Length; i++) if (char.IsDigit(chars[i])) chars[i] = '8';
                    count = new string(chars);
                }
            if (widthChanged || measuredCount != count)
            {
                captionHeights.Clear();
                measuredWidth = width; measuredCount = count;
            }
            float height = 54f;
            float captionWidth = Mathf.Max(1f, width - 12f);
            // The amount has a separate full-width, non-wrapping line. Measure
            // the widest repeated digit pattern at the maximum possible count
            // and use the largest font size which fits that single line.
            measureCaption.textWrappingMode = TextWrappingModes.NoWrap;
            InventoryTextStyle.Fixed(measureCaption, MaterialFontSize);
            float widest = 1f;
            for (char digit = '0'; digit <= '9'; digit++)
            {
                string sample = count.Replace('8', digit);
                float preferredWidth = measureCaption.GetPreferredValues(sample,
                    float.PositiveInfinity, float.PositiveInfinity).x;
                if (!float.IsNaN(preferredWidth) && !float.IsInfinity(preferredWidth))
                    widest = Mathf.Max(widest, preferredWidth);
            }
            quantityFont = Mathf.Clamp(Mathf.Floor(MaterialFontSize * (captionWidth - 4f) / widest),
                1f, MaterialFontSize);
            InventoryTextStyle.Fixed(measureCaption, quantityFont);
            float amountHeight = measureCaption.GetPreferredValues(count,
                float.PositiveInfinity, float.PositiveInfinity).y;
            quantityHeight = float.IsNaN(amountHeight) || float.IsInfinity(amountHeight)
                ? quantityFont + 16f : Mathf.Max(quantityFont + 12f, Mathf.Ceil(amountHeight + 10f));
            InventoryTextStyle.Fixed(measureCaption, MaterialFontSize);
            measureCaption.textWrappingMode = TextWrappingModes.Normal;
            foreach (var entry in items)
            {
                string name = entry.Name;
                if (!captionHeights.TryGetValue(name, out float preferred))
                {
                    preferred = measureCaption.GetPreferredValues(name, captionWidth, float.PositiveInfinity).y;
                    // Extra headroom for fallback glyph baselines and wrapping.
                    preferred = preferred <= 0f || float.IsNaN(preferred) || float.IsInfinity(preferred)
                        ? 108f + name.Length * MaterialFontSize : Mathf.Ceil(preferred + 12f);
                    captionHeights[name] = preferred;
                }
                height = Mathf.Max(height, preferred);
            }
            materialIconSize = Mathf.Min(132f, width - 16f);
            grid.ConfigureLayout(MaterialColumns,
                new Vector2(width, materialIconSize + 28f + height + quantityHeight), new Vector2(GridGap, 10f));
            return true;
        }

        private void RefreshCategoryChips()
        {
            for (int i = 0; i < categoryButtons.Length; i++)
            {
                var button = categoryButtons[i];
                if (button != null && button.targetGraphic != null)
                    button.targetGraphic.color = category == i
                        ? new Color(.27f, .51f, .37f, 1f)
                        : new Color(.19f, .28f, .36f, 1f);
            }
        }

        private void BindCell(EncyclopediaCellUI cell, int index)
        {
            var entry = items[index];
            cell.BindMaterial(index, entry.Material != null ? entry.Material.icon : null,
                entry.Name, entry.Count, Select, materialIconSize, MaterialFontSize, quantityFont, quantityHeight);
        }
        private void Select(int index) => ShowDetail(index, true);
        private void ShowDetail(int index, bool resetScroll)
        {
            if (index < 0 || index >= items.Count) return;
            var entry = items[index]; selectedId = entry.Id;
            if (detailIcon != null) { detailIcon.sprite = entry.Material != null ? entry.Material.icon : null; detailIcon.enabled = detailIcon.sprite != null; }
            if (detailName != null) detailName.text = entry.Name;
            if (amountText != null) amountText.text = "総所持数　" + entry.Count;
            if (sourcesText != null) sourcesText.text = definitions.Sources(entry.Id);
            if (listRoot != null) listRoot.SetActive(false);
            if (detailRoot != null) detailRoot.SetActive(true);
            if (backLabel != null) backLabel.text = "一覧へ";
            LayoutDetail();
            if (resetScroll && detailScroll != null && detailScroll.content != null)
            {
                detailScroll.StopMovement();
                detailScroll.content.anchoredPosition = Vector2.zero;
            }
        }
        private void LayoutDetail()
        {
            if (detailRoot == null || !(detailRoot.transform is RectTransform detail)) return;
            float width = detail.rect.width;
            detailWidth = width;
            if (width <= 0f) return;
            const float icon = 142f, textLeft = 162f;
            if (detailIcon != null)
            {
                var rt = detailIcon.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(8f, -8f);
                rt.sizeDelta = new Vector2(icon, icon);
            }
            float labelWidth = Mathf.Max(1f, width - textLeft - 12f);
            float nameHeight = detailName != null
                ? Mathf.Max(62f, Mathf.Ceil(detailName.GetPreferredValues(detailName.text, labelWidth, float.PositiveInfinity).y + 10f))
                : 62f;
            TopBand(detailName != null ? detailName.rectTransform : null, textLeft, 8f, 12f, nameHeight);
            float amountHeight = 52f;
            if (amountText != null)
            {
                InventoryTextStyle.Fixed(amountText, 36f);
                float numberWidth = amountText.GetPreferredValues(amountText.text,
                    float.PositiveInfinity, float.PositiveInfinity).x;
                if (!float.IsNaN(numberWidth) && !float.IsInfinity(numberWidth) && numberWidth > labelWidth)
                    InventoryTextStyle.Fixed(amountText, Mathf.Max(1f, Mathf.Floor(36f * labelWidth / numberWidth)));
                amountHeight = Mathf.Max(52f, Mathf.Ceil(amountText.GetPreferredValues(amountText.text,
                    labelWidth, float.PositiveInfinity).y + 10f));
            }
            TopBand(amountText != null ? amountText.rectTransform : null, textLeft, 16f + nameHeight, 12f, amountHeight);
            if (detailScroll != null)
                Stretch((RectTransform)detailScroll.transform, 0f, Mathf.Max(icon + 20f, 24f + nameHeight + amountHeight), 0f, 0f);
        }
        private void ShowList()
        {
            selectedId = null;
            if (listRoot != null) listRoot.SetActive(true);
            if (detailRoot != null) detailRoot.SetActive(false);
            if (backLabel != null) backLabel.text = "閉じる";
        }
        public void Back() { if (selectedId != null) ShowList(); else gameObject.SetActive(false); }
    }
}
