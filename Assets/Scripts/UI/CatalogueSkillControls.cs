using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // These controls share the same colors and fixed sizes on every screen. They are
    // created once, not on a skill or encyclopedia refresh.
    internal sealed class CatalogueSegments
    {
        private static readonly Color Selected = new Color(.16f, .47f, .62f, 1f);
        private static readonly Color Unselected = new Color(.11f, .20f, .28f, 1f);
        private readonly Button[] buttons;
        public RectTransform Rect { get; }
        public int Value { get; private set; }

        public CatalogueSegments(Transform parent, string name, TMP_FontAsset font, string[] labels,
            Action changed, float size = 28)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            Rect = (RectTransform)go.transform;
            buttons = new Button[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                var button = buttons[i] = InventoryUiFactory.Button(Rect, "Segment" + i, labels[i], Vector2.zero, Vector2.zero);
                button.gameObject.layer = go.layer;
                var rt = (RectTransform)button.transform;
                rt.anchorMin = new Vector2((float)i / labels.Length, 0);
                rt.anchorMax = new Vector2((float)(i + 1) / labels.Length, 1);
                rt.offsetMin = new Vector2(i == 0 ? 0 : 3, 0);
                rt.offsetMax = new Vector2(i == labels.Length - 1 ? 0 : -3, 0);
                var caption = button.GetComponentInChildren<TMP_Text>(true);
                if (font != null) caption.font = font;
                caption.gameObject.layer = go.layer;
                InventoryTextStyle.Fixed(caption, size);
                caption.textWrappingMode = TextWrappingModes.NoWrap;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() =>
                {
                    if (Value == index) return;
                    Value = index;
                    Refresh();
                    changed?.Invoke();
                });
            }
            Refresh();
        }

        public void SetValueWithoutNotify(int value)
        {
            Value = Mathf.Clamp(value, 0, buttons.Length - 1);
            Refresh();
        }

        private void Refresh()
        {
            for (int i = 0; i < buttons.Length; i++)
                buttons[i].targetGraphic.color = i == Value ? Selected : Unselected;
        }
    }

    internal static class CatalogueCategoryRules
    {
        public static bool MatchesSkill(int filter, bool passive) =>
            filter == 0 || filter == (passive ? 2 : 1);

        // Normal and upper variants share the low ID band; special, ultra special
        // and raid definitions use the three reserved higher bands. Unknown IDs
        // remain visible under All, never silently reclassified as a raid.
        public static int MonsterCategory(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return 0;
            if (id.StartsWith("MON_", StringComparison.OrdinalIgnoreCase)) id = id.Substring(4);
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number <= 0)
                return 0;
            if (number < 10000) return 1;
            if (number < 20000) return 2;
            if (number < 30000) return 3;
            return number < 40000 ? 4 : 0;
        }
    }

    // Only the structural headings emitted by SkillDetails are split. The original
    // formatted overview remains visible, and every extra line remains in a section.
    internal static class SkillSectionText
    {
        internal readonly struct Part
        {
            public readonly string Heading, Body;
            public Part(string heading, string body) { Heading = heading; Body = body; }
        }

        public static List<Part> Split(string value)
        {
            value = value ?? string.Empty;
            var parts = new List<Part>();
            const string marker = "\n\n<b>";
            int start = 0;
            string heading = string.Empty;
            int next = value.IndexOf(marker, StringComparison.Ordinal);
            while (next >= 0)
            {
                int headingStart = next + marker.Length;
                int closing = value.IndexOf("</b>", headingStart, StringComparison.Ordinal);
                if (closing < 0) break;
                string title = value.Substring(headingStart, closing - headingStart);
                int end = closing + 4;
                if (title.Length == 0 || title.IndexOf('\n') >= 0 || title.IndexOf('<') >= 0 ||
                    end < value.Length && value[end] != '\n')
                {
                    next = value.IndexOf(marker, headingStart, StringComparison.Ordinal);
                    continue;
                }

                parts.Add(new Part(heading, Body(value, start, next, heading.Length > 0)));
                heading = title;
                start = end;
                next = value.IndexOf(marker, start, StringComparison.Ordinal);
            }
            parts.Add(new Part(heading, Body(value, start, value.Length, heading.Length > 0)));
            return parts;
        }

        private static string Body(string value, int start, int end, bool section)
        {
            if (section && start < end && value[start] == '\n') start++;
            return value.Substring(start, end - start);
        }

        public static string Overview(string value)
        {
            int first = (value ?? string.Empty).IndexOf("\n\n<b>", StringComparison.Ordinal);
            return first < 0 ? value ?? string.Empty : value.Substring(0, first);
        }
    }

    // Reuses at most the section count of the selected skill. No per-frame scans
    // and no full-canvas rebuild in an accordion toggle.
    internal sealed class SkillDetailAccordion
    {
        private sealed class Section
        {
            public GameObject Root;
            public TMP_Text Title, Body;
            public bool Open;
            public string Key;
        }
        private readonly List<Section> sections = new List<Section>();
        private readonly TMP_Text overview;
        private readonly TMP_FontAsset font;
        private ScrollRect ownerScroll;
        private RectTransform originalContent;
        private TMP_Text originalLabel;
        public RectTransform Root { get; }

        public SkillDetailAccordion(Transform parent, TMP_FontAsset font)
        {
            this.font = font;
            var go = new GameObject("SkillDetailAccordion", typeof(RectTransform), typeof(VerticalLayoutGroup));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            Root = (RectTransform)go.transform;
            SetupColumn(go.GetComponent<VerticalLayoutGroup>(), 10, 8);
            overview = Text(Root, "Overview", 34);
        }

        public static SkillDetailAccordion Attach(ScrollRect scroll, TMP_Text original)
        {
            if (scroll == null || original == null || scroll.content == null) return null;
            RectTransform previous = scroll.content;
            bool replacesContent = previous == original.rectTransform;
            var accordion = new SkillDetailAccordion(replacesContent ? scroll.viewport : previous, original.font)
            { ownerScroll = scroll, originalContent = previous, originalLabel = original };
            if (replacesContent)
            {
                accordion.Root.anchorMin = new Vector2(0, 1);
                accordion.Root.anchorMax = Vector2.one;
                accordion.Root.pivot = new Vector2(.5f, 1);
                accordion.Root.anchoredPosition = Vector2.zero;
                accordion.Root.sizeDelta = Vector2.zero;
                accordion.Root.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                scroll.content = accordion.Root;
            }
            accordion.SetVisible(true);
            ScrollViewLayout.Prepare(scroll);
            return accordion;
        }

        public void SetVisible(bool visible)
        {
            if (originalLabel != null) originalLabel.gameObject.SetActive(!visible);
            Root.gameObject.SetActive(visible);
            if (ownerScroll != null && originalContent == originalLabel?.rectTransform)
                ownerScroll.content = visible ? Root : originalContent;
        }

        public void SetText(string value, bool reset)
        {
            var parts = SkillSectionText.Split(value);
            overview.text = parts[0].Body;
            overview.gameObject.SetActive(overview.text.Length > 0);
            int count = parts.Count - 1;
            for (int i = 0; i < count; i++)
            {
                var part = parts[i + 1];
                var section = i < sections.Count ? sections[i] : AddSection();
                // Keep current expansion through SP updates, but never carry an
                // unrelated skill's open flags to a new selected skill.
                if (reset || section.Key != part.Heading)
                    section.Open = part.Heading == "効果";
                section.Key = part.Heading;
                section.Body.text = part.Body;
                section.Root.SetActive(true);
                Update(section);
            }
            for (int i = count; i < sections.Count; i++)
            {
                sections[i].Key = null;
                sections[i].Root.SetActive(false);
            }
            LayoutRebuilder.MarkLayoutForRebuild(Root);
        }

        private Section AddSection()
        {
            var card = new GameObject("Section", typeof(RectTransform), typeof(VerticalLayoutGroup));
            card.layer = Root.gameObject.layer;
            card.transform.SetParent(Root, false);
            SetupColumn(card.GetComponent<VerticalLayoutGroup>(), 0, 4);
            var button = InventoryUiFactory.Button(card.transform, "Expand", "", Vector2.zero, Vector2.zero);
            button.gameObject.layer = card.layer;
            button.gameObject.AddComponent<LayoutElement>().preferredHeight = 60;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.gameObject.layer = card.layer;
            if (font != null) label.font = font;
            InventoryTextStyle.Fixed(label, 32);
            var section = new Section { Root = card, Title = label, Body = Text(card.transform, "Body", 34) };
            button.onClick.AddListener(() =>
            {
                section.Open = !section.Open;
                Update(section);
                LayoutRebuilder.MarkLayoutForRebuild(Root);
            });
            sections.Add(section);
            return section;
        }

        private void Update(Section section)
        {
            section.Title.text = (section.Open ? "▼  " : "▶  ") + section.Key;
            section.Body.gameObject.SetActive(section.Open);
        }

        private TMP_Text Text(Transform parent, string name, float size)
        {
            var label = InventoryUiFactory.Text(parent, name, string.Empty, Vector2.zero, Vector2.zero, size);
            label.gameObject.layer = parent.gameObject.layer;
            if (font != null) label.font = font;
            InventoryTextStyle.Fixed(label, size);
            label.richText = true;
            label.alignment = TextAlignmentOptions.TopLeft;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            label.margin = new Vector4(6, 4, 6, 4);
            return label;
        }

        private static void SetupColumn(VerticalLayoutGroup column, int inset, float spacing)
        {
            column.padding = new RectOffset(inset, inset, inset, inset);
            column.spacing = spacing;
            column.childControlWidth = column.childForceExpandWidth = true;
            column.childControlHeight = true;
            column.childForceExpandHeight = false;
        }
    }
}
