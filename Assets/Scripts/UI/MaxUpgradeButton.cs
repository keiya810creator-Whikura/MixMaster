using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // Keep authored buttons/listeners, and fit MAX alongside the existing
    // single/long press control. Works in both foldout and legacy fixed layouts.
    internal static class MaxUpgradeButton
    {
        internal static Button Beside(Button original, Action click)
        {
            if (original == null) return null;
            var source = (RectTransform)original.transform;
            var parent = (RectTransform)source.parent;
            var button = InventoryUiFactory.Button(parent, original.name + "Max", "MAX",
                Vector2.zero, Vector2.zero);
            button.gameObject.layer = original.gameObject.layer;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            var template = original.GetComponentInChildren<TMP_Text>(true);
            if (template != null) label.font = template.font;
            label.gameObject.layer = original.gameObject.layer;
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 16;
            label.fontSizeMax = 30;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Truncate;
            label.raycastTarget = false;
            var image = button.GetComponent<Image>();
            if (image != null) image.color = new Color(.18f, .38f, .45f, 1f);

            if (parent.GetComponent<VerticalLayoutGroup>() != null)
            {
                int sibling = source.GetSiblingIndex();
                float height = Mathf.Max(64f, LayoutUtility.GetPreferredHeight(source));
                var row = FacilityAccordionCard.Line(parent, original.name + "PurchaseRow", height);
                row.gameObject.layer = parent.gameObject.layer;
                row.SetSiblingIndex(sibling);
                FacilityAccordionCard.MoveButton(row, original, height, 28f);
                FacilityAccordionCard.MoveButton(row, button, height, 28f);
                var a = FacilityAccordionCard.Element(source);
                var b = FacilityAccordionCard.Element((RectTransform)button.transform);
                a.minWidth = a.preferredWidth = b.minWidth = b.preferredWidth = 0;
                a.flexibleWidth = b.flexibleWidth = 1;
                // MoveButton fixes fonts; restore the adaptive multiline MAX label.
                label.enableAutoSizing = true;
                label.fontSizeMin = 16;
                label.fontSizeMax = 30;
            }
            else
            {
                var rect = (RectTransform)button.transform;
                var min = source.anchorMin; var max = source.anchorMax;
                var low = source.offsetMin; var high = source.offsetMax;
                float splitAnchor = (min.x + max.x) * .5f;
                float splitOffset = (low.x + high.x) * .5f;
                source.anchorMax = new Vector2(splitAnchor, max.y);
                source.offsetMin = low;
                source.offsetMax = new Vector2(splitOffset - 4f, high.y);
                rect.anchorMin = new Vector2(splitAnchor, min.y);
                rect.anchorMax = max;
                rect.offsetMin = new Vector2(splitOffset + 4f, low.y);
                rect.offsetMax = high;
                if (template != null)
                {
                    template.enableAutoSizing = true;
                    template.fontSizeMin = 14f;
                    template.fontSizeMax = Mathf.Min(30f, template.fontSize);
                }
            }
            button.onClick.AddListener(() =>
            {
                if (!button.IsActive() || !button.IsInteractable()) return;
                original.GetComponent<HoldToUpgradeButton>()?.CancelPendingPress();
                click?.Invoke();
            });
            return button;
        }

        internal static void Set(Button button, int count, string cost)
        {
            if (button == null) return;
            button.interactable = count > 0;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = count > 0 ? "MAX（＋" + count.ToString("N0") + "）\n" + cost : "MAX";
        }
    }
}
