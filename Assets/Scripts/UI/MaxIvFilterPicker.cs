using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // Presentation-only preference; no gameplay/save data changes. The caller
    // keeps its own configured threshold and independent ON/OFF state.
    internal sealed class MaxIvFilterPicker
    {
        internal const int DefaultMinimum = 3;
        internal const int MaxCount = 11;
        private static readonly Color Normal = new Color(.23f, .34f, .42f);
        private static readonly Color Selected = new Color(.13f, .48f, .40f);
        private readonly RectTransform host;
        private readonly InventoryBottomSheet sheet;
        private readonly TMP_Text explanation, selection;
        private readonly Button[] choices = new Button[MaxCount];
        private readonly Button confirm, cancel;
        private int draft;
        private Action<int> applied;

        internal static string Caption(int count) =>
            $"◆{Mathf.Clamp(count, 1, MaxCount)}以上\n長押しで変更";

        internal MaxIvFilterPicker(Transform parent, string name)
        {
            host = parent as RectTransform;
            sheet = InventoryBottomSheet.Create(parent, name + "ThresholdSheet", () => applied = null);
            sheet.Title.text = "個体値MAX数の条件";
            explanation = InventoryUiFactory.Text(sheet.Content, "Explanation",
                "個体値がMAXの項目数で絞り込む条件を選びます。絞り込みのON・OFFは変わりません。",
                Vector2.zero, Vector2.zero, 32f);
            selection = InventoryUiFactory.Text(sheet.Content, "Current", "",
                Vector2.zero, Vector2.zero, 36f);
            for (int i = 0; i < choices.Length; i++)
            {
                int count = i + 1;
                choices[i] = InventoryUiFactory.Button(sheet.Content, "Minimum" + count, "◆" + count,
                    Vector2.zero, new Vector2(140f, 72f));
                choices[i].onClick.AddListener(() =>
                {
                    draft = count;
                    Paint();
                });
            }
            confirm = InventoryUiFactory.Button(sheet.Content, "ApplyMinimum", "変更する",
                Vector2.zero, new Vector2(300f, 72f));
            confirm.onClick.AddListener(Apply);
            cancel = InventoryUiFactory.Button(sheet.Content, "CancelMinimum", "キャンセル",
                Vector2.zero, new Vector2(300f, 72f));
            cancel.onClick.AddListener(sheet.RequestClose);
        }

        internal void Show(int count, Action<int> onApplied)
        {
            draft = Mathf.Clamp(count, 1, MaxCount);
            applied = onApplied;
            Paint();
            sheet.Show(Layout());
        }

        internal void Hide()
        {
            applied = null;
            sheet.HideImmediate();
        }

        private void Apply()
        {
            var callback = applied;
            applied = null; // Protect against another tap during the exit animation.
            sheet.RequestClose();
            callback?.Invoke(draft);
        }

        private void Paint()
        {
            selection.text = $"◆{draft}以上の仲間を表示";
            for (int i = 0; i < choices.Length; i++)
                choices[i].GetComponent<Image>().color = i + 1 == draft ? Selected : Normal;
        }

        private float Layout()
        {
            float width = Mathf.Max(200f, MonsterInventoryLayout.Width(host) - 48f);
            const float pad = 16f, gap = 10f;
            float inner = width - pad * 2f;
            float y = pad;
            y += MonsterInventoryLayout.Text(explanation, pad, y, inner, 32f) + gap;
            y += MonsterInventoryLayout.Text(selection, pad, y, inner, 36f) + gap;
            int columns = inner >= 480f ? 4 : inner >= 320f ? 3 : 2;
            float column = (inner - gap * (columns - 1)) / columns;
            for (int first = 0; first < choices.Length; first += columns)
            {
                float rowHeight = 72f;
                for (int i = first; i < choices.Length && i < first + columns; i++)
                    rowHeight = Mathf.Max(rowHeight, MonsterInventoryLayout.Button(choices[i],
                        pad + (i - first) * (column + gap), y, column));
                for (int i = first; i < choices.Length && i < first + columns; i++)
                    ((RectTransform)choices[i].transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, rowHeight);
                y += rowHeight + gap;
            }
            float half = (inner - gap) / 2f;
            float left = MonsterInventoryLayout.Button(cancel, pad, y, half);
            float right = MonsterInventoryLayout.Button(confirm, pad + half + gap, y, half);
            return y + Mathf.Max(left, right) + pad;
        }
    }
}
