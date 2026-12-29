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
            public readonly string Id, Name, Summary, Details, LearnLabel, EnhanceLabel, EnhanceTenLabel, EnhanceMaxLabel;
            public readonly bool Learned, Favorite, CanLearn, CanEnhance, Passive;
            public Entry(string id, string name, string summary, string details, string learnLabel, string enhanceLabel,
                string enhanceTenLabel, string enhanceMaxLabel, bool learned, bool favorite, bool canLearn, bool canEnhance, bool passive)
            {
                Id = id; Name = name; Summary = summary; Details = details; LearnLabel = learnLabel; EnhanceLabel = enhanceLabel;
                EnhanceTenLabel = enhanceTenLabel; EnhanceMaxLabel = enhanceMaxLabel;
                Learned = learned; Favorite = favorite; CanLearn = canLearn; CanEnhance = canEnhance; Passive = passive;
            }
        }

        private sealed class Row
        {
            public GameObject Root;
            public TMP_Text Name, Details, LearnLabel, EnhanceLabel, EnhanceTenLabel, EnhanceMaxLabel;
            public Button Learn, Favorite, Enhance, EnhanceTen, EnhanceMax;
            public TMP_Text FavoriteLabel;
            public HoldToUpgradeButton HoldOne, HoldTen;
            public string Id, OwnerId, FullDetails, DisplayName, Summary;
            public Button Select, CompactExpand;
            public TMP_Text CompactExpandLabel;
            public LayoutElement HeaderSize;
            public bool Learned;
            public Button Expand;
            public TMP_Text ExpandLabel;
            public bool Expanded;
            public void CancelHolds() { HoldOne?.CancelPendingPress(); HoldTen?.CancelPendingPress(); }
        }

        private readonly GameObject root;
        private readonly ScrollRect scroll;
        private readonly RectTransform content;
        private readonly Toggle learnedOnly, favoriteOnly, compact;
        private readonly CatalogueSegments categoryTabs;
        private readonly TMP_Text owner, notice, empty;
        private readonly TMP_FontAsset font;
        private readonly List<Row> rows = new List<Row>();
        private readonly Action<string, string> learn, toggleFavorite, select;
        private readonly Func<string, string, int, bool, bool> enhance;
        private readonly Action saveEnhancements;
        public bool IsOpen => root.activeSelf;
        public bool LearnedOnly => learnedOnly.isOn;
        public bool FavoriteOnly => favoriteOnly.isOn;
        public int Category => categoryTabs.Value;

        public SkillListPanel(RectTransform parent, TMP_FontAsset font, Action refilter, Action<string, string> learn,
            Action<string, string> toggleFavorite, Action<string, string> select, Func<string, string, int, bool, bool> enhance, Action saveEnhancements)
        {
            this.font = font;
            this.learn = learn;
            this.toggleFavorite = toggleFavorite;
            this.select = select;
            this.enhance = enhance;
            this.saveEnhancements = saveEnhancements;
            var shell = CreateImage(parent, "SkillList", new Color(.04f, .065f, .10f, 1f));
            root = shell.gameObject;
            InventoryUiFactory.Stretch(shell);
            root.SetActive(false);

            var title = Label(shell, "Title", "スキル一覧", 34);
            Place(title.rectTransform, new Vector2(0, 1), new Vector2(.70f, 1), 24, -75, 0, -16);
            var close = MakeButton(shell, "Close", "閉じる");
            Place((RectTransform)close.transform, new Vector2(.74f, 1), Vector2.one, 0, -75, -24, -16);
            EdgeBackNavigation.Bind(close, root.transform).onClick.AddListener(() => { GameAudio.Play(SoundCue.Back); Close(); });

            owner = Label(shell, "Owner", "", 23);
            Place(owner.rectTransform, new Vector2(0, 1), Vector2.one, 24, -128, -24, -82);
            owner.textWrappingMode = TextWrappingModes.NoWrap;
            owner.overflowMode = TextOverflowModes.Ellipsis;
            learnedOnly = MakeFilter(shell, "LearnedOnly", "習得済みのみ", font);
            favoriteOnly = MakeFilter(shell, "FavoriteOnly", "お気に入りのみ", font);
            compact = MakeFilter(shell, "Compact", "簡易表示", font);
            Place((RectTransform)learnedOnly.transform, new Vector2(0, 1), new Vector2(.36f, 1), 24, -184, -4, -132);
            Place((RectTransform)favoriteOnly.transform, new Vector2(.36f, 1), new Vector2(.72f, 1), 4, -184, -4, -132);
            Place((RectTransform)compact.transform, new Vector2(.72f, 1), Vector2.one, 4, -184, -24, -132);
            void Refilter(bool _)
            {
                GameAudio.Play(SoundCue.Confirm);
                SetNotice("");
                foreach (var row in rows) row.CancelHolds();
                refilter();
            }
            learnedOnly.onValueChanged.AddListener(Refilter);
            favoriteOnly.onValueChanged.AddListener(Refilter);
            compact.onValueChanged.AddListener(_ =>
            {
                foreach (var row in rows) { row.CancelHolds(); row.Expanded = false; }
                Refilter(true);
            });
            categoryTabs = new CatalogueSegments(shell, "SkillCategoryTabs", font,
                new[] { "すべて", "アクティブ", "パッシブ" }, () => Refilter(true));
            Place(categoryTabs.Rect, new Vector2(0, 1), Vector2.one, 24, -244, -24, -190);

            var holdHint = Label(shell, "HoldUpgradeHint", "☆：お気に入り登録・解除　＋1・＋10：長押しで連続レベルアップ", 22);
            holdHint.color = new Color(.75f, .88f, 1f, 1f);
            holdHint.enableAutoSizing = true;
            holdHint.fontSizeMin = 14;
            holdHint.fontSizeMax = 22;
            holdHint.alignment = TextAlignmentOptions.Center;
            Place(holdHint.rectTransform, new Vector2(0, 1), Vector2.one, 24, -290, -24, -250);

            var view = CreateImage(shell, "ScrollView", new Color(.025f, .045f, .072f, 1f));
            Place(view, Vector2.zero, Vector2.one, 24, 66, -24, -298);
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
            foreach (var row in rows) row.CancelHolds();
            scroll.StopMovement();
            root.SetActive(false);
        }

        public void SetNotice(string text) => notice.text = text;

        public void Render(string ownerId, string ownerText, IReadOnlyList<Entry> entries, bool resetScroll)
        {
            float offset = resetScroll ? 0 : Mathf.Max(0, content.anchoredPosition.y);
            owner.text = ownerText;
            int i = 0;
            foreach (var entry in entries)
            {
                if (!SkillFavorites.Matches(LearnedOnly, FavoriteOnly, entry.Learned, entry.Favorite) ||
                    !CatalogueCategoryRules.MatchesSkill(Category, entry.Passive)) continue;
                var row = i < rows.Count ? rows[i] : AddRow();
                if (row.OwnerId != ownerId || row.Id != entry.Id) { row.CancelHolds(); row.Expanded = false; }
                row.OwnerId = ownerId;
                row.Id = entry.Id;
                row.DisplayName = entry.Name;
                row.Summary = entry.Summary;
                row.Learned = entry.Learned;
                row.FavoriteLabel.text = entry.Favorite ? "★" : "☆";
                row.FavoriteLabel.color = entry.Favorite ? new Color(1f, .81f, .24f, 1f) : new Color(.82f, .87f, .94f, 1f);
                row.FullDetails = entry.Details;
                UpdateRowDetails(row);
                row.LearnLabel.text = entry.LearnLabel;
                row.EnhanceLabel.text = entry.EnhanceLabel;
                row.EnhanceTenLabel.text = entry.EnhanceTenLabel;
                row.EnhanceMaxLabel.text = entry.EnhanceMaxLabel;
                row.Learn.interactable = entry.CanLearn;
                row.Enhance.interactable = row.EnhanceTen.interactable = row.EnhanceMax.interactable = entry.CanEnhance;
                row.Root.SetActive(true);
                i++;
            }
            for (int n = i; n < rows.Count; n++)
            {
                rows[n].CancelHolds();
                rows[n].Root.SetActive(false);
            }

            empty.gameObject.SetActive(i == 0);
            empty.text = "条件に合うスキルはありません。\n絞り込みを解除すると再表示できます。";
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
            row.HeaderSize = header.gameObject.AddComponent<LayoutElement>();
            row.HeaderSize.preferredHeight = 140;
            row.Name = Label(header, "SkillName", "", 28);
            row.Name.textWrappingMode = TextWrappingModes.Normal;
            row.Name.enableAutoSizing = true;
            row.Name.fontSizeMin = 18;
            row.Name.fontSizeMax = 28;
            row.Name.overflowMode = TextOverflowModes.Ellipsis;
            Place(row.Name.rectTransform, new Vector2(.13f, .50f), new Vector2(.73f, 1), 5, 0, -8, 0);
            row.Favorite = MakeButton(header, "Favorite", "☆");
            Place((RectTransform)row.Favorite.transform, new Vector2(0, .5f), new Vector2(.13f, 1), 0, 3, -4, 0);
            row.FavoriteLabel = row.Favorite.GetComponentInChildren<TMP_Text>(true);
            row.FavoriteLabel.fontSizeMin = 22;
            row.FavoriteLabel.fontSizeMax = 36;
            row.FavoriteLabel.fontSize = 36;
            row.Favorite.onClick.AddListener(() =>
            {
                if (IsOpen && row.Root.activeInHierarchy) toggleFavorite(row.OwnerId, row.Id);
            });
            row.Learn = MakeButton(header, "Learn", "習得");
            Place((RectTransform)row.Learn.transform, new Vector2(.73f, .5f), Vector2.one, 0, 3, 0, 0);
            row.LearnLabel = row.Learn.GetComponentInChildren<TMP_Text>(true);
            row.Learn.onClick.AddListener(() => { if (IsOpen && row.Learn.interactable) learn(row.OwnerId, row.Id); });
            row.Select = MakeButton(header, "SelectSkillForSettings", "設定");
            row.Select.onClick.AddListener(() =>
            {
                if (IsOpen && row.Root.activeInHierarchy && row.Learned)
                    select?.Invoke(row.OwnerId, row.Id);
            });
            row.CompactExpand = MakeButton(header, "CompactDetails", "詳細");
            row.CompactExpandLabel = row.CompactExpand.GetComponentInChildren<TMP_Text>(true);
            row.CompactExpand.onClick.AddListener(() => ToggleDetails(row));
            // Three full-width segments directly below the Learn button/name.
            row.Enhance = MakeButton(header, "Enhance", "＋1");
            Place((RectTransform)row.Enhance.transform, new Vector2(0, 0), new Vector2(1f / 3f, .5f), 0, 0, -4, -3);
            row.EnhanceTen = MakeButton(header, "EnhanceTen", "＋10");
            Place((RectTransform)row.EnhanceTen.transform, new Vector2(1f / 3f, 0), new Vector2(2f / 3f, .5f), 4, 0, -4, -3);
            row.EnhanceMax = MakeButton(header, "EnhanceMax", "＋最大");
            Place((RectTransform)row.EnhanceMax.transform, new Vector2(2f / 3f, 0), new Vector2(1, .5f), 4, 0, 0, -3);
            row.EnhanceLabel = UpgradeLabel(row.Enhance);
            row.EnhanceTenLabel = UpgradeLabel(row.EnhanceTen);
            row.EnhanceMaxLabel = UpgradeLabel(row.EnhanceMax);
            row.HoldOne = HoldToUpgradeButton.Attach(row.Enhance,
                () => IsOpen && row.Enhance.interactable && enhance(row.OwnerId, row.Id, 1, false), saveEnhancements);
            row.HoldTen = HoldToUpgradeButton.Attach(row.EnhanceTen,
                () => IsOpen && row.EnhanceTen.interactable && enhance(row.OwnerId, row.Id, 10, false), saveEnhancements);
            // Avoid many complete list rebuilds in a single delayed frame.
            row.HoldOne.LimitPurchasesPerFrame(1);
            row.HoldTen.LimitPurchasesPerFrame(1);
            row.EnhanceMax.onClick.AddListener(() => { if (IsOpen && row.EnhanceMax.interactable) enhance(row.OwnerId, row.Id, int.MaxValue, true); });
            row.Details = Label(card, "SkillDetails", "", 34);
            InventoryTextStyle.Fixed(row.Details, 34);
            row.Details.richText = true;
            row.Details.alignment = TextAlignmentOptions.TopLeft;
            row.Details.textWrappingMode = TextWrappingModes.Normal;
            row.Details.overflowMode = TextOverflowModes.Overflow;
            row.Expand = MakeButton(card, "ExpandDetails", "▶ 詳細を表示");
            row.Expand.gameObject.AddComponent<LayoutElement>().preferredHeight = 60;
            row.ExpandLabel = row.Expand.GetComponentInChildren<TMP_Text>(true);
            InventoryTextStyle.Fixed(row.ExpandLabel, 30);
            row.Expand.onClick.AddListener(() => ToggleDetails(row));
            rows.Add(row);
            return row;
        }

        private void ToggleDetails(Row row)
        {
            if (!IsOpen || !row.Root.activeInHierarchy) return;
            row.CancelHolds();
            row.Expanded = !row.Expanded;
            UpdateRowDetails(row);
            LayoutRebuilder.MarkLayoutForRebuild(content);
        }

        private void UpdateRowDetails(Row row)
        {
            bool small = compact.isOn;
            bool ups = !small || row.Expanded;
            row.HeaderSize.preferredHeight = ups ? 140f : 70f;
            float bottom = ups ? .5f : 0f;
            row.Name.text = small ? row.DisplayName + "\n" + row.Summary : row.DisplayName;
            Place(row.Name.rectTransform, new Vector2(.13f, bottom), new Vector2(small ? .55f : .73f, 1), 5, 0, -8, 0);
            Place((RectTransform)row.Favorite.transform, new Vector2(0, bottom), new Vector2(.13f, 1), 0, 3, -4, 0);
            Place((RectTransform)row.Learn.transform, new Vector2(small ? .55f : .73f, bottom), new Vector2(small ? .72f : 1f, 1), 0, 3, small ? -3 : 0, 0);
            Place((RectTransform)row.Select.transform, new Vector2(.72f, bottom), new Vector2(.86f, 1), 3, 3, -3, 0);
            Place((RectTransform)row.CompactExpand.transform, new Vector2(.86f, bottom), Vector2.one, 3, 3, 0, 0);
            row.Select.gameObject.SetActive(small);
            row.Select.interactable = row.Learned;
            row.CompactExpand.gameObject.SetActive(small);
            row.CompactExpandLabel.text = row.Expanded ? "閉じる" : "詳細";
            row.Enhance.gameObject.SetActive(ups);
            row.EnhanceTen.gameObject.SetActive(ups);
            row.EnhanceMax.gameObject.SetActive(ups);
            string overviewText = SkillSectionText.Overview(row.FullDetails);
            bool hasDetails = overviewText.Length < (row.FullDetails?.Length ?? 0);
            row.Expand.gameObject.SetActive(!small && hasDetails);
            row.ExpandLabel.text = row.Expanded ? "▼ 詳細を閉じる" : "▶ 詳細を表示";
            row.Details.gameObject.SetActive(ups);
            if (ups) row.Details.text = row.Expanded ? row.FullDetails : overviewText;
        }

        private static TMP_Text UpgradeLabel(Button button)
        {
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.enableAutoSizing = true;
            label.fontSizeMin = 15;
            label.fontSizeMax = 23;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            return label;
        }

        internal static Toggle MakeFilter(RectTransform parent, string name, string caption, TMP_FontAsset font)
        {
            var field = CreateImage(parent, name, new Color(.12f, .20f, .29f, 1f));
            var checkFrame = CreateImage(field, "CheckFrame", new Color(.045f, .075f, .11f, 1f));
            var check = CreateImage(checkFrame, "CheckOn", new Color(.36f, .86f, .66f, 1f));
            Place(checkFrame, new Vector2(0, .5f), new Vector2(0, .5f), 10, -14, 38, 14);
            Place(check, Vector2.zero, Vector2.one, 5, 5, -5, -5);
            checkFrame.GetComponent<Image>().raycastTarget = false;
            check.GetComponent<Image>().raycastTarget = false;
            var label = InventoryUiFactory.Text(field, "Label", caption, Vector2.zero, Vector2.zero, 22);
            label.gameObject.layer = field.gameObject.layer;
            if (font != null) label.font = font;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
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
