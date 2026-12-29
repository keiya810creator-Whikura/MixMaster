using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace MixMaster.UI
{
    // Scoped layout for encyclopedia and party preset cards, including older
    // scene instances. The backdrop remains full screen; only the content card
    // is moved inside the device safe area. No shared grid/prefab changes.
    internal static class CollectionWideLayout
    {
        internal static void SafeCard(RectTransform card, bool bringForward = false)
        {
            if (card == null || !(card.parent is RectTransform parent)) return;
            var safe = parent.GetComponent<SafeAreaLayout>();
            if (safe == null)
            {
                var go = new GameObject(card.name + "SafeArea", typeof(RectTransform));
                go.layer = card.gameObject.layer;
                var frame = (RectTransform)go.transform;
                frame.SetParent(parent, false);
                frame.SetSiblingIndex(card.GetSiblingIndex());
                Stretch(frame, 0f, 0f, 0f, 0f);
                card.SetParent(frame, false);
                card.localScale = Vector3.one;
                safe = go.AddComponent<SafeAreaLayout>();
            }
            safe.Apply();
            Stretch(card, 8f, 12f, 8f, 12f);
            if (bringForward)
            {
                if (safe.transform.name == card.name + "SafeArea") safe.transform.SetAsLastSibling();
                card.SetAsLastSibling();
            }
        }

        internal static RectTransform Rect(Transform root, string path) => root != null ? root.Find(path) as RectTransform : null;
        internal static RectTransform Rect(Component widget) => widget != null ? widget.transform as RectTransform : null;
        internal static RectTransform Rect(GameObject widget) => widget != null ? widget.transform as RectTransform : null;

        internal static void Stretch(RectTransform rect, float left, float top, float right, float bottom)
        {
            if (rect == null) return;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = new Vector2(left, bottom); rect.offsetMax = new Vector2(-right, -top);
        }

        internal static void Band(RectTransform rect, float x0, float x1, float y0, float y1,
            float left, float bottom, float right, float top)
        {
            if (rect == null) return;
            rect.anchorMin = new Vector2(x0, y0);
            rect.anchorMax = new Vector2(x1, y1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
        }

        internal static void Top(RectTransform rect, float left, float right, float top, float height, float anchor = 1f)
            => Band(rect, 0f, 1f, anchor, anchor, left, -top - height, -right, -top);

        internal static void Bottom(RectTransform rect, float left, float right, float bottom, float height)
            => Band(rect, 0f, 1f, 0f, 0f, left, bottom, -right, bottom + height);

        internal static void RightTop(RectTransform rect, float right, float top, float width, float height)
            => Band(rect, 1f, 1f, 1f, 1f, -right - width, -top - height, -right, -top);

        internal static void Label(TMP_Text text, float minimum, float maximum, TextAlignmentOptions alignment)
        {
            if (text == null) return;
            text.enableAutoSizing = true;
            text.fontSize = maximum;
            text.fontSizeMin = minimum;
            text.fontSizeMax = maximum;
            text.enableWordWrapping = true;
            text.alignment = alignment;
        }

        internal static void ButtonLabel(Button button, float minimum = 26f, float maximum = 36f)
            => Label(button != null ? button.GetComponentInChildren<TMP_Text>(true) : null, minimum, maximum, TextAlignmentOptions.Center);

        // ProgressionPanelUI is shared by unrelated systems. Widen only the
        // reward/recipe instances requested by the encyclopedia, preserving
        // their existing six-button pool and event handlers.
        internal static void Progression(ProgressionPanelUI panel)
        {
            if (panel == null) return;
            var card = Rect(panel.transform, "Card");
            if (card == null && panel.transform.Find("CardSafeArea") != null)
                card = Rect(panel.transform, "CardSafeArea/Card");
            if (card == null) return;
            SafeCard(card, true);
            Top(Rect(card, "Title"), 16f, 232f, 12f, 80f);
            RightTop(Rect(card, "Close"), 12f, 12f, 200f, 76f);
            Top(Rect(card, "Status"), 16f, 16f, 102f, 110f);
            // Rows share the entire space between the introduction and footer;
            // each expands with the actual usable height, rather than moving
            // the fixed legacy rows to the card's upper-left corner.
            const float listBottom = 210f, listTop = -226f;
            for (int i = 0; i < 6; i++)
            {
                float low = (5f - i) / 6f, high = (6f - i) / 6f;
                var row = Rect(card, "Row" + i);
                Band(row, 0f, 1f, low, high, 16f,
                    Mathf.Lerp(listBottom, listTop, low) + 5f,
                    -16f, Mathf.Lerp(listBottom, listTop, high) - 5f);
                var label = row != null ? row.GetComponentInChildren<TMP_Text>(true) : null;
                Label(label, 26f, 34f, TextAlignmentOptions.MidlineLeft);
            }
            Stretch(Rect(card, "TextScroll"), 16f, 226f, 16f, 210f);
            Band(Rect(card, "Previous"), 0f, 0f, 0f, 0f, 16f, 118f, 216f, 194f);
            Band(Rect(card, "Next"), 1f, 1f, 0f, 0f, -216f, 118f, -16f, 194f);
            Bottom(Rect(card, "Page"), 232f, 232f, 118f, 76f);
            Band(Rect(card, "Primary"), 0f, .5f, 0f, 0f, 16f, 22f, -8f, 104f);
            Band(Rect(card, "Secondary"), .5f, 1f, 0f, 0f, 8f, 22f, -16f, 104f);
            foreach (string name in new[] { "Close", "Previous", "Next", "Primary", "Secondary" })
            {
                var rect = Rect(card, name);
                ButtonLabel(rect != null ? rect.GetComponent<Button>() : null);
            }
            Label(Rect(card, "Title")?.GetComponent<TMP_Text>(), 30f, 44f, TextAlignmentOptions.MidlineLeft);
            Label(Rect(card, "Status")?.GetComponent<TMP_Text>(), 24f, 32f, TextAlignmentOptions.MidlineLeft);
            Label(Rect(card, "Page")?.GetComponent<TMP_Text>(), 24f, 34f, TextAlignmentOptions.Center);
        }
    }
}
