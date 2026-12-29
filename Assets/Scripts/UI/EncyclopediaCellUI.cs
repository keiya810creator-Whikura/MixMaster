using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class EncyclopediaCellUI : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private Button button;
        [SerializeField] private Image icon;
        [SerializeField] private Image unknownOverlay;
        [SerializeField] private TMP_Text caption;
        private TMP_Text acquiredBadge;
        [SerializeField] private Sprite autoSellCoinSprite;
        private static Sprite defaultCoinSprite;
        private Image autoSellMark;
        private bool titlePortraitLayout;
        private Vector2 normalIconAnchorMin, normalIconAnchorMax, normalIconPivot, normalIconPosition, normalIconSize;
        private bool normalIconPreserveAspect;
        private Action<int> selected, longPressed;
        private int? holdPointer;
        private int holdIndex, suppressClickFrame = -1;
        private string boundId;
        private float holdDeadline;
        private bool holdTriggered;
        public int Index { get; private set; } = -1;
        public RectTransform Rect => (RectTransform)transform;
        internal TMP_FontAsset CaptionFont => caption != null ? caption.font : null;

        private void Awake() { if (button != null) button.onClick.AddListener(Select); }
        private void OnDestroy() { if (button != null) button.onClick.RemoveListener(Select); }
        private void Select()
        {
            if (button != null && button.interactable && !holdTriggered && suppressClickFrame != Time.frameCount)
                selected?.Invoke(Index);
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (longPressed == null || holdPointer.HasValue || Index < 0 ||
                data.button != PointerEventData.InputButton.Left || button == null || !button.IsInteractable()) return;
            holdPointer = data.pointerId;
            holdIndex = Index;
            holdTriggered = false;
            holdDeadline = Time.unscaledTime + .55f;
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (holdPointer != data.pointerId || data.button != PointerEventData.InputButton.Left) return;
            if (holdTriggered)
            {
                data.eligibleForClick = false;
                suppressClickFrame = Time.frameCount;
            }
            ClearHold();
        }

        public void OnPointerExit(PointerEventData data)
        {
            if (holdPointer == data.pointerId && !holdTriggered) ClearHold();
        }

        private void OnDisable() => ClearHold();
        private void OnApplicationFocus(bool focused) { if (!focused) ClearHold(); }
        private void ClearHold() { holdPointer = null; holdTriggered = false; }

        private void Update()
        {
            if (!holdPointer.HasValue || holdTriggered) return;
            if (longPressed == null || holdIndex != Index || button == null || !button.IsInteractable())
            { ClearHold(); return; }
            // ScrollRect sends PointerUp as soon as a drag begins.
            if (Time.unscaledTime < holdDeadline) return;
            holdTriggered = true;
            suppressClickFrame = Time.frameCount;
            longPressed.Invoke(holdIndex);
        }

        public void Bind(int index, Sprite sprite, string name, bool locked, Action<int> onSelected, bool acquired = false,
            Action<int> onLongPressed = null, bool autoSell = false, string id = null, bool titlePortrait = false)
        {
            // The grid reuses cells, including the same index after sorting.
            if (!holdTriggered && (Index != index || !string.Equals(boundId, id, StringComparison.Ordinal) || locked))
                ClearHold();
            Index = index;
            boundId = id;
            selected = onSelected;
            longPressed = locked ? null : onLongPressed;
            ApplyTitlePortraitLayout(titlePortrait);
            if (icon != null) { icon.sprite = sprite; icon.enabled = sprite != null; }
            if (caption != null) caption.text = locked ? "？？？" : name;
            if (unknownOverlay != null) unknownOverlay.gameObject.SetActive(locked);
            if (button != null) button.interactable = !locked;
            if (acquired && acquiredBadge == null)
            {
                acquiredBadge = InventoryUiFactory.Text(transform, "AcquiredBadge", "ゲット済み",
                    Vector2.zero, Vector2.zero, 18f);
                RectTransform rect = acquiredBadge.rectTransform;
                rect.anchorMin = new Vector2(.04f, .72f);
                rect.anchorMax = new Vector2(.96f, .94f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                acquiredBadge.alignment = TextAlignmentOptions.Center;
                acquiredBadge.color = new Color(1f, .89f, .45f);
                if (caption != null && caption.font != null) acquiredBadge.font = caption.font;
                var background = new GameObject("BadgeBackground", typeof(RectTransform), typeof(Image));
                background.transform.SetParent(transform, false);
                background.transform.SetSiblingIndex(rect.GetSiblingIndex());
                RectTransform backgroundRect = (RectTransform)background.transform;
                backgroundRect.anchorMin = rect.anchorMin;
                backgroundRect.anchorMax = rect.anchorMax;
                backgroundRect.offsetMin = backgroundRect.offsetMax = Vector2.zero;
                Image image = background.GetComponent<Image>();
                image.color = new Color(.13f, .23f, .17f, .96f);
                image.raycastTarget = false;
                // Keep the background and label on the same visibility switch.
                rect.SetParent(backgroundRect, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            if (acquiredBadge != null) acquiredBadge.transform.parent.gameObject.SetActive(acquired);
            SetAutoSellMark(!locked && autoSell);
        }

        // Only the material inventory requests this layout. Preserve the
        // ordinary encyclopedia cell's small caption and portrait anchors.
        internal void BindMaterial(int index, Sprite sprite, string nameAndCount, Action<int> onSelected, float iconSize, float fontSize)
        {
            Bind(index, sprite, nameAndCount, false, onSelected);
            if (icon != null)
            {
                var rect = icon.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
                rect.pivot = new Vector2(.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, -8f);
                rect.sizeDelta = new Vector2(iconSize, iconSize);
                icon.preserveAspect = true;
            }
            if (caption != null)
            {
                var rect = caption.rectTransform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(.5f, .5f);
                rect.offsetMin = new Vector2(6f, 8f);
                rect.offsetMax = new Vector2(-6f, -(iconSize + 16f));
                InventoryTextStyle.Fixed(caption, fontSize);
                caption.richText = false;
                caption.enableWordWrapping = true;
                caption.overflowMode = TextOverflowModes.Overflow;
                caption.alignment = TextAlignmentOptions.Top;
                caption.margin = Vector4.zero;
            }
        }

        private void ApplyTitlePortraitLayout(bool enabled)
        {
            if (icon == null || titlePortraitLayout == enabled) return;
            RectTransform rect = icon.rectTransform;
            if (enabled)
            {
                // Keep the portrait entirely above the 34px caption area.
                // The title grid uses 136x164 cells; this is about 103x102.
                normalIconAnchorMin = rect.anchorMin;
                normalIconAnchorMax = rect.anchorMax;
                normalIconPivot = rect.pivot;
                normalIconPosition = rect.anchoredPosition;
                normalIconSize = rect.sizeDelta;
                normalIconPreserveAspect = icon.preserveAspect;
                rect.anchorMin = new Vector2(.12f, .31f);
                rect.anchorMax = new Vector2(.88f, .94f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                icon.preserveAspect = true;
            }
            else
            {
                rect.anchorMin = normalIconAnchorMin;
                rect.anchorMax = normalIconAnchorMax;
                rect.pivot = normalIconPivot;
                rect.sizeDelta = normalIconSize;
                rect.anchoredPosition = normalIconPosition;
                icon.preserveAspect = normalIconPreserveAspect;
            }
            titlePortraitLayout = enabled;
        }

        private void SetAutoSellMark(bool show)
        {
            if (show && autoSellMark == null)
            {
                var go = new GameObject("AutoSellCoin", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(transform, false);
                go.layer = gameObject.layer;
                var rect = (RectTransform)go.transform;
                rect.anchorMin = new Vector2(.68f, .46f);
                rect.anchorMax = new Vector2(.97f, .70f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                autoSellMark = go.GetComponent<Image>();
                autoSellMark.sprite = autoSellCoinSprite != null ? autoSellCoinSprite : DefaultCoin();
                autoSellMark.preserveAspect = true;
                autoSellMark.raycastTarget = false;
            }
            if (autoSellMark != null) autoSellMark.gameObject.SetActive(show);
        }

        // Shared pixel-art gold coin; the inspector can supply a custom sprite.
        private static Sprite DefaultCoin()
        {
            if (defaultCoinSprite != null) return defaultCoinSprite;
            const int size = 24;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { name = "AutoSellCoin", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            string[] letter = { "01110", "10001", "10000", "10111", "10001", "10001", "01110" };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 11.5f, dy = y - 11.5f, r = dx * dx + dy * dy;
                    Color32 color = new Color32(0, 0, 0, 0);
                    if (r <= 132f)
                    {
                        color = r > 103f ? new Color32(102, 53, 12, 255)
                            : r > 68f ? new Color32(255, 225, 105, 255)
                            : new Color32(214, 144, 30, 255);
                        int lx = (x - 7) / 2, ly = (18 - y) / 2;
                        if (x >= 7 && x < 17 && y > 4 && y <= 18 && ly >= 0 && ly < 7 && lx >= 0 && lx < 5 &&
                            letter[ly][lx] == '1') color = new Color32(96, 47, 7, 255);
                    }
                    pixels[y * size + x] = color;
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            defaultCoinSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size);
            defaultCoinSprite.name = "AutoSellCoin";
            return defaultCoinSprite;
        }
    }
}
