using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>
    /// Shared confirmation overlay for bulk sales. It never sells anything
    /// on its own: the caller supplies the verified snapshot/action.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InventoryBulkSaleDialog : MonoBehaviour
    {
        [SerializeField] private TMP_Text message;
        private Action onConfirmed;
        private Action<bool> onConfirmedWithSkip;
        private Toggle skipToggle;
        private Action restoreLayout;
        [SerializeField] private Button confirmButton, cancelButton;
        private bool bound;
        private void Awake() => BindView();
        private void BindView()
        {
            if (bound || cancelButton == null) return;
            bound = true;
            EdgeBackNavigation.Bind(cancelButton, transform, 30).onClick.AddListener(Close);
            confirmButton.onClick.AddListener(Confirm);
        }

        public static InventoryBulkSaleDialog Ensure(Transform parent)
        {
            InventoryBulkSaleDialog dialog =
                parent.Find("BulkSaleConfirmation")?.GetComponent<InventoryBulkSaleDialog>() ??
                parent.GetComponentInChildren<InventoryBulkSaleDialog>(true);
            if (dialog != null) { dialog.BindView(); return dialog; }
            var prefab = Resources.Load<InventoryBulkSaleDialog>("UI/ScenePanels/BulkSaleConfirmation");
            if (prefab != null) return Instantiate(prefab, parent, false);

            GameObject backdrop = new GameObject(
                "BulkSaleConfirmation", typeof(RectTransform),
                typeof(Image), typeof(InventoryBulkSaleDialog));
            backdrop.transform.SetParent(parent, false);
            RectTransform overlay = backdrop.GetComponent<RectTransform>();
            InventoryUiFactory.Stretch(overlay);
            Image overlayBg = backdrop.GetComponent<Image>();
            overlayBg.color = new Color(0.01f, 0.02f, 0.04f, 0.97f);
            overlayBg.raycastTarget = true;

            GameObject card = new GameObject(
                "ConfirmBox", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(backdrop.transform, false);
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.07f, 0.30f);
            cardRect.anchorMax = new Vector2(0.93f, 0.72f);
            cardRect.offsetMin = Vector2.zero;
            cardRect.offsetMax = Vector2.zero;
            card.GetComponent<Image>().color =
                new Color(0.105f, 0.17f, 0.25f, 1f);

            InventoryBulkSaleDialog view =
                backdrop.GetComponent<InventoryBulkSaleDialog>();
            view.message = InventoryUiFactory.Text(
                card.transform, "Message", "",
                new Vector2(24f, -28f), new Vector2(800f, 230f), 30f);
            view.message.enableWordWrapping = true;

            Button cancel = InventoryUiFactory.Button(
                card.transform, "Cancel", "キャンセル",
                new Vector2(27f, -278f), new Vector2(315f, 72f));
            view.confirmButton = InventoryUiFactory.Button(
                card.transform, "Confirm", "まとめて売却",
                new Vector2(388f, -278f), new Vector2(315f, 72f));
            view.confirmButton.GetComponent<Image>().color =
                new Color(0.53f, 0.23f, 0.20f, 1f);
            view.cancelButton = cancel;
            view.BindView();
            backdrop.SetActive(false);
            return view;
        }

        public void Show(string messageText, Action action, string confirmLabel = "まとめて売却")
        {
            BindView();
            onConfirmedWithSkip = null;
            RestoreStandardLayout();
            onConfirmed = action;
            if (confirmButton != null)
                confirmButton.GetComponentInChildren<TMP_Text>(true).text = confirmLabel;
            if (message != null) message.text = messageText;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        // Only encyclopedia auto-sale registration uses this optional toggle.
        // Bulk sales keep their original confirmation and do not share this preference.
        public void ShowWithSkip(string messageText, Action<bool> action, string confirmLabel)
        {
            Show(messageText, null, confirmLabel);
            onConfirmedWithSkip = action;
            EnsureSkipToggle();
            if (skipToggle == null) return;
            skipToggle.SetIsOnWithoutNotify(false);
            skipToggle.gameObject.SetActive(true);
            if (message != null && cancelButton != null && confirmButton != null)
            {
                var m = message.rectTransform;
                var c = (RectTransform)cancelButton.transform;
                var b = (RectTransform)confirmButton.transform;
                var rm = CaptureLayout(m);
                var rc = CaptureLayout(c);
                var rb = CaptureLayout(b);
                restoreLayout = () => { rm(); rc(); rb(); };
                Place(m, .05f, .50f, .95f, .95f);
                Place(c, .05f, .07f, .48f, .27f);
                Place(b, .52f, .07f, .95f, .27f);
            }
        }

        private static Action CaptureLayout(RectTransform rect)
        {
            Vector2 min = rect.anchorMin, max = rect.anchorMax, pivot = rect.pivot;
            Vector2 position = rect.anchoredPosition, size = rect.sizeDelta;
            return () =>
            {
                rect.anchorMin = min; rect.anchorMax = max; rect.pivot = pivot;
                rect.anchoredPosition = position; rect.sizeDelta = size;
            };
        }

        private static void Place(RectTransform rect, float x0, float y0, float x1, float y1)
        {
            rect.anchorMin = new Vector2(x0, y0);
            rect.anchorMax = new Vector2(x1, y1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private void EnsureSkipToggle()
        {
            if (skipToggle != null || message == null) return;
            var row = new GameObject("SkipAutoSellConfirmation", typeof(RectTransform), typeof(Image), typeof(Toggle));
            row.transform.SetParent(message.transform.parent, false);
            Place((RectTransform)row.transform, .05f, .32f, .95f, .47f);
            var background = row.GetComponent<Image>();
            background.color = new Color(.18f, .26f, .36f, 1f);
            skipToggle = row.GetComponent<Toggle>();
            skipToggle.targetGraphic = background;
            var box = new GameObject("Box", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(row.transform, false);
            Place((RectTransform)box.transform, .025f, .15f, .11f, .85f);
            box.GetComponent<Image>().color = new Color(.08f, .12f, .19f, 1f);
            box.GetComponent<Image>().raycastTarget = false;
            var mark = new GameObject("Check", typeof(RectTransform), typeof(Image));
            mark.transform.SetParent(box.transform, false);
            Place((RectTransform)mark.transform, .18f, .18f, .82f, .82f);
            var check = mark.GetComponent<Image>();
            check.color = new Color(.35f, .85f, .55f, 1f);
            check.raycastTarget = false;
            skipToggle.graphic = check;
            var label = InventoryUiFactory.Text(row.transform, "Label", "次回から確認不要",
                Vector2.zero, Vector2.zero, 28f);
            label.font = message.font;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            Place(label.rectTransform, .15f, .05f, .98f, .95f);
            skipToggle.SetIsOnWithoutNotify(false);
            row.SetActive(false);
        }

        private void RestoreStandardLayout()
        {
            restoreLayout?.Invoke();
            restoreLayout = null;
            if (skipToggle != null)
            {
                skipToggle.SetIsOnWithoutNotify(false);
                skipToggle.gameObject.SetActive(false);
            }
        }

        private void Confirm()
        {
            Action callback = onConfirmed;
            Action<bool> skipCallback = onConfirmedWithSkip;
            bool skip = skipToggle != null && skipToggle.isOn;
            Close();
            if (skipCallback != null) skipCallback(skip);
            else callback?.Invoke();
        }

        private void OnDisable()
        {
            onConfirmed = null;
            onConfirmedWithSkip = null;
            RestoreStandardLayout();
        }

        public void Close()
        {
            onConfirmed = null;
            onConfirmedWithSkip = null;
            RestoreStandardLayout();
            gameObject.SetActive(false);
        }
    }
}
