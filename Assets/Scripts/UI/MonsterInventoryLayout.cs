using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // Geometry is measured in the safe-area canvas' logical pixels. A fixed
    // font never shrinks to squeeze a long name into a legacy 20px label.
    internal static class MonsterInventoryLayout
    {
        internal const float BodyFont = 32f;
        internal const float ButtonFont = 30f;
        private sealed class Metrics { internal string Text; internal TMP_FontAsset FontAsset; internal bool Rich; internal float Width, Font, Minimum, Height; }
        private sealed class DropdownMetrics { internal float Width, Line; internal int OptionsHash; }
        private static readonly ConditionalWeakTable<TMP_Dropdown, DropdownMetrics> dropdownMeasurements = new ConditionalWeakTable<TMP_Dropdown, DropdownMetrics>();
        private static readonly ConditionalWeakTable<TMP_Text, Metrics> measurements = new ConditionalWeakTable<TMP_Text, Metrics>();

        internal static float Width(RectTransform rect, float fallback = 980f)
            => rect != null && rect.rect.width > 300f ? rect.rect.width : fallback;

        internal static void Place(RectTransform rect, float left, float top, float width, float height)
        {
            if (rect == null) return;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(Mathf.Max(1f, width), Mathf.Max(1f, height));
        }

        internal static void Stretch(RectTransform rect, float left, float top, float right, float bottom)
        {
            if (rect == null) return;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        internal static void Style(TMP_Text text, float size, TextAlignmentOptions alignment)
        {
            if (text == null) return;
            InventoryTextStyle.Fixed(text, size);
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            text.alignment = alignment;
            text.margin = Vector4.zero;
        }

        internal static float Measure(TMP_Text text, float width, float minimum)
        {
            if (text == null) return minimum;
            width = Mathf.Max(1f, width);
            var previous = measurements.GetValue(text, _ => new Metrics());
            if (previous.Text == text.text && previous.Width == width && previous.Font == text.fontSize &&
                previous.FontAsset == text.font && previous.Rich == text.richText && previous.Minimum == minimum)
                return previous.Height;
            float h = text.GetPreferredValues(text.text ?? string.Empty, width, float.PositiveInfinity).y;
            previous.Text = text.text; previous.Width = width; previous.Font = text.fontSize; previous.Minimum = minimum;
            previous.FontAsset = text.font; previous.Rich = text.richText;
            previous.Height = float.IsNaN(h) || float.IsInfinity(h) ? minimum : Mathf.Max(minimum, Mathf.Ceil(h + 12f));
            return previous.Height;
        }

        internal static float Text(TMP_Text text, float x, float y, float w, float font = BodyFont)
        {
            if (text == null || !text.gameObject.activeSelf || string.IsNullOrWhiteSpace(text.text)) return 0;
            Style(text, font, TextAlignmentOptions.TopLeft);
            float h = Measure(text, w, font + 14f);
            Place(text.rectTransform, x, y, w, h);
            return h;
        }

        internal static float Button(Button button, float x, float y, float w)
        {
            if (button == null || !button.gameObject.activeSelf) return 0;
            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            Style(label, ButtonFont, TextAlignmentOptions.Center);
            float h = Mathf.Max(68f, Measure(label, w - 24f, 56f) + 12f);
            Place((RectTransform)button.transform, x, y, w, h);
            if (label != null) Stretch(label.rectTransform, 12f, 6f, 12f, 6f);
            return h;
        }

        internal static float Dropdown(TMP_Dropdown dropdown, float x, float y, float w)
        {
            if (dropdown == null || !dropdown.gameObject.activeSelf) return 0;
            Style(dropdown.captionText, ButtonFont, TextAlignmentOptions.MidlineLeft);
            Style(dropdown.itemText, ButtonFont, TextAlignmentOptions.MidlineLeft);
            // Size the caption and every option for the longest option so
            // sorting/behavior changes do not shift the surrounding controls.
            float textWidth = Mathf.Max(1f, w - 72f), line = 50f;
            if (dropdown.captionText != null)
            {
                int hash = dropdown.options.Count;
                unchecked { foreach (var option in dropdown.options) hash = hash * 31 + (option.text?.GetHashCode() ?? 0); }
                var metrics = dropdownMeasurements.GetValue(dropdown, _ => new DropdownMetrics());
                if (metrics.Width == textWidth && metrics.OptionsHash == hash) line = metrics.Line;
                else
                {
                    foreach (var option in dropdown.options)
                    {
                        float h = dropdown.captionText.GetPreferredValues(option.text ?? string.Empty, textWidth, float.PositiveInfinity).y;
                        if (!float.IsNaN(h) && !float.IsInfinity(h)) line = Mathf.Max(line, Mathf.Ceil(h + 16f));
                    }
                    metrics.Width = textWidth; metrics.OptionsHash = hash; metrics.Line = line;
                }
            }
            float height = Mathf.Max(72f, line + 14f);
            Place((RectTransform)dropdown.transform, x, y, w, height);
            if (dropdown.captionText != null) Stretch(dropdown.captionText.rectTransform, 16f, 6f, 50f, 6f);
            if (dropdown.template != null)
            {
                var item = dropdown.template.GetComponentInChildren<Toggle>(true);
                if (item != null && item.transform is RectTransform itemRect)
                {
                    itemRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                    if (dropdown.itemText != null) Stretch(dropdown.itemText.rectTransform, 48f, 6f, 10f, 6f);
                    dropdown.template.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                        Mathf.Min(420f, height * Mathf.Max(1, dropdown.options.Count) + 24f));
                    var scroll = dropdown.template.GetComponent<ScrollRect>();
                    if (scroll != null) ScrollViewLayout.Prepare(scroll);
                }
            }
            return height;
        }
    }
}
