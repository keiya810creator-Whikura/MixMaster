using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>
    /// Compact facility card with an always-visible summary and a real, inactive
    /// details subtree when collapsed. Layout groups measure wrapped fixed-size
    /// text rather than scaling text down or reserving space for hidden controls.
    /// </summary>
    internal sealed class FacilityAccordionCard
    {
        private static readonly Color Background = new Color(.16f, .23f, .30f);
        private static readonly Color HeaderColor = new Color(.20f, .32f, .40f);
        private static readonly Color SummaryColor = new Color(.81f, .88f, .93f);
        private readonly TMP_Text arrow;
        private readonly Image icon;
        private readonly Transform[] originalChildren;
        private Action openDetails;

        public RectTransform Root { get; }
        public RectTransform Body { get; }
        public TMP_Text Title { get; }
        public TMP_Text Summary { get; }
        public bool Expanded => Body.gameObject.activeSelf;
        public event Action<bool> ExpansionChanged;

        public FacilityAccordionCard(RectTransform root, TMP_Text fontTemplate = null,
            bool showIcon = false)
        {
            Root = root;
            // Existing authored card controls can be moved into the new layout.
            // Hide only the old containers which are still direct children afterwards.
            var old = new List<Transform>();
            foreach (Transform child in root) old.Add(child);
            originalChildren = old.ToArray();

            var background = root.GetComponent<Image>();
            if (background == null)
            {
                background = root.gameObject.AddComponent<Image>();
                background.color = Background;
            }

            Stack(root, 8, 8f);
            var oldElement = root.GetComponent<LayoutElement>();
            if (oldElement != null)
            {
                oldElement.minHeight = oldElement.preferredHeight = -1f;
                oldElement.flexibleHeight = 0f;
            }

            RectTransform header = Rect(root, "FoldoutHeader");
            var headerImage = header.gameObject.AddComponent<Image>();
            headerImage.color = HeaderColor;
            var button = header.gameObject.AddComponent<Button>();
            button.targetGraphic = headerImage;
            var line = header.gameObject.AddComponent<HorizontalLayoutGroup>();
            line.padding = new RectOffset(12, 12, 12, 12);
            line.spacing = 12;
            line.childAlignment = TextAnchor.MiddleLeft;
            line.childControlWidth = line.childControlHeight = true;
            line.childForceExpandWidth = false;
            line.childForceExpandHeight = false;

            if (showIcon)
            {
                RectTransform image = Rect(header, "Icon");
                var imageLayout = Element(image);
                imageLayout.minWidth = imageLayout.preferredWidth = 84f;
                imageLayout.minHeight = imageLayout.preferredHeight = 84f;
                icon = image.gameObject.AddComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }

            RectTransform column = Rect(header, "SummaryColumn");
            Stack(column, 0, 4f);
            Element(column).flexibleWidth = 1f;
            Title = Text(column, "Title", "", 36f, fontTemplate);
            Summary = Text(column, "Summary", "", 32f, fontTemplate);
            Summary.color = SummaryColor;
            arrow = Text(header, "Disclosure", "", 32f, fontTemplate);
            arrow.alignment = TextAlignmentOptions.Center;
            Element(arrow.rectTransform).minWidth = Element(arrow.rectTransform).preferredWidth = 52f;
            Element(arrow.rectTransform).minHeight = 64f;

            Body = Rect(root, "FoldoutBody");
            Stack(Body, 10, 8f);
            button.onClick.AddListener(() =>
            {
                if (openDetails != null) openDetails();
                else SetExpanded(!Expanded);
            });
            SetExpanded(false);
        }

        // Only upgrade screens opt in; delivery and other accordions retain
        // their inline expansion behavior.
        public void UseSheet(FacilityUpgradeSheet sheet, Func<string> title = null)
        {
            SetExpanded(false);
            arrow.text = "＞";
            openDetails = () => sheet.Open(this, title != null ? title() : Title.text);
        }

        public void SetIcon(Sprite value)
        {
            if (icon == null) return;
            icon.sprite = value;
            icon.enabled = value != null;
        }

        public void HideUnusedOriginals()
        {
            foreach (Transform child in originalChildren)
                if (child != null && child.parent == Root)
                    child.gameObject.SetActive(false);
        }

        public void SetExpanded(bool value)
        {
            bool changed = Expanded != value;
            Body.gameObject.SetActive(value);
            arrow.text = openDetails != null ? "＞" : value ? "▲" : "▼";
            LayoutRebuilder.MarkLayoutForRebuild(Root);
            if (changed) ExpansionChanged?.Invoke(value);
        }

        public static RectTransform Rect(Transform parent, string name)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        public static LayoutElement Element(RectTransform rect)
        {
            var element = rect.GetComponent<LayoutElement>();
            return element != null ? element : rect.gameObject.AddComponent<LayoutElement>();
        }

        public static void Stack(RectTransform parent, int padding, float spacing, bool fit = false)
        {
            var layout = parent.GetComponent<VerticalLayoutGroup>();
            if (layout == null) layout = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            if (fit)
            {
                parent.anchorMin = new Vector2(0f, 1f);
                parent.anchorMax = Vector2.one;
                parent.pivot = new Vector2(.5f, 1f);
                parent.offsetMin = new Vector2(0f, parent.offsetMin.y);
                parent.offsetMax = new Vector2(0f, 0f);
                var fitter = parent.GetComponent<ContentSizeFitter>();
                if (fitter == null) fitter = parent.gameObject.AddComponent<ContentSizeFitter>();
                fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
        }

        public static RectTransform Line(Transform parent, string name, float height = 0f)
        {
            RectTransform rect = Rect(parent, name);
            var group = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            group.spacing = 8f;
            group.childAlignment = TextAnchor.MiddleLeft;
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = false;
            if (height > 0f) Element(rect).minHeight = Element(rect).preferredHeight = height;
            return rect;
        }

        public static TMP_Text Text(Transform parent, string name, string value, float size,
            TMP_Text fontTemplate = null)
        {
            var label = Rect(parent, name).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = fontTemplate != null ? fontTemplate.font : TMP_Settings.defaultFontAsset;
            label.text = value;
            label.color = Color.white;
            label.raycastTarget = false;
            label.richText = false;
            MoveText(parent, label, size);
            return label;
        }

        public static void MoveText(Transform parent, TMP_Text label, float size)
        {
            if (label == null) return;
            label.rectTransform.SetParent(parent, false);
            InventoryTextStyle.Fixed(label, size);
            label.enableWordWrapping = true;
            label.overflowMode = TextOverflowModes.Overflow;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.margin = Vector4.zero;
            label.raycastTarget = false;
            Element(label.rectTransform).minHeight = size + 12f;
        }

        public static void MoveButton(Transform parent, Button button, float height,
            float size = 32f, string caption = null)
        {
            if (button == null) return;
            var rect = (RectTransform)button.transform;
            rect.SetParent(parent, false);
            var element = Element(rect);
            element.minHeight = element.preferredHeight = height;
            element.flexibleWidth = 1f;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label == null) return;
            if (caption != null) label.text = caption;
            InventoryTextStyle.Fixed(label, size);
            label.enableWordWrapping = true;
            label.overflowMode = TextOverflowModes.Overflow;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.margin = Vector4.zero;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(8f, 4f);
            label.rectTransform.offsetMax = new Vector2(-8f, -4f);
        }

        public static void MoveImage(Transform parent, Image image, float size)
        {
            if (image == null) return;
            image.rectTransform.SetParent(parent, false);
            image.preserveAspect = true;
            image.raycastTarget = false;
            var element = Element(image.rectTransform);
            element.minWidth = element.preferredWidth = size;
            element.minHeight = element.preferredHeight = size;
            element.flexibleWidth = 0f;
        }
    }

    /// <summary>
    /// One modal per facility. Move only the selected card's existing body
    /// into the sheet; never clone its controls or bind a second purchase.
    /// </summary>
    internal sealed class FacilityUpgradeSheet
    {
        private readonly Transform host;
        private readonly string name;
        private InventoryBottomSheet sheet;
        private FacilityAccordionCard selected;
        private bool dirty;
        private float measuredWidth = -1f;

        public FacilityUpgradeSheet(Transform owner, string name)
        {
            host = SafeAreaLayout.ContentRoot(owner);
            this.name = name;
        }

        public void Open(FacilityAccordionCard card, string title)
        {
            if (host == null || !host.gameObject.activeInHierarchy ||
                card == null || card.Root == null || card.Body == null ||
                !card.Root.gameObject.activeInHierarchy) return;
            if (selected == card && sheet != null && sheet.IsOpen) return;
            Hide();
            if (sheet == null)
                sheet = InventoryBottomSheet.Create(host, name, Restore);
            selected = card;
            // Keep the compact list and its scroll position untouched.
            RectTransform body = card.Body;
            body.SetParent(sheet.Content, false);
            body.anchorMin = new Vector2(0f, 1f);
            body.anchorMax = Vector2.one;
            body.pivot = new Vector2(.5f, 1f);
            body.anchoredPosition = Vector2.zero;
            body.sizeDelta = new Vector2(0f, 0f);
            sheet.Title.font = card.Title.font;
            sheet.Title.text = title;
            body.gameObject.SetActive(true);
            sheet.gameObject.SetActive(true);
            sheet.Show(Measure(), true);
            LayoutRebuilder.MarkLayoutForRebuild(card.Root);
        }

        public void Invalidate(FacilityAccordionCard card = null)
        {
            if (selected != null && (card == null || selected == card))
                dirty = true;
        }

        public void Tick()
        {
            if (selected == null || sheet == null || !sheet.IsOpen) return;
            if (selected.Body == null || selected.Root == null)
            {
                Hide();
                return;
            }
            // Cost/level labels can wrap differently after a purchase or
            // resize. Coalesce all updates into a single measured pass.
            if (dirty || !Mathf.Approximately(measuredWidth, selected.Body.rect.width))
                sheet.RefreshHeight(Measure());
        }

        private float Measure()
        {
            RectTransform body = selected.Body;
            LayoutRebuilder.ForceRebuildLayoutImmediate(body);
            float height = Mathf.Max(1f, LayoutUtility.GetPreferredHeight(body));
            body.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            measuredWidth = body.rect.width;
            dirty = false;
            return height;
        }

        public void Hide()
        {
            if (sheet != null) sheet.HideImmediate();
            Restore();
        }

        private void Restore()
        {
            // Clear ownership before deactivating the held upgrade button:
            // its OnDisable can flush a save and synchronously refresh UI.
            FacilityAccordionCard card = selected;
            selected = null;
            dirty = false;
            measuredWidth = -1f;
            if (card == null || card.Body == null) return;
            card.Body.gameObject.SetActive(false);
            if (card.Root == null)
            {
                UnityEngine.Object.Destroy(card.Body.gameObject);
                return;
            }
            card.Body.SetParent(card.Root, false);
            card.SetExpanded(false);
        }
    }
}
