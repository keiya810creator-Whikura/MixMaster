using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>One reusable modal card. Content height is supplied by its owner;
    /// the card grows with the content until the visible viewport is full.</summary>
    [DisallowMultipleComponent]
    public sealed class InventoryBottomSheet : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private const float DimAlpha = .48f;
        private const float OpenSeconds = .22f;
        private const float CloseSeconds = .18f;

        public RectTransform Panel { get; private set; }
        public RectTransform Content { get; private set; }
        public ScrollRect Scroll { get; private set; }
        public TMP_Text Title { get; private set; }
        public bool IsOpen => requestedOpen && gameObject.activeSelf;

        private RectTransform root;
        private RectTransform header;
        private Image scrim;
        private Action onDismissed;
        private Func<bool> canDismiss;
        private Coroutine transition;
        private bool requestedOpen, closing, dragging, measuring, initialized;
        private float contentHeight, panelHeight;
        private float dragOrigin, dragStartTime, dragDistance;
        private int dragPointerId;
        private bool bodyDrag;

        public static InventoryBottomSheet Create(Transform parent, string name,
            Action onDismissed, Func<bool> canDismiss = null)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            var go = new GameObject(name, typeof(RectTransform));
            go.SetActive(false);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var sheet = go.AddComponent<InventoryBottomSheet>();
            sheet.onDismissed = onDismissed;
            sheet.canDismiss = canDismiss;
            sheet.Build();
            return sheet;
        }

        private void Build()
        {
            root = (RectTransform)transform;
            Stretch(root, 0f, 0f, 0f, 0f);

            RectTransform backdrop = Rect(root, "DimmedBackground", typeof(Image), typeof(Button));
            Stretch(backdrop, 0f, 0f, 0f, 0f);
            scrim = backdrop.GetComponent<Image>();
            scrim.color = new Color(0f, 0f, 0f, 0f);
            var backdropButton = backdrop.GetComponent<Button>();
            backdropButton.targetGraphic = scrim;
            backdropButton.transition = Selectable.Transition.None;
            backdropButton.onClick.AddListener(RequestClose);

            Panel = Rect(root, "SheetCard", typeof(Image));
            Panel.anchorMin = new Vector2(0f, 0f);
            Panel.anchorMax = new Vector2(1f, 0f);
            Panel.pivot = new Vector2(.5f, 0f);
            Panel.sizeDelta = new Vector2(-24f, 0f);
            Panel.anchoredPosition = Vector2.zero;
            Panel.GetComponent<Image>().color = new Color(.085f, .125f, .18f, 1f);

            header = Rect(Panel, "DragHeader", typeof(Image));
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = Vector2.one;
            header.pivot = new Vector2(.5f, 1f);
            header.sizeDelta = new Vector2(0f, InventorySheetGeometry.HeaderHeight);
            header.anchoredPosition = Vector2.zero;
            header.GetComponent<Image>().color = new Color(.14f, .20f, .28f, 1f);

            RectTransform grip = Rect(header, "DragHandle", typeof(Image));
            grip.anchorMin = grip.anchorMax = new Vector2(.5f, 1f);
            grip.pivot = new Vector2(.5f, 1f);
            grip.sizeDelta = new Vector2(104f, 8f);
            grip.anchoredPosition = new Vector2(0f, -10f);
            var gripImage = grip.GetComponent<Image>();
            gripImage.color = new Color(.68f, .76f, .84f, 1f);
            gripImage.raycastTarget = false;

            Title = Label(header, "Title", "", 36f);
            Stretch(Title.rectTransform, 22f, 18f, 148f, 26f);
            Title.alignment = TextAlignmentOptions.MidlineLeft;
            Title.overflowMode = TextOverflowModes.Ellipsis;

            RectTransform close = Rect(header, "Close", typeof(Image), typeof(Button));
            close.anchorMin = close.anchorMax = new Vector2(1f, .5f);
            close.pivot = new Vector2(1f, .5f);
            close.sizeDelta = new Vector2(118f, 64f);
            close.anchoredPosition = new Vector2(-14f, -8f);
            var closeImage = close.GetComponent<Image>();
            closeImage.color = new Color(.24f, .36f, .46f, 1f);
            var closeButton = close.GetComponent<Button>();
            closeButton.targetGraphic = closeImage;
            EdgeBackNavigation.Bind(closeButton, transform, 0, () => IsOpen && !closing && CanDismiss()).onClick.AddListener(RequestClose);
            TMP_Text closeLabel = Label(close, "Label", "閉じる", 30f);
            Stretch(closeLabel.rectTransform, 0f, 0f, 0f, 0f);
            closeLabel.alignment = TextAlignmentOptions.Center;

            RectTransform scrolling = Rect(Panel, "DetailsScroll", typeof(InventorySheetBodyScrollRect));
            Stretch(scrolling, 12f, InventorySheetGeometry.BottomPadding, 12f, InventorySheetGeometry.HeaderHeight);
            RectTransform viewport = Rect(scrolling, "Viewport", typeof(Image), typeof(RectMask2D));
            Stretch(viewport, 0f, 0f, 0f, 0f);
            viewport.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            Content = Rect(viewport, "Content");
            Content.anchorMin = new Vector2(0f, 1f);
            Content.anchorMax = Vector2.one;
            Content.pivot = new Vector2(.5f, 1f);
            Content.anchoredPosition = Vector2.zero;
            Content.sizeDelta = Vector2.zero;

            var body = scrolling.GetComponent<InventorySheetBodyScrollRect>();
            body.Sheet = this;
            Scroll = body;
            Scroll.viewport = viewport;
            Scroll.content = Content;
            Scroll.horizontal = false;
            Scroll.vertical = true;
            Scroll.inertia = true;
            Scroll.movementType = ScrollRect.MovementType.Clamped;
            Scroll.scrollSensitivity = 36f;
            initialized = true;
        }

        public void Show(float contentHeight, bool resetScroll = true)
        {
            bool alreadyOpen = IsOpen && gameObject.activeInHierarchy && !closing;
            StopTransition();
            closing = dragging = false;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            requestedOpen = true;
            transform.SetAsLastSibling();
            this.contentHeight = InventorySheetGeometry.SanitizeContent(contentHeight);
            Measure(resetScroll);
            if (alreadyOpen)
            {
                SetAppearance(0f, DimAlpha);
                return;
            }
            SetAppearance(-panelHeight, 0f);
            if (isActiveAndEnabled) StartTransition(0f, DimAlpha, OpenSeconds, null);
        }

        public void RefreshHeight(float contentHeight)
        {
            this.contentHeight = InventorySheetGeometry.SanitizeContent(contentHeight);
            if (!closing) Measure(false);
        }

        private void Measure(bool resetScroll)
        {
            if (!initialized || measuring) return;
            measuring = true;
            try
            {
                float previous = resetScroll ? 0f : Content.anchoredPosition.y;
                panelHeight = InventorySheetGeometry.PanelHeight(root.rect.height, contentHeight);
                Panel.sizeDelta = new Vector2(-24f, panelHeight);
                Content.sizeDelta = new Vector2(0f, contentHeight);
                if (resetScroll) Scroll.StopMovement();
                Content.anchoredPosition = new Vector2(0f,
                    InventorySheetGeometry.ScrollOffset(previous, contentHeight, panelHeight));
            }
            finally { measuring = false; }
        }

        private void OnEnable()
        {
            if (!initialized || !requestedOpen) return;
            Measure(false);
            SetAppearance(-panelHeight, 0f);
            StartTransition(0f, DimAlpha, OpenSeconds, null);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (initialized && requestedOpen && !closing) Measure(false);
        }

        private void OnDisable()
        {
            StopTransition();
            dragging = false;
        }

        public void RequestClose()
        {
            if (!IsOpen || closing || !CanDismiss()) return;
            closing = true;
            dragging = false;
            Scroll.StopMovement();
            if (!isActiveAndEnabled) { FinishClose(); return; }
            StartTransition(-panelHeight, 0f, CloseSeconds, FinishClose);
        }

        public void HideImmediate()
        {
            StopTransition();
            requestedOpen = closing = dragging = false;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private bool CanDismiss() => canDismiss == null || canDismiss();

        private void FinishClose()
        {
            HideImmediate();
            onDismissed?.Invoke();
        }

        // The header starts a card drag immediately. The body scroll owns the
        // gesture until its top edge, then transfers only unconsumed movement.
        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!IsOpen || closing || dragging || !CanDismiss() ||
                eventData.button != PointerEventData.InputButton.Left ||
                !RectTransformUtility.RectangleContainsScreenPoint(header, eventData.pressPosition, eventData.pressEventCamera) ||
                !TryPointerY(eventData, out float y))
                return;
            BeginSwipe(eventData.pointerId, y, false, 0f);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!dragging || bodyDrag || dragPointerId != eventData.pointerId ||
                !TryPointerY(eventData, out float y)) return;
            ApplySwipe(y);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (dragging && !bodyDrag && dragPointerId == eventData.pointerId)
                FinishSwipe();
        }

        internal bool TryPointerY(PointerEventData eventData, out float y)
        {
            y = 0f;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root,
                eventData.position, eventData.pressEventCamera, out Vector2 point)) return false;
            y = point.y;
            return true;
        }

        internal bool TryBeginBodySwipe(PointerEventData eventData, float excess)
        {
            if (!IsOpen || closing || dragging || !CanDismiss() || excess <= 0f ||
                !TryPointerY(eventData, out float y)) return false;
            BeginSwipe(eventData.pointerId, y, true, excess);
            return true;
        }

        // False returns ownership to ScrollRect on reversal at the resting position.
        internal bool MoveBodySwipe(PointerEventData eventData)
        {
            if (!dragging || !bodyDrag || dragPointerId != eventData.pointerId) return false;
            if (!TryPointerY(eventData, out float y)) return true;
            if (!CanDismiss() || y >= dragOrigin)
            {
                dragging = false;
                SetAppearance(0f, DimAlpha);
                return false;
            }
            ApplySwipe(y);
            return true;
        }

        internal void EndBodySwipe(PointerEventData eventData)
        {
            if (dragging && bodyDrag && dragPointerId == eventData.pointerId)
                FinishSwipe();
        }

        private void BeginSwipe(int pointerId, float y, bool fromBody, float initialDistance)
        {
            StopTransition();
            dragging = true;
            bodyDrag = fromBody;
            dragPointerId = pointerId;
            dragOrigin = y + initialDistance;
            dragStartTime = Time.unscaledTime;
            ApplySwipe(y);
        }

        private void ApplySwipe(float y)
        {
            dragDistance = Mathf.Clamp(dragOrigin - y, 0f, panelHeight);
            SetAppearance(-dragDistance, DimAlpha * (1f - dragDistance / Mathf.Max(1f, panelHeight)));
        }

        private void FinishSwipe()
        {
            dragging = false;
            float velocity = dragDistance / Mathf.Max(.016f, Time.unscaledTime - dragStartTime);
            if (CanDismiss() && InventorySheetGeometry.ShouldDismiss(dragDistance, velocity, panelHeight))
                RequestClose();
            else
                StartTransition(0f, DimAlpha, OpenSeconds, null);
        }

        private void StartTransition(float y, float alpha, float duration, Action finished)
        {
            StopTransition();
            if (!isActiveAndEnabled)
            {
                SetAppearance(y, alpha);
                finished?.Invoke();
                return;
            }
            transition = StartCoroutine(Animate(y, alpha, duration, finished));
        }

        private IEnumerator Animate(float y, float alpha, float duration, Action finished)
        {
            float fromY = Panel.anchoredPosition.y;
            float fromAlpha = scrim.color.a;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - (1f - t) * (1f - t) * (1f - t);
                SetAppearance(Mathf.Lerp(fromY, y, eased), Mathf.Lerp(fromAlpha, alpha, eased));
                yield return null;
            }
            SetAppearance(y, alpha);
            transition = null;
            finished?.Invoke();
        }

        private void StopTransition()
        {
            if (transition == null) return;
            StopCoroutine(transition);
            transition = null;
        }

        private void SetAppearance(float y, float alpha)
        {
            Panel.anchoredPosition = new Vector2(0f, y);
            scrim.color = new Color(0f, 0f, 0f, alpha);
        }

        private static RectTransform Rect(Transform parent, string name, params Type[] components)
        {
            var types = new Type[components.Length + 1];
            types[0] = typeof(RectTransform);
            Array.Copy(components, 0, types, 1, components.Length);
            var go = new GameObject(name, types);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static TMP_Text Label(Transform parent, string name, string value, float size)
        {
            var rect = Rect(parent, name, typeof(TextMeshProUGUI));
            TMP_Text text = rect.GetComponent<TextMeshProUGUI>();
            text.text = value;
            text.color = Color.white;
            text.raycastTarget = false;
            InventoryTextStyle.Fixed(text, size);
            return text;
        }

        private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }
    }
}
