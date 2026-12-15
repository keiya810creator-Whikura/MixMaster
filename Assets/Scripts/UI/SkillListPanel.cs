using System;
using System.Collections.Generic;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // Created lazily so existing SkillHUD prefabs and unpacked scene copies need no edits.
    internal sealed class SkillListPanel
    {
        internal readonly struct Entry
        {
            public readonly string Id, Name, Details, LearnLabel, EnhanceLabel;
            public readonly bool Learned, CanLearn, CanEnhance;
            public Entry(string id, string name, string details, string learnLabel, string enhanceLabel,
                bool learned, bool canLearn, bool canEnhance)
            {
                Id = id; Name = name; Details = details; LearnLabel = learnLabel; EnhanceLabel = enhanceLabel;
                Learned = learned; CanLearn = canLearn; CanEnhance = canEnhance;
            }
        }

        private sealed class Row
        {
            public GameObject Root;
            public TMP_Text Name, Details, LearnLabel, EnhanceLabel;
            public Button Learn, Enhance;
            public string Id;
        }

        private readonly GameObject root;
        private readonly ScrollRect scroll;
        private readonly RectTransform content;
        private readonly Toggle learnedOnly;
        private readonly TMP_Text owner, notice, empty;
        private readonly TMP_FontAsset font;
        private readonly List<Row> rows = new List<Row>();
        private readonly Action<string> learn, enhance;
        public bool IsOpen => root.activeSelf;
        public bool LearnedOnly => learnedOnly.isOn;

        public SkillListPanel(RectTransform parent, TMP_FontAsset font, Action refilter, Action<string> learn,
            Action<string> enhance)
        {
            this.font = font;
            this.learn = learn;
            this.enhance = enhance;
            var shell = CreateImage(parent, "SkillList", new Color(.04f, .065f, .10f, 1f));
            root = shell.gameObject;
            InventoryUiFactory.Stretch(shell);
            root.SetActive(false);

            var title = Label(shell, "Title", "スキル一覧", 34);
            Place(title.rectTransform, new Vector2(0, 1), new Vector2(.70f, 1), 24, -75, 0, -16);
            var close = MakeButton(shell, "Close", "閉じる");
            Place((RectTransform)close.transform, new Vector2(.74f, 1), Vector2.one, 0, -75, -24, -16);
            close.onClick.AddListener(() => { GameAudio.Play(SoundCue.Back); Close(); });

            owner = Label(shell, "Owner", "", 23);
            Place(owner.rectTransform, new Vector2(0, 1), new Vector2(.67f, 1), 24, -136, -8, -82);
            owner.textWrappingMode = TextWrappingModes.NoWrap;
            owner.overflowMode = TextOverflowModes.Ellipsis;
            learnedOnly = MakeFilter(shell);
            Place((RectTransform)learnedOnly.transform, new Vector2(.68f, 1), Vector2.one, 0, -136, -24, -82);
            learnedOnly.onValueChanged.AddListener(_ =>
            {
                GameAudio.Play(SoundCue.Confirm);
                SetNotice("");
                refilter();
            });

            var view = CreateImage(shell, "ScrollView", new Color(.025f, .045f, .072f, 1f));
            Place(view, Vector2.zero, Vector2.one, 24, 66, -24, -148);
            view.gameObject.AddComponent<RectMask2D>();
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 48f;

            content = Rect(view, "Content");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var group = Column(content, new RectOffset(10, 10, 10, 12), 10);
            group.childControlHeight = true;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            ScrollViewLayout.Prepare(scroll);

            empty = Label(view, "Empty", "", 24);
            Place(empty.rectTransform, new Vector2(0, 1), Vector2.one, 16, -70, -16, -14);
            notice = Label(shell, "Notice", "", 23);
            Place(notice.rectTransform, Vector2.zero, new Vector2(1, 0), 24, 8, -24, 60);
        }

        public void Open()
        {
            root.transform.SetAsLastSibling();
            root.SetActive(true);
            SetNotice("");
        }

        public void Close()
        {
            scroll.StopMovement();
            root.SetActive(false);
        }

        public void SetNotice(string text) => notice.text = text;

        public void Render(string ownerText, IReadOnlyList<Entry> entries, bool resetScroll)
        {
            float offset = resetScroll ? 0 : Mathf.Max(0, content.anchoredPosition.y);
            owner.text = ownerText;
            int i = 0;
            foreach (var entry in entries)
            {
                if (LearnedOnly && !entry.Learned) continue;
                var row = i < rows.Count ? rows[i] : AddRow();
                row.Id = entry.Id;
                row.Name.text = entry.Name;
                row.Details.text = entry.Details;
                row.LearnLabel.text = entry.LearnLabel;
                row.EnhanceLabel.text = entry.EnhanceLabel;
                row.Learn.interactable = entry.CanLearn;
                row.Enhance.interactable = entry.CanEnhance;
                row.Root.SetActive(true);
                i++;
            }
            for (int n = i; n < rows.Count; n++) rows[n].Root.SetActive(false);

            empty.gameObject.SetActive(i == 0);
            empty.text = LearnedOnly ? "習得済みのスキルはありません。" : "表示できるスキルはありません。";
            scroll.StopMovement();
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            float maxOffset = Mathf.Max(0, content.rect.height - scroll.viewport.rect.height);
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, maxOffset));
        }

        private Row AddRow()
        {
            var card = CreateImage(content, "SkillRow", new Color(.09f, .145f, .21f, 1f));
            card.GetComponent<Image>().raycastTarget = false;
            Column(card, new RectOffset(14, 14, 10, 12), 6);
            var row = new Row { Root = card.gameObject };
            var header = Rect(card, "Header");
            header.gameObject.AddComponent<LayoutElement>().preferredHeight = 106;
            row.Name = Label(header, "SkillName", "", 28);
            row.Name.textWrappingMode = TextWrappingModes.Normal;
            row.Name.enableAutoSizing = true;
            row.Name.fontSizeMin = 18;
            row.Name.fontSizeMax = 28;
            row.Name.overflowMode = TextOverflowModes.Ellipsis;
            Place(row.Name.rectTransform, new Vector2(0, .5f), new Vector2(.73f, 1), 0, 0, -8, 0);
            row.Learn = MakeButton(header, "Learn", "習得");
            Place((RectTransform)row.Learn.transform, new Vector2(.73f, .5f), Vector2.one, 0, 3, 0, 0);
            row.LearnLabel = row.Learn.GetComponentInChildren<TMP_Text>(true);
            row.Learn.onClick.AddListener(() => { if (IsOpen && row.Learn.interactable) learn(row.Id); });
            row.Enhance = MakeButton(header, "Enhance", "強化");
            Place((RectTransform)row.Enhance.transform, new Vector2(.73f, 0), new Vector2(1, .5f), 0, 0, 0, -3);
            row.EnhanceLabel = row.Enhance.GetComponentInChildren<TMP_Text>(true);
            row.Enhance.onClick.AddListener(() => { if (IsOpen && row.Enhance.interactable) enhance(row.Id); });
            row.Details = Label(card, "SkillDetails", "", 23);
            row.Details.richText = true;
            row.Details.alignment = TextAlignmentOptions.TopLeft;
            row.Details.textWrappingMode = TextWrappingModes.Normal;
            rows.Add(row);
            return row;
        }

        private Toggle MakeFilter(RectTransform parent)
        {
            var field = CreateImage(parent, "LearnedOnly", new Color(.12f, .20f, .29f, 1f));
            var checkFrame = CreateImage(field, "CheckFrame", new Color(.045f, .075f, .11f, 1f));
            var check = CreateImage(checkFrame, "CheckOn", new Color(.36f, .86f, .66f, 1f));
            Place(checkFrame, new Vector2(0, .5f), new Vector2(0, .5f), 10, -14, 38, 14);
            Place(check, Vector2.zero, Vector2.one, 5, 5, -5, -5);
            checkFrame.GetComponent<Image>().raycastTarget = false;
            check.GetComponent<Image>().raycastTarget = false;
            var label = Label(field, "Label", "習得済みのみ", 22);
            label.enableAutoSizing = true;
            Place(label.rectTransform, Vector2.zero, Vector2.one, 46, 0, -6, 0);
            var toggle = field.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = field.GetComponent<Image>();
            toggle.graphic = check.GetComponent<Image>();
            toggle.SetIsOnWithoutNotify(false);
            return toggle;
        }

        private TMP_Text Label(Transform parent, string name, string value, float size)
        {
            var label = InventoryUiFactory.Text(parent, name, value, Vector2.zero, Vector2.zero, size);
            label.gameObject.layer = parent.gameObject.layer;
            if (font != null) label.font = font;
            label.richText = false;
            label.enableAutoSizing = false;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            return label;
        }

        private Button MakeButton(Transform parent, string name, string value)
        {
            var button = InventoryUiFactory.Button(parent, name, value, Vector2.zero, Vector2.zero);
            button.gameObject.layer = parent.gameObject.layer;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.gameObject.layer = parent.gameObject.layer;
            if (font != null) label.font = font;
            return button;
        }

        private static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static RectTransform CreateImage(Transform parent, string name, Color color)
        {
            var rect = Rect(parent, name);
            rect.gameObject.AddComponent<Image>().color = color;
            return rect;
        }

        private static VerticalLayoutGroup Column(RectTransform rect, RectOffset padding, float spacing)
        {
            var group = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            group.padding = padding;
            group.spacing = spacing;
            group.childControlWidth = group.childForceExpandWidth = true;
            group.childControlHeight = true;
            group.childForceExpandHeight = false;
            return group;
        }

        private static void Place(RectTransform rect, Vector2 min, Vector2 max,
            float left, float bottom, float right, float top)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
        }
    }
}
