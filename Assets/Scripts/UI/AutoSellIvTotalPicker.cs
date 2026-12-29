using System;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // Separate draft editor: opening it, moving the slider or backing out
    // cannot change acquisition rules until the explicit Apply button.
    internal sealed class AutoSellIvTotalPicker
    {
        private readonly RectTransform host;
        private readonly InventoryBottomSheet sheet;
        private readonly TMP_Text explanation, value, warning;
        private readonly Button toggle, apply, cancel;
        private readonly Slider slider;
        private readonly Button[] steps = new Button[6];
        private bool draftEnabled;
        private int draftThreshold;
        private Action<bool, int> applied;

        internal AutoSellIvTotalPicker(Transform parent)
        {
            host = parent as RectTransform;
            sheet = InventoryBottomSheet.Create(parent, "AutoSellTotalIvPicker", () => applied = null);
            sheet.Title.text = "個体値合計による自動売却";
            explanation = InventoryUiFactory.Text(sheet.Content, "Explanation",
                "通常の自動売却がONのとき、今までの個体値条件を満たしていても、合計が指定値以下なら売却します。称号付きも対象です。",
                Vector2.zero, Vector2.zero, 32f);
            toggle = NewButton("ToggleTotalIv", "", () => { draftEnabled = !draftEnabled; Paint(); });
            value = InventoryUiFactory.Text(sheet.Content, "CurrentTotal", "",
                Vector2.zero, Vector2.zero, 36f);
            slider = CreateSlider(sheet.Content);
            slider.onValueChanged.AddListener(number =>
            {
                draftThreshold = Mathf.RoundToInt(number);
                Paint();
            });
            int[] deltas = { -100, -10, -1, 1, 10, 100 };
            for (int i = 0; i < steps.Length; i++)
            {
                int delta = deltas[i];
                steps[i] = NewButton("Step" + i, delta > 0 ? "+" + delta : delta.ToString(),
                    () =>
                    {
                        draftThreshold = MonsterAutoSellRules.ClampTotalThreshold(draftThreshold + delta);
                        slider.SetValueWithoutNotify(draftThreshold);
                        Paint();
                    });
            }
            warning = InventoryUiFactory.Text(sheet.Content, "Warning", "",
                Vector2.zero, Vector2.zero, 30f);
            warning.color = new Color(1f, .79f, .44f);
            cancel = NewButton("Cancel", "キャンセル", sheet.RequestClose);
            apply = NewButton("Apply", "設定を適用する", Apply);
        }

        internal void Show(bool enabled, int threshold, Action<bool, int> callback)
        {
            draftEnabled = enabled;
            draftThreshold = MonsterAutoSellRules.ClampTotalThreshold(threshold);
            applied = callback;
            slider.SetValueWithoutNotify(draftThreshold);
            Paint();
            sheet.Show(Layout());
        }

        internal void Hide()
        {
            applied = null;
            sheet.HideImmediate();
        }

        private Button NewButton(string id, string caption, Action click)
        {
            var button = InventoryUiFactory.Button(sheet.Content, id, caption,
                Vector2.zero, new Vector2(220f, 72f));
            button.onClick.AddListener(() => click());
            return button;
        }

        private void Paint()
        {
            toggle.GetComponentInChildren<TMP_Text>(true).text =
                draftEnabled ? "追加条件：ON（タップでOFF）" : "追加条件：OFF（タップでON）";
            toggle.GetComponent<Image>().color = draftEnabled
                ? new Color(.18f, .50f, .37f) : new Color(.23f, .34f, .42f);
            value.text = draftThreshold.ToString("N0") + " / 1,100 以下を売却";
            bool all = draftEnabled && draftThreshold == MonsterAutoSellRules.MaximumTotal;
            string warningText = all
                ? "注意：この設定では、通常ON時に新規入手する全個体（保護対象を除く）が売却されます。"
                : "※ 今後の入手だけに適用。所持済み・確定入手など従来の保護対象は売却されません。";
            bool warningChanged = warning.text != warningText;
            warning.text = warningText;
            apply.GetComponentInChildren<TMP_Text>(true).text = all ? "全対象を売却する設定で適用" : "設定を適用する";
            apply.GetComponent<Image>().color = all ? new Color(.58f, .23f, .19f) : new Color(.25f, .42f, .31f);
            if (warningChanged && sheet.IsOpen) sheet.RefreshHeight(Layout());
        }

        private void Apply()
        {
            var callback = applied;
            applied = null;
            sheet.RequestClose();
            callback?.Invoke(draftEnabled, draftThreshold);
        }

        private float Layout()
        {
            float width = Mathf.Max(200f, MonsterInventoryLayout.Width(host) - 48f);
            const float pad = 16f, gap = 10f;
            float inner = width - pad * 2f, y = pad;
            y += MonsterInventoryLayout.Text(explanation, pad, y, inner, 32f) + gap;
            y += MonsterInventoryLayout.Button(toggle, pad, y, inner) + gap;
            y += MonsterInventoryLayout.Text(value, pad, y, inner, 36f) + gap;
            MonsterInventoryLayout.Place((RectTransform)slider.transform, pad, y, inner, 84f);
            y += 84f + gap;
            float column = (inner - gap * 2f) / 3f;
            for (int first = 0; first < 6; first += 3)
            {
                float h = 72f;
                for (int i = 0; i < 3; i++)
                    h = Mathf.Max(h, MonsterInventoryLayout.Button(steps[first + i], pad + i * (column + gap), y, column));
                for (int i = 0; i < 3; i++)
                    ((RectTransform)steps[first + i].transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, h);
                y += h + gap;
            }
            y += MonsterInventoryLayout.Text(warning, pad, y, inner, 30f) + gap;
            float half = (inner - gap) / 2f;
            float cancelH = MonsterInventoryLayout.Button(cancel, pad, y, half);
            float applyH = MonsterInventoryLayout.Button(apply, pad + half + gap, y, half);
            return y + Mathf.Max(cancelH, applyH) + pad;
        }

        private static Slider CreateSlider(Transform parent)
        {
            var root = new GameObject("TotalThresholdSlider", typeof(RectTransform), typeof(Slider));
            root.transform.SetParent(parent, false);
            var slider = root.GetComponent<Slider>();
            slider.minValue = 0;
            slider.maxValue = MonsterAutoSellRules.MaximumTotal;
            slider.wholeNumbers = true;
            slider.direction = Slider.Direction.LeftToRight;
            var track = new GameObject("Track", typeof(RectTransform), typeof(Image));
            track.transform.SetParent(root.transform, false);
            var trackRect = (RectTransform)track.transform;
            trackRect.anchorMin = new Vector2(0f, .5f);
            trackRect.anchorMax = new Vector2(1f, .5f);
            trackRect.offsetMin = new Vector2(26f, -12f);
            trackRect.offsetMax = new Vector2(-26f, 12f);
            track.GetComponent<Image>().color = new Color(.16f, .22f, .29f);
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(track.transform, false);
            var fillRect = (RectTransform)fill.transform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            fill.GetComponent<Image>().color = new Color(.34f, .72f, .55f);
            fill.GetComponent<Image>().raycastTarget = false;
            // Full-height transparent touch area: the slider track is small
            // visually but can be tapped/dragged throughout the 84px band.
            var area = new GameObject("HandleArea", typeof(RectTransform), typeof(Image));
            area.transform.SetParent(root.transform, false);
            var areaRect = (RectTransform)area.transform;
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = new Vector2(26f, 0f);
            areaRect.offsetMax = new Vector2(-26f, 0f);
            area.GetComponent<Image>().color = Color.clear;
            var handle = new GameObject("Handle", typeof(RectTransform));
            handle.transform.SetParent(area.transform, false);
            var handleRect = (RectTransform)handle.transform;
            handleRect.anchorMin = new Vector2(0f, .5f);
            handleRect.anchorMax = new Vector2(0f, .5f);
            handleRect.sizeDelta = new Vector2(52f, 56f);
            var visual = new GameObject("Visual", typeof(RectTransform), typeof(Image));
            visual.transform.SetParent(handle.transform, false);
            var visualRect = (RectTransform)visual.transform;
            visualRect.anchorMin = visualRect.anchorMax = new Vector2(.5f, .5f);
            visualRect.pivot = new Vector2(.5f, .5f);
            visualRect.anchoredPosition = Vector2.zero;
            visualRect.sizeDelta = new Vector2(28f, 36f);
            var handleImage = visual.GetComponent<Image>();
            handleImage.color = new Color(.86f, .93f, 1f);
            handleImage.raycastTarget = false;
            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImage;
            slider.SetValueWithoutNotify(0f);
            return slider;
        }
    }
}
