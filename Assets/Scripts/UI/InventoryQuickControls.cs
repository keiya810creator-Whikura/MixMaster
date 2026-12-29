using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // Persistent, small runtime chrome: existing selectors are moved, not
    // cloned, into a modal bottom sheet. The same filters/listeners remain live.
    internal sealed class InventoryQuickControls
    {
        private static readonly Color Normal = new Color(.23f, .34f, .42f, 1f);
        private static readonly Color Selected = new Color(.13f, .48f, .40f, 1f);
        private readonly Button[] chips;
        private readonly string[] captions;
        private readonly Button advanced;
        private readonly InventoryBottomSheet filterSheet;
        private readonly TMP_Text[] headings;
        private readonly TMP_Dropdown[] selectors;
        private readonly Button direction, reset;
        private readonly System.Collections.Generic.List<Button> extraFilters = new System.Collections.Generic.List<Button>();
        private readonly RectTransform footer;
        private readonly TMP_Text count;
        private readonly Button[] operations;
        private readonly bool[] requiresSelection;
        private float lastWidth;

        internal InventoryQuickControls(Transform host, Transform toolbar, string id, string[] captions,
            Action<int> toggle, TMP_Dropdown[] selectors, string[] headingNames,
            Button direction, Action clear, string[] operationNames, Action[] actions, bool[] requiresSelection)
        {
            this.captions = captions;
            this.selectors = selectors;
            this.direction = direction;
            this.requiresSelection = requiresSelection;
            chips = new Button[captions.Length];
            for (int i = 0; i < captions.Length; i++)
            {
                int index = i;
                chips[i] = NewButton(toolbar, id + "Chip" + i, captions[i], () =>
                {
                    var hold = chips[index].GetComponent<FilterChipLongPress>();
                    if (hold == null || !hold.SuppressTap) toggle(index);
                });
            }

            filterSheet = InventoryBottomSheet.Create(host, id + "AdvancedFilters", null,
                () => { foreach (var selector in selectors) if (selector.IsExpanded) return false; return true; });
            filterSheet.Title.text = "詳細絞り込み・並び替え";
            advanced = NewButton(toolbar, id + "AdvancedButton", "詳細条件", () =>
            {
                filterSheet.Show(LayoutAdvanced(lastWidth));
            });
            headings = new TMP_Text[selectors.Length];
            for (int i = 0; i < selectors.Length; i++)
            {
                Transform old = selectors[i].transform.parent;
                headings[i] = old.Find(headingNames[i])?.GetComponent<TMP_Text>();
                if (headings[i] == null)
                    headings[i] = InventoryUiFactory.Text(filterSheet.Content, headingNames[i],
                        i == 0 ? "並び順" : "絞り込み条件", Vector2.zero, Vector2.zero, 32f);
                else headings[i].transform.SetParent(filterSheet.Content, false);
                selectors[i].transform.SetParent(filterSheet.Content, false);
            }
            direction.transform.SetParent(filterSheet.Content, false);
            reset = NewButton(filterSheet.Content, id + "ResetFilters", "絞り込みをすべて解除", clear);

            var go = new GameObject(id + "BulkFooter", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(host, false);
            footer = (RectTransform)go.transform;
            footer.GetComponent<Image>().color = new Color(.08f, .13f, .19f, 1f);
            count = InventoryUiFactory.Text(footer, "SelectionCount", "", Vector2.zero, Vector2.zero, 32f);
            operations = new Button[actions.Length];
            for (int i = 0; i < actions.Length; i++)
                operations[i] = NewButton(footer, "Action" + i, operationNames[i], actions[i]);
            if (operations.Length > 0) operations[0].GetComponent<Image>().color = new Color(.5f, .24f, .24f, 1f);
            go.SetActive(false);
        }

        private static Button NewButton(Transform parent, string name, string caption, Action click)
        {
            var button = InventoryUiFactory.Button(parent, name, caption, Vector2.zero, new Vector2(160f, 68f));
            button.onClick.AddListener(() => click?.Invoke());
            return button;
        }

        internal Button AddAdvancedButton(string name, string caption, Action click)
        {
            var button = NewButton(filterSheet.Content, name, caption, click);
            extraFilters.Add(button);
            return button;
        }

        internal void RefreshAdvancedLayout()
        {
            if (filterSheet.IsOpen) filterSheet.RefreshHeight(LayoutAdvanced(lastWidth));
        }

        internal void SetChipCaption(int index, string caption)
        {
            if (index >= 0 && index < captions.Length) captions[index] = caption;
        }

        internal void AttachLongPress(int index, Action held)
        {
            if (index >= 0 && index < chips.Length) FilterChipLongPress.Attach(chips[index], held);
        }

        internal void RefreshChips(bool[] active, int detailedCount)
        {
            for (int i = 0; i < chips.Length; i++)
            {
                var label = chips[i].GetComponentInChildren<TMP_Text>(true);
                string caption = active[i] ? "ON " + captions[i] : captions[i];
                if (label.text != caption) label.text = caption;
                chips[i].GetComponent<Image>().color = active[i] ? Selected : Normal;
            }
            advanced.GetComponent<Image>().color = detailedCount > 0 ? Selected : Normal;
            var advancedText = advanced.GetComponentInChildren<TMP_Text>(true);
            string detailed = detailedCount > 0 ? $"詳細条件({detailedCount})" : "詳細条件";
            if (advancedText.text != detailed) advancedText.text = detailed;
        }

        internal void Close()
        {
            foreach (var selector in selectors)
                if (selector.IsExpanded) selector.Hide();
            filterSheet.HideImmediate();
        }

        internal void RefreshBulk(bool selecting, int selectedCount, string unit)
        {
            if (footer.gameObject.activeSelf != selecting)
                footer.gameObject.SetActive(selecting);
            if (!selecting) return;
            string caption = $"選択中 {selectedCount:N0}{unit}";
            if (count.text != caption) count.text = caption;
            for (int i = 0; i < operations.Length; i++)
                operations[i].interactable = !requiresSelection[i] || selectedCount > 0;
        }

        // Top toolbar: chips in their own row, ordinary tools in a second row.
        internal float LayoutToolbar(float hostWidth, float inner, Button auto, Button bulk, Button extra = null)
        {
            lastWidth = hostWidth;
            float chipHeight = LayoutRow(chips, inner, 0f);
            Button[] toolButtons = extra != null
                ? new[] { advanced, auto, bulk, extra } : new[] { advanced, auto, bulk };
            float total = chipHeight + 8f + LayoutRow(toolButtons, inner, chipHeight + 8f) + 8f;
            if (filterSheet.IsOpen) filterSheet.RefreshHeight(LayoutAdvanced(hostWidth));
            return total;
        }

        private float LayoutAdvanced(float width)
        {
            width = Mathf.Max(200f, width - 48f);
            const float pad = 16f;
            float inner = width - pad * 2f, y = pad;
            for (int i = 0; i < selectors.Length; i++)
            {
                y += MonsterInventoryLayout.Text(headings[i], pad, y, inner, 32f);
                y += MonsterInventoryLayout.Dropdown(selectors[i], pad, y, inner) + 12f;
                if (i == 0)
                    y += MonsterInventoryLayout.Button(direction, pad, y, inner) + 12f;
            }
            foreach (var button in extraFilters)
                y += MonsterInventoryLayout.Button(button, pad, y, inner) + 12f;
            y += MonsterInventoryLayout.Button(reset, pad, y, inner) + pad;
            return y;
        }

        private static float LayoutRow(Button[] buttons, float width, float top)
        {
            const float gap = 8f;
            int visible = 0;
            foreach (var b in buttons) if (b != null && b.gameObject.activeSelf) visible++;
            if (visible == 0) return 0f;
            float column = Mathf.Max(1f, (width - gap * (visible - 1)) / visible);
            float h = 0f, x = 0f;
            foreach (var b in buttons)
            {
                if (b == null || !b.gameObject.activeSelf) continue;
                h = Mathf.Max(h, MonsterInventoryLayout.Button(b, x, top, column));
                x += column + gap;
            }
            // Reserve enough space for chip captions while selected (including
            // ON markers) even before they are selected.
            h = Mathf.Max(78f, h);
            foreach (var b in buttons)
                if (b != null && b.gameObject.activeSelf)
                    ((RectTransform)b.transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, h);
            return h;
        }

        // Place above the existing paging bar; controllers reserve the returned
        // height in their list's lower inset. Hidden when not selecting.
        internal float LayoutFooter(float width, float pagingHeight)
        {
            if (!footer.gameObject.activeSelf) return 0f;
            const float pad = 16f;
            float inner = Mathf.Max(1f, width - pad * 2f);
            MonsterInventoryLayout.Style(count, 32f, TextAlignmentOptions.Center);
            float labelH = MonsterInventoryLayout.Measure(count, inner, 54f);
            MonsterInventoryLayout.Place(count.rectTransform, pad, 4f, inner, labelH);
            float actionTop = labelH + 8f;
            float actionH = LayoutRow(operations, inner, actionTop);
            foreach (var b in operations)
                ((RectTransform)b.transform).anchoredPosition += new Vector2(pad, 0f);
            float total = actionTop + actionH + 8f;
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.pivot = new Vector2(.5f, 0f);
            footer.anchoredPosition = new Vector2(0f, pagingHeight);
            footer.sizeDelta = new Vector2(0f, total);
            return total;
        }
    }
}
