using System.Collections.Generic;
using System.Globalization;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class RegionDeliveryPanelUI : MonoBehaviour
    {
        private static readonly Color CardColor = new Color(.08f, .13f, .18f);
        private static readonly Color RowColor = new Color(.16f, .23f, .30f);
        private static readonly Color ButtonColor = new Color(.21f, .34f, .43f);
        private static readonly Color AccentColor = new Color(.61f, .87f, .72f);
        private static readonly Color MutedColor = new Color(.76f, .83f, .90f);

        private readonly RegionDeliveryDraft draft = new RegionDeliveryDraft();
        private readonly List<(int id, TMP_Text label)> regionProgress = new List<(int id, TMP_Text label)>();
        private MapBuildingUIRouter router;
        private RegionDeliveryManager deliveries;
        private MaterialInventoryManager inventory;
        private RectTransform regionsContent, materialsContent;
        private ScrollRect scroll;
        private TMP_Text heading, progress, status;
        private Button back, submit;
        private int region;
        private float listPosition;

        internal static RegionDeliveryPanelUI Create(Transform parent)
        {
            var root = new GameObject("RegionDeliveryPanel", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var rect = (RectTransform)root.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 180;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            root.SetActive(false);
            var panel = root.AddComponent<RegionDeliveryPanelUI>();
            panel.Build();
            return panel;
        }

        internal void Prepare(MapBuildingUIRouter owner)
        {
            router = owner;
            deliveries = RegionDeliveryManager.Instance;
            inventory = deliveries != null ? deliveries.GetComponent<MaterialInventoryManager>() : null;
            listPosition = 1f;
            ShowRegions();
        }

        private void OnEnable() => SetScrollPosition(listPosition);

        private void OnDisable() => draft.Clear();

        private void ShowRegions()
        {
            region = 0;
            draft.Clear();
            SwitchContent(regionsContent);
            heading.text = "納品屋";
            progress.text = "地域の素材を累計1,000万個納品すると、永久強化を獲得します。";
            status.text = string.Empty;
            back.gameObject.SetActive(false);
            submit.gameObject.SetActive(false);

            if (deliveries == null || inventory == null)
                status.text = "納品データを読み込めません。";
            else
            {
                if (regionProgress.Count == 0)
                    for (int id = 1; id <= RegionDeliveryRules.RegionCount; id++)
                    {
                        MapSO map = RegionDeliveryManager.GetRegion(id);
                        if (map != null) AddRegionRow(id, map);
                    }
                foreach (var entry in regionProgress)
                {
                    long delivered = deliveries.GetDelivered(entry.id);
                    bool unlocked = delivered >= RegionDeliveryRules.Target;
                    entry.label.text = unlocked ? "永久強化 獲得済み" : $"{delivered:N0} / {RegionDeliveryRules.Target:N0}";
                    entry.label.color = unlocked ? AccentColor : MutedColor;
                }
                if (regionProgress.Count == 0) status.text = "納品できる地域がありません。";
            }

            SetScrollPosition(listPosition);
        }

        private void AddRegionRow(int id, MapSO map)
        {
            RectTransform row = Row(regionsContent, "Region_" + id, 134f);
            Button button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = row.GetComponent<Image>();
            AddIcon(row, map.thumbnail);

            Label(Place(row, "MapName", 0f, .65f, 1f, .96f, 128f, -16f),
                MapSO.FormatNumberedName(map.mapId, map.displayName), 38f, TextAlignmentOptions.MidlineLeft);
            Label(Place(row, "Effect", 0f, .28f, 1f, .65f, 128f, -16f),
                RegionDeliveryRules.Describe(id), 32f, TextAlignmentOptions.MidlineLeft);
            var label = Label(Place(row, "Progress", 0f, .03f, 1f, .29f, 128f, -16f),
                "", 27f, TextAlignmentOptions.MidlineLeft);
            regionProgress.Add((id, label));

            button.onClick.AddListener(() =>
            {
                listPosition = scroll.verticalNormalizedPosition;
                ShowMaterials(id, map);
            });
        }

        private void ShowMaterials(int id, MapSO map)
        {
            region = id;
            ClearMaterialRows();
            SwitchContent(materialsContent);
            heading.text = MapSO.FormatNumberedName(map.mapId, map.displayName);
            progress.text = RegionDeliveryRules.Describe(id) + "\n" + FormatProgress();
            back.gameObject.SetActive(true);
            submit.gameObject.SetActive(true);
            var materials = RegionDeliveryManager.GetEligibleMaterials(map);
            foreach (MaterialSO material in materials)
                AddMaterialRow(material);
            RefreshSelection();
            if (materials.Count == 0)
                status.text = "この地域の納品素材が未設定です。";

            SetScrollPosition(1f);
        }

        private void AddMaterialRow(MaterialSO material)
        {
            string id = material.materialId;
            RectTransform row = Row(materialsContent, "Material_" + id, 164f);
            AddIcon(row, material.icon);
            Label(Place(row, "Name", 0f, .65f, 1f, .96f, 128f, -16f),
                string.IsNullOrWhiteSpace(material.displayName) ? id : material.displayName,
                37f, TextAlignmentOptions.MidlineLeft);
            long owned = inventory.GetAmount(id);
            Label(Place(row, "Owned", 0f, .44f, 1f, .65f, 128f, -16f),
                $"所持 {owned:N0}個", 26f, TextAlignmentOptions.MidlineLeft).color = MutedColor;

            RectTransform controls = Place(row, "Controls", 0f, .05f, 1f, .42f, 128f, -16f);
            TMP_InputField input = QuantityInput(Place(controls, "Amount", 0f, 0f, .31f, 1f));
            Button all = ActionButton(Place(controls, "All", .33f, 0f, .64f, 1f), "全投入");
            Button clear = ActionButton(Place(controls, "Clear", .66f, 0f, 1f, 1f), "投入解除");
            bool usable = owned > 0L && Remaining > 0L;
            input.interactable = all.interactable = clear.interactable = usable;

            void UpdateInput() => input.SetTextWithoutNotify(draft.Get(id).ToString(CultureInfo.InvariantCulture));
            input.onValueChanged.AddListener(text =>
            {
                long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long amount);
                SetSelection(id, amount);
            });
            input.onEndEdit.AddListener(_ => UpdateInput());
            all.onClick.AddListener(() => { SetSelection(id, inventory.GetAmount(id)); UpdateInput(); });
            clear.onClick.AddListener(() => { SetSelection(id, 0L); UpdateInput(); });
        }

        private long Remaining => RegionDeliveryRules.Target - deliveries.GetDelivered(region);

        private string FormatProgress() =>
            $"累計 {deliveries.GetDelivered(region):N0} / {RegionDeliveryRules.Target:N0}個";

        private void SetSelection(string id, long requested)
        {
            if (region <= 0) return;
            draft.Set(id, requested, inventory.GetAmount(id), Remaining);
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            submit.interactable = draft.Total > 0L && Remaining > 0L;
            status.text = Remaining == 0L ? "永久強化 獲得済み" :
                $"投入予定 {draft.Total:N0}個 ／ 納品後の残り {Remaining - draft.Total:N0}個";
        }

        private void Submit()
        {
            int id = region;
            if (id == 0 || draft.Total == 0L) return;
            if (!deliveries.TrySubmit(id, draft.Amounts, out string error))
            {
                status.text = error;
                GameAudio.Play(SoundCue.Error);
                return;
            }

            bool unlocked = deliveries.GetDelivered(id) == RegionDeliveryRules.Target;
            ShowMaterials(id, RegionDeliveryManager.GetRegion(id));
            GameAudio.Play(unlocked ? SoundCue.Clear : SoundCue.Material);
            if (unlocked) status.text = "永久強化を獲得しました。";
        }

        private void SwitchContent(RectTransform target)
        {
            scroll.StopMovement();
            regionsContent.gameObject.SetActive(target == regionsContent);
            materialsContent.gameObject.SetActive(target == materialsContent);
            scroll.content = target;
        }

        private void ClearMaterialRows()
        {
            draft.Clear();
            for (int i = materialsContent.childCount - 1; i >= 0; i--)
            {
                Transform child = materialsContent.GetChild(i);
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }
        }

        private void SetScrollPosition(float position)
        {
            if (!isActiveAndEnabled) return;
            scroll.StopMovement();
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = Mathf.Clamp01(position);
        }

        private void Build()
        {
            RectTransform backdrop = Place(transform, "Backdrop", 0f, 0f, 1f, 1f);
            backdrop.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, .68f);
            RectTransform safe = Place(backdrop, "SafeArea", 0f, 0f, 1f, 1f);
            safe.gameObject.AddComponent<SafeAreaLayout>();
            RectTransform card = Place(safe, "Card", .035f, .075f, .965f, .925f);
            card.gameObject.AddComponent<Image>().color = CardColor;

            heading = Label(Place(card, "Heading", .03f, .93f, .78f, .99f),
                "", 52f, TextAlignmentOptions.MidlineLeft);
            var close = ActionButton(Place(card, "Close", .81f, .939f, .97f, .985f), "閉じる");
            close.onClick.AddListener(() => router?.CloseAll());
            progress = Label(Place(card, "Progress", .03f, .843f, .97f, .927f),
                "", 35f, TextAlignmentOptions.MidlineLeft);
            progress.color = MutedColor;

            RectTransform viewport = Place(card, "Viewport", .025f, .134f, .975f, .838f);
            viewport.gameObject.AddComponent<Image>().color = new Color(.047f, .074f, .104f);
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 38f;

            regionsContent = CreateContent(viewport, "Regions");
            materialsContent = CreateContent(viewport, "Materials");
            materialsContent.gameObject.SetActive(false);
            scroll.content = regionsContent;
            ScrollViewLayout.Prepare(scroll);

            status = Label(Place(card, "Status", .035f, .082f, .965f, .129f), "", 31f);
            status.color = AccentColor;
            back = ActionButton(Place(card, "Back", .035f, .025f, .33f, .076f), "地域一覧");
            back.onClick.AddListener(ShowRegions);
            submit = ActionButton(Place(card, "Submit", .58f, .025f, .965f, .076f), "納品する");
            submit.onClick.AddListener(Submit);
        }

        private static RectTransform CreateContent(RectTransform viewport, string name)
        {
            var content = Place(viewport, name, 0f, 1f, 1f, 1f);
            content.pivot = new Vector2(.5f, 1f);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 12, 12);
            layout.spacing = 12f;
            layout.childControlWidth = layout.childControlHeight = layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return content;
        }

        private static RectTransform Row(RectTransform parent, string name, float height)
        {
            var row = Place(parent, name, 0f, 0f, 1f, 1f);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            row.gameObject.AddComponent<Image>().color = RowColor;
            return row;
        }

        private static void AddIcon(RectTransform row, Sprite sprite)
        {
            var icon = Place(row, "Icon", 0f, .5f, 0f, .5f);
            icon.offsetMin = new Vector2(12f, -49f);
            icon.offsetMax = new Vector2(110f, 49f);
            var image = icon.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.enabled = sprite != null;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        private static RectTransform Place(Transform parent, string name, float left, float bottom,
            float right, float top, float insetLeft = 0f, float insetRight = 0f)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(left, bottom);
            rect.anchorMax = new Vector2(right, top);
            rect.offsetMin = new Vector2(insetLeft, 0f);
            rect.offsetMax = new Vector2(insetRight, 0f);
            return rect;
        }

        private static TMP_Text Label(RectTransform rect, string value, float size,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = TMP_Settings.defaultFontAsset;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = size * .65f;
            label.enableAutoSizing = true;
            label.alignment = alignment;
            label.color = Color.white;
            label.raycastTarget = false;
            label.richText = false;
            label.text = value;
            return label;
        }

        private static Button ActionButton(RectTransform rect, string caption)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = ButtonColor;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            Label(Place(rect, "Label", .03f, 0f, .97f, 1f), caption, 33f);
            return button;
        }

        private static TMP_InputField QuantityInput(RectTransform rect)
        {
            var background = rect.gameObject.AddComponent<Image>();
            background.color = CardColor;
            RectTransform view = Place(rect, "TextArea", .07f, 0f, .93f, 1f);
            view.gameObject.AddComponent<RectMask2D>();
            var label = Label(Place(view, "Text", 0f, 0f, 1f, 1f), "0", 31f,
                TextAlignmentOptions.MidlineRight);
            label.enableAutoSizing = false;
            var input = rect.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = background;
            input.textViewport = view;
            input.textComponent = label;
            input.contentType = TMP_InputField.ContentType.IntegerNumber;
            input.characterLimit = 9;
            input.SetTextWithoutNotify("0");
            return input;
        }
    }
}
