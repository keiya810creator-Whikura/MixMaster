using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // The result/confirmation is created lazily and reused. Existing prefabs
    // and scenes acquire the new buttons without a scene or asset replacement.
    internal static class RecommendedEquipmentUI
    {
        private const string OverlayName = "RecommendedEquipmentFeedback";

        internal static Button Button(Transform parent, string name, string caption,
            Vector2 position, Vector2 size, TMP_Text fontSource, Action action)
        {
            var existing = parent.Find(name);
            var button = existing != null ? existing.GetComponent<Button>() : null;
            if (button == null) button = InventoryUiFactory.Button(parent, name, caption, position, size);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                if (fontSource != null) label.font = fontSource.font;
                label.text = caption;
                label.enableWordWrapping = false;
            }
            button.onClick.AddListener(() => action());
            return button;
        }

        internal static void Show(Transform parent, TMP_Text fontSource, string message, Action confirm = null,
            string title = "おすすめ装備", string confirmLabel = "装備する")
        {
            Transform root = SafeAreaLayout.ContentRoot(parent);
            if (root == null) root = parent;
            var overlay = root.Find(OverlayName) as RectTransform;
            if (overlay == null)
            {
                overlay = ImageRect(root, OverlayName, new Color(.015f,.025f,.045f,.94f), Vector2.zero, Vector2.one);
                var card = ImageRect(overlay, "Card", new Color(.105f,.17f,.25f,1f),
                    new Vector2(.07f,.32f), new Vector2(.93f,.68f));
                var heading = InventoryUiFactory.Text(card, "Heading", "おすすめ装備", Vector2.zero, Vector2.zero, 34f);
                Place(heading.rectTransform, new Vector2(.05f,.76f), new Vector2(.95f,.95f));
                heading.alignment = TextAlignmentOptions.Center;
                var body = InventoryUiFactory.Text(card, "Result", "", Vector2.zero, Vector2.zero, 30f);
                Place(body.rectTransform, new Vector2(.06f,.27f), new Vector2(.94f,.75f));
                body.alignment = TextAlignmentOptions.Center;
                body.enableWordWrapping = true;
                var cancel = InventoryUiFactory.Button(card, "Cancel", "キャンセル", Vector2.zero, Vector2.zero);
                var apply = InventoryUiFactory.Button(card, "Apply", "閉じる", Vector2.zero, Vector2.zero);
                Place((RectTransform)cancel.transform, new Vector2(.06f,.05f), new Vector2(.48f,.23f));
                Place((RectTransform)apply.transform, new Vector2(.52f,.05f), new Vector2(.94f,.23f));
                if (fontSource != null)
                    foreach (var label in overlay.GetComponentsInChildren<TMP_Text>(true))
                        label.font = fontSource.font;
            }
            overlay.Find("Card/Heading").GetComponent<TMP_Text>().text = title;
            var text = overlay.Find("Card/Result").GetComponent<TMP_Text>();
            text.text = message;
            var cancelButton = overlay.Find("Card/Cancel").GetComponent<Button>();
            var applyButton = overlay.Find("Card/Apply").GetComponent<Button>();
            cancelButton.onClick.RemoveAllListeners();
            applyButton.onClick.RemoveAllListeners();
            cancelButton.gameObject.SetActive(confirm != null);
            Place((RectTransform)applyButton.transform,
                confirm != null ? new Vector2(.52f,.05f) : new Vector2(.25f,.05f),
                confirm != null ? new Vector2(.94f,.23f) : new Vector2(.75f,.23f));
            applyButton.GetComponentInChildren<TMP_Text>(true).text = confirm != null ? confirmLabel : "閉じる";
            EdgeBackNavigation.Bind(cancelButton, overlay, 30).onClick.AddListener(() => overlay.gameObject.SetActive(false));
            // The apply button is only a dismiss action for a result (no confirmation).
            EdgeBackNavigation.Bind(applyButton, overlay, 0, () => confirm == null);
            applyButton.onClick.AddListener(() =>
            {
                overlay.gameObject.SetActive(false);
                confirm?.Invoke();
            });
            overlay.SetAsLastSibling();
            overlay.gameObject.SetActive(true);
        }

        internal static void Hide(Transform parent)
        {
            Transform root = SafeAreaLayout.ContentRoot(parent);
            var overlay = (root != null ? root : parent).Find(OverlayName);
            if (overlay != null) overlay.gameObject.SetActive(false);
        }

        private static RectTransform ImageRect(Transform parent, string name, Color color, Vector2 min, Vector2 max)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            Place(rect, min, max);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = true;
            return rect;
        }

        internal static void Place(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
