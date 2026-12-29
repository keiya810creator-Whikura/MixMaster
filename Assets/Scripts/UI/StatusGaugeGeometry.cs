using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>
    /// Resource sliders are read-only gauges, not editable slider controls.
    /// Match the fill to the background instead of the default handle inset.
    /// At exactly full, do not let the empty color show through antialiased
    /// sprite edges on small / fractional-pixel mobile canvases.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StatusGaugeGeometry : MonoBehaviour
    {
        private Image background;
        private bool backgroundWasEnabled;

        internal static void Configure(Slider slider)
        {
            if (slider == null) return;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.interactable = false;

            if (slider.TryGetComponent(out StatusGaugeGeometry existing)) return;
            var fill = slider.fillRect;
            if (fill == null) return;
            var bgRect = slider.transform.Find("Background") as RectTransform;
            if (bgRect == null || bgRect == fill ||
                !bgRect.TryGetComponent(out Image bg) ||
                !fill.TryGetComponent(out Image fillImage)) return;

            var gauge = slider.gameObject.AddComponent<StatusGaugeGeometry>();
            gauge.background = bg;
            gauge.backgroundWasEnabled = bg.enabled;

            // Unity Slider drives the fill anchors, not its offsets. In the
            // default hierarchy the Fill Area is inset to accommodate a knob.
            // Copy the background's actual geometry once, then let Slider
            // continue to control the normalized length after resize.
            if (fill.parent is RectTransform fillArea &&
                fillArea != slider.transform && fillArea.parent == bgRect.parent)
            {
                fillArea.anchorMin = bgRect.anchorMin;
                fillArea.anchorMax = bgRect.anchorMax;
                fillArea.pivot = bgRect.pivot;
                fillArea.offsetMin = bgRect.offsetMin;
                fillArea.offsetMax = bgRect.offsetMax;
                fill.offsetMin = Vector2.zero;
                fill.offsetMax = Vector2.zero;
            }
            else if (fill.parent == bgRect.parent)
            {
                fill.offsetMin = bgRect.offsetMin;
                fill.offsetMax = bgRect.offsetMax;
            }

            // Both sides must use the same rounded contour at fractional
            // scales. Solid-color gauges (no sprite) keep their simple image.
            if (bg.sprite != null && fillImage.type != Image.Type.Filled &&
                bg.type != Image.Type.Filled)
            {
                fillImage.sprite = bg.sprite;
                fillImage.type = bg.type;
                fillImage.preserveAspect = bg.preserveAspect;
                fillImage.fillCenter = bg.fillCenter;
                fillImage.pixelsPerUnitMultiplier = bg.pixelsPerUnitMultiplier;
            }
            gauge.UpdateBackground(slider.normalizedValue);
        }

        internal static void Set(Slider slider, float normalized)
        {
            if (slider == null) return;
            float value = Mathf.Clamp01(normalized);
            slider.SetValueWithoutNotify(value);
            if (slider.TryGetComponent(out StatusGaugeGeometry geometry))
                geometry.UpdateBackground(value);
        }

        private void UpdateBackground(float value)
        {
            if (background == null || !backgroundWasEnabled) return;
            bool visible = value < 1f;
            if (background.enabled != visible)
                background.enabled = visible;
        }
    }
}
