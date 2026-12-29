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

        private void Awake() { if (backButton != null) backButton.onClick.AddListener(Back); }
        private void Start() { if (!opened) gameObject.SetActive(false); }
        private void OnDestroy() { if (backButton != null) backButton.onClick.RemoveListener(Back); }
        private void OnDisable() { Unsubscribe(); opened = false; }
        private void LateUpdate()
        {
            if (!opened) return;
            if (inventory == null && Time.unscaledTime >= retryAt) { retryAt = Time.unscaledTime + .5f; BindInventory(); dirty = true; }
            if (dirty) { dirty = false; Refresh(false); }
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
            if (grid != null) { if (changed) grid.SetData(items.Count, BindCell); else grid.RefreshVisible(); }
            if (selectedId != null)
            {
                int index = items.FindIndex(x => x.Id == selectedId);
                if (index < 0) ShowList(); else ShowDetail(index, false);
            }
        }

        private void EnsureCategoryChips()
        {
            if (categoryButtons[0] != null || listRoot == null || grid == null) return;
            var scroll = grid.GetComponentInParent<ScrollRect>(true);
            if (scroll == null || !(scroll.transform is RectTransform scrollRect) ||
                scrollRect.parent != listRoot.transform) return;
            // The authored list has a count line above the grid. Insert a single
            // 72-unit control row in that gap and keep the original bottom edge.
            const float rowHeight = 72f;
            Vector2 originalPosition = scrollRect.anchoredPosition;
            Vector2 originalSize = scrollRect.sizeDelta;
            if (scrollRect.rect.height < rowHeight * 3f) return;
            scrollRect.anchoredPosition = originalPosition - new Vector2(0f, rowHeight);
            scrollRect.sizeDelta = originalSize - new Vector2(0f, rowHeight);
            if (emptyText != null)
                emptyText.rectTransform.anchoredPosition -= new Vector2(0f, rowHeight);
            var names = new[] { "すべて", "モンスター素材", "ダンジョン素材" };
            for (int i = 0; i < categoryButtons.Length; i++)
            {
                int value = i;
                Button button = InventoryUiFactory.Button(listRoot.transform, "MaterialCategory" + i,
                    names[i], Vector2.zero, new Vector2(100f, 60f));
                var rect = (RectTransform)button.transform;
                rect.anchorMin = new Vector2(i / 3f, 1f);
                rect.anchorMax = new Vector2((i + 1) / 3f, 1f);
                rect.pivot = new Vector2(.5f, 1f);
                rect.offsetMin = new Vector2(4f, originalPosition.y - 64f);
                rect.offsetMax = new Vector2(-4f, originalPosition.y - 4f);
                var label = button.GetComponentInChildren<TMP_Text>();
                InventoryTextStyle.Fixed(label, 32f);
                button.onClick.AddListener(() => {
                    if (category == value) return;
                    category = value; RefreshCategoryChips(); Refresh(true);
                });
                categoryButtons[i] = button;
            }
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
            cell.Bind(index, entry.Material != null ? entry.Material.icon : null,
                entry.Name + "\n" + entry.Count, false, Select);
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
            if (resetScroll && detailScroll != null) { Canvas.ForceUpdateCanvases(); detailScroll.StopMovement(); detailScroll.verticalNormalizedPosition = 1f; }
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
