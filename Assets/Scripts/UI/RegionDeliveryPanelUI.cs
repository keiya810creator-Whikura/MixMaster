using System;
using System.Collections;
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

        // Keep only one small page of TMP text, icons and controls alive at a time.
        private const int RegionPageSize = 10;
        private const int CandidatePageSize = 8;
        private readonly List<(int id, MapSO map)> regionEntries = new List<(int id, MapSO map)>();
        private readonly List<(int id, MapSO map, int filled, int total)> equipmentRegions =
            new List<(int id, MapSO map, int filled, int total)>();
        private int regionPage, candidatePage;
        private RectTransform viewport, pagingBar;
        private Button previousPage, nextPage;
        private TMP_Text pageLabel;
        private System.Action<int> pageChange;
        private readonly RegionDeliveryDraft draft = new RegionDeliveryDraft();
        private sealed class RegionRow
        {
            public RectTransform Root;
            public FacilityAccordionCard Card;
            public int Id;
            public MapSO Map;
        }

        // Only one material region is expanded. Its material controls are
        // lazily created and moved between region bodies instead of building
        // every region's controls at once.
        private RegionRow activeMaterialRegion;
        private bool rebindingRegions;
        private RectTransform inlineMaterials;
        private TMP_Text inlineStatus;
        private Button inlineSubmit;
        private sealed class MaterialRow
        {
            public RectTransform Root;
            public Image Icon;
            public TMP_Text Name, Summary;
            public TMP_InputField Input;
            public Button All, Clear;
            public string Id;
            public int Region;
        }
        private readonly List<MaterialRow> materialRows = new List<MaterialRow>();
        private readonly List<RegionRow> regionRows = new List<RegionRow>(RegionPageSize);
        private Coroutine rowBuild;
        private FrameSlicedRowWork pendingRows;
        private CanvasGroup viewportInteraction;
        private Button[] rowDependentButtons;
        private bool[] buttonStates;
        private bool loadingRows;
        private MapBuildingUIRouter router;
        private RegionDeliveryManager deliveries;
        private MaterialInventoryManager inventory;
        private RectTransform regionsContent, materialsContent;
        private ScrollRect scroll;
        private TMP_Text heading, progress, status;
        private Button back, submit, collectionMode;
        private TMP_Text collectionModeLabel, submitLabel;
        private RectTransform equipmentContent;
        private EquipmentManager equipment;
        private bool browsingEquipment;
        private EquipmentSO selectedEquipment;
        private EquipmentRecord pendingEquipment;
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
            equipment = deliveries != null ? deliveries.GetComponent<EquipmentManager>() : null;
            browsingEquipment = false;
            selectedEquipment = null;
            pendingEquipment = null;
            listPosition = 1f;
            regionPage = candidatePage = 0;
            regionEntries.Clear();
            equipmentRegions.Clear();
            // Only lightweight definitions are gathered here. The panel is still inactive;
            // build/bind rows after its shell has appeared, at most one per rendered frame.
            if (deliveries != null)
                for (int id = 1; id <= RegionDeliveryRules.RegionCount; id++)
                {
                    MapSO map = RegionDeliveryManager.GetRegion(id);
                    if (map != null) regionEntries.Add((id, map));
                }
        }

        private void OnEnable()
        {
            RuntimeMemoryDiagnostics.Mark("delivery-open");
            ShowRegions();
        }

        private void OnDisable()
        {
            CancelRowBuild();
            // Heavy input/candidate controls are not needed while the facility is closed.
            region = 0;
            HideRegionRows();
            ClearRows(materialsContent);
            materialRows.Clear();
            inlineMaterials = null;
            inlineStatus = null;
            inlineSubmit = null;
            ClearRows(equipmentContent);
            draft.Clear();
        }

        private void ShowRegions()
        {
            CancelRowBuild();
            region = 0;
            draft.Clear();
            collectionMode.gameObject.SetActive(true);
            collectionModeLabel.text = browsingEquipment ? "素材納品へ" : "装備納品へ";
            if (browsingEquipment)
            {
                ShowEquipmentRegions();
                return;
            }

            ClearRows(equipmentContent);
            SwitchContent(regionsContent);
            int pages = PageCount(regionEntries.Count, RegionPageSize);
            regionPage = Mathf.Clamp(regionPage, 0, pages - 1);
            SetPageControls(regionPage, pages, page =>
            {
                regionPage = page;
                listPosition = 1f;
                ShowRegions();
            });
            heading.text = "納品屋";
            progress.text = "地域をタップして素材を納品。累計1,000万個で永久強化を獲得します。";
            status.text = string.Empty;
            back.gameObject.SetActive(false);
            submit.gameObject.SetActive(false);

            HideRegionRows();
            if (deliveries == null || inventory == null)
            {
                status.text = "納品データを読み込めません。";
                return;
            }

            int start = regionPage * RegionPageSize;
            int count = Mathf.Min(RegionPageSize, regionEntries.Count - start);
            var work = new List<Action>(Mathf.Max(0, count));
            for (int i = 0; i < count; i++)
            {
                int rowIndex = i;
                var entry = regionEntries[start + i];
                work.Add(() => BindRegionRow(rowIndex, entry.id, entry.map));
            }
            RenderRows(work, listPosition, () =>
            {
                status.text = count == 0 ? "納品できる地域がありません。" : string.Empty;
                RuntimeMemoryDiagnostics.Mark("delivery-regions-ready");
            });
        }


        private void Back()
        {
            if (!browsingEquipment || selectedEquipment == null) ShowRegions();
            else if (pendingEquipment != null) ShowEquipmentDetail(selectedEquipment);
            else ShowEquipmentSlots(region);
        }

        private void BeginEquipmentPage(string name, string summary, bool hasBack = true)
        {
            CancelRowBuild();
            HideRegionRows();
            ClearRows(equipmentContent);
            SwitchContent(equipmentContent);
            SetPageControls(0, 1, null);
            heading.text = name;
            progress.text = summary;
            status.text = string.Empty;
            collectionMode.gameObject.SetActive(!hasBack);
            back.gameObject.SetActive(hasBack);
            submit.gameObject.SetActive(false);
        }

        private void ShowEquipmentRegions()
        {
            region = 0;
            selectedEquipment = null;
            pendingEquipment = null;
            BeginEquipmentPage("装備納品", "各ダンジョンのゴッドレア装備を収集できます。\n1枠につき素材ドロップ率＋10％。", false);
            if (deliveries == null || equipment == null)
            {
                status.text = "装備納品データを読み込めません。";
                return;
            }
            equipmentRegions.Clear();
            foreach (var entry in regionEntries)
            {
                var slots = RegionDeliveryManager.GetEligibleEquipment(entry.map);
                if (slots.Count == 0) continue;
                int filled = 0;
                foreach (var item in slots)
                    if (deliveries.GetDeliveredEquipment(entry.id, item.equipmentId) != null) filled++;
                equipmentRegions.Add((entry.id, entry.map, filled, slots.Count));
            }
            int pages = PageCount(equipmentRegions.Count, RegionPageSize);
            regionPage = Mathf.Clamp(regionPage, 0, pages - 1);
            SetPageControls(regionPage, pages, page =>
            {
                regionPage = page;
                listPosition = 1f;
                ShowEquipmentRegions();
            });
            int start = regionPage * RegionPageSize;
            var work = new List<Action>(RegionPageSize);
            for (int i = start; i < Mathf.Min(start + RegionPageSize, equipmentRegions.Count); i++)
            {
                var entry = equipmentRegions[i];
                int target = entry.id;
                work.Add(() => AddCollectionRow(entry.map.thumbnail,
                    MapSO.FormatNumberedName(entry.map.mapId, entry.map.displayName),
                    $"納品済み {entry.filled} / {entry.total}", () =>
                    {
                        listPosition = scroll.verticalNormalizedPosition;
                        ShowEquipmentSlots(target);
                    }));
            }
            RenderRows(work, listPosition, () =>
                status.text = $"全地域：{deliveries.EquipmentCollectionCount}枠納品済み ／ 素材ドロップ率＋{deliveries.EquipmentCollectionCount * EquipmentDeliveryRules.BonusPercentagePointsPerSlot}％");
        }

        private void ShowEquipmentSlots(int id)
        {
            MapSO map = RegionDeliveryManager.GetRegion(id);
            if (map == null) { ShowRegions(); return; }
            region = id;
            candidatePage = 0;
            selectedEquipment = null;
            pendingEquipment = null;
            BeginEquipmentPage(MapSO.FormatNumberedName(map.mapId, map.displayName),
                "装備を選ぶと納品した個体の詳細を確認できます。");
            var work = new List<Action>();
            foreach (EquipmentSO definition in RegionDeliveryManager.GetEligibleEquipment(map))
            {
                EquipmentRecord item = deliveries.GetDeliveredEquipment(id, definition.equipmentId);
                string summary = item == null ? "未納品" :
                    EquipmentRarityUtility.FormatInventoryName(definition.displayName, item) + "　納品済み＋10％";
                work.Add(() => AddCollectionRow(definition.icon, definition.displayName, summary,
                    () => ShowEquipmentDetail(definition)));
            }
            RenderRows(work, 1f, () => status.text = string.Empty);
        }

        private void ShowEquipmentDetail(EquipmentSO definition, EquipmentRecord candidate = null, string notice = null)
        {
            if (selectedEquipment != definition) candidatePage = 0;
            selectedEquipment = definition;
            pendingEquipment = candidate;
            EquipmentRecord current = deliveries.GetDeliveredEquipment(region, definition.equipmentId);
            BeginEquipmentPage(definition.displayName, candidate != null
                ? current == null ? "この個体をコレクションへ移します。" : "この個体に取り替え、現在の個体を所持欄へ戻します。"
                : current == null ? "未納品 ／ 納品すると素材ドロップ率＋10％" : "納品済み ／ 素材ドロップ率＋10％");

            var work = new List<Action>();
            string resultStatus = string.Empty;
            if (candidate != null)
            {
                work.Add(() => AddEquipmentDetails(definition, candidate, current == null ? "納品する個体" : "取替後の個体", true));
                if (current != null) work.Add(() => AddEquipmentDetails(definition, current, "所持欄へ戻る個体", true));
                submitLabel.text = current == null ? "納品する" : "取り替える";
                submit.gameObject.SetActive(true);
                submit.interactable = true;
            }
            else
            {
                if (current != null) work.Add(() => AddEquipmentDetails(definition, current, "納品した個体"));
                var candidates = equipment.GetDeliveryCandidates(definition.equipmentId);
                int pages = PageCount(candidates.Count, CandidatePageSize);
                candidatePage = Mathf.Clamp(candidatePage, 0, pages - 1);
                SetPageControls(candidatePage, pages, page =>
                {
                    candidatePage = page;
                    ShowEquipmentDetail(definition);
                });
                int start = candidatePage * CandidatePageSize;
                for (int i = start; i < Mathf.Min(start + CandidatePageSize, candidates.Count); i++)
                {
                    EquipmentRecord item = candidates[i];
                    work.Add(() => AddEquipmentCandidateRow(definition, item));
                }
                resultStatus = candidates.Count == 0 ? "納品可能なゴッドレア装備がありません。" :
                    $"納品・取替に使う個体を選択（{candidates.Count:N0}件）";
            }
            RenderRows(work, 1f, () => status.text = notice ?? resultStatus);
        }

        private void SubmitEquipment()
        {
            if (selectedEquipment == null || pendingEquipment == null) return;
            EquipmentSO definition = selectedEquipment;
            bool replacing = deliveries.GetDeliveredEquipment(region, definition.equipmentId) != null;
            if (!deliveries.TrySubmitEquipment(region, definition.equipmentId, pendingEquipment.uniqueId, out string error))
            {
                status.text = error;
                GameAudio.Play(SoundCue.Error);
                return;
            }
            ShowEquipmentDetail(definition, notice: replacing
                ? "取り替えました。前の装備は所持欄に戻りました。" : "納品しました。素材ドロップ率＋10％。");
            GameAudio.Play(SoundCue.Clear);
        }

        private void AddEquipmentDetails(EquipmentSO definition, EquipmentRecord item, string label,
            bool expanded = false)
        {
            var foldout = NewFoldout(equipmentContent, "DeliveredEquipment", definition.icon, label,
                EquipmentRarityUtility.FormatInventoryName(definition.displayName, item));
            var details = FacilityAccordionCard.Text(foldout.Body, "Details",
                definition.description + "\n" + InventoryStatFilter.FormatEquipmentModifiers(equipment, item), 34f);
            details.richText = true;
            foldout.SetExpanded(expanded);
        }

        private void AddEquipmentCandidateRow(EquipmentSO definition, EquipmentRecord item)
        {
            var foldout = NewFoldout(equipmentContent, "Candidate", definition.icon,
                EquipmentRarityUtility.FormatInventoryName(definition.displayName, item), "納品・取替候補");
            var details = FacilityAccordionCard.Text(foldout.Body, "Modifiers",
                InventoryStatFilter.FormatEquipmentModifiers(equipment, item), 34f);
            details.richText = true;
            FoldoutAction(foldout.Body, "Select", "この個体を選ぶ", () => ShowEquipmentDetail(definition, item));
        }

        private static FacilityAccordionCard NewFoldout(RectTransform parent, string name,
            Sprite sprite, string title, string summary)
        {
            var root = FacilityAccordionCard.Rect(parent, name);
            var foldout = new FacilityAccordionCard(root, null, true);
            foldout.SetIcon(sprite);
            foldout.Title.text = title;
            foldout.Summary.text = summary;
            return foldout;
        }

        private static Button FoldoutAction(RectTransform parent, string name, string title,
            UnityEngine.Events.UnityAction action)
        {
            Button button = ActionButton(FacilityAccordionCard.Rect(parent, name), title);
            FacilityAccordionCard.MoveButton(parent, button, 72f);
            button.onClick.AddListener(action);
            return button;
        }

        private void AddCollectionRow(Sprite sprite, string title, string detail, UnityEngine.Events.UnityAction action)
        {
            float height = Mathf.Clamp(116f + detail.Length * 1.2f + (detail.Split('\n').Length - 1) * 28f, 134f, 660f);
            RectTransform row = Row(equipmentContent, "CollectionRow", height);
            AddIcon(row, sprite);
            var caption = Place(row, "Title", 0f, 1f, 1f, 1f, 128f, -16f);
            caption.offsetMin = new Vector2(128f, -68f);
            caption.offsetMax = new Vector2(-16f, -8f);
            Label(caption, title, 36f, TextAlignmentOptions.MidlineLeft);
            var body = Place(row, "Detail", 0f, 0f, 1f, 1f, 128f, -16f);
            body.offsetMin = new Vector2(128f, 8f);
            body.offsetMax = new Vector2(-16f, -70f);
            var bodyLabel = Label(body, detail, 30f, TextAlignmentOptions.MidlineLeft);
            bodyLabel.color = MutedColor;
            bodyLabel.richText = true;
            if (action == null) return;
            var button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = row.GetComponent<Image>();
            button.onClick.AddListener(action);
        }

        private RegionRow CreateRegionRow()
        {
            var card = NewFoldout(regionsContent, "RegionRow", null, "", "");
            card.Root.gameObject.SetActive(false);
            var view = new RegionRow { Root = card.Root, Card = card };
            card.ExpansionChanged += expanded =>
            {
                if (rebindingRegions || loadingRows || view.Map == null || browsingEquipment) return;
                if (expanded) ExpandMaterials(view);
                else if (activeMaterialRegion == view) DetachInlineMaterials();
            };
            regionRows.Add(view);
            return view;
        }

        private void BindRegionRow(int index, int id, MapSO map)
        {
            RegionRow row = index < regionRows.Count ? regionRows[index] : CreateRegionRow();
            row.Id = id;
            row.Map = map;
            row.Card.SetIcon(map.thumbnail);
            row.Card.Title.text = MapSO.FormatNumberedName(map.mapId, map.displayName);
            RefreshRegionSummary(row);
            rebindingRegions = true;
            try { row.Card.SetExpanded(false); }
            finally { rebindingRegions = false; }
            row.Root.gameObject.SetActive(true);
        }

        private void RefreshRegionSummary(RegionRow row)
        {
            long delivered = deliveries.GetDelivered(row.Id);
            bool unlocked = delivered >= RegionDeliveryRules.Target;
            row.Card.Summary.text = RegionDeliveryRules.Describe(row.Id) + "\n" +
                (unlocked ? "永久強化 獲得済み" : $"{delivered:N0} / {RegionDeliveryRules.Target:N0}") +
                (row.Id == region && draft.Total > 0L ? $" ／ 投入予定 {draft.Total:N0}" : "");
            row.Card.Summary.color = unlocked ? AccentColor : MutedColor;
        }

        private void HideRegionRows()
        {
            DetachInlineMaterials();
            rebindingRegions = true;
            try
            {
                foreach (var row in regionRows)
                {
                    if (row.Root == null) continue;
                    row.Card.SetExpanded(false);
                    row.Root.gameObject.SetActive(false);
                }
            }
            finally { rebindingRegions = false; }
        }

        private void EnsureInlineMaterials()
        {
            if (inlineMaterials != null) return;
            // The hidden old materials content now serves only as storage for
            // the reusable inline controls. No separate material screen.
            inlineMaterials = FacilityAccordionCard.Rect(materialsContent, "InlineMaterials");
            FacilityAccordionCard.Stack(inlineMaterials, 6, 12f);
            inlineMaterials.gameObject.SetActive(false);
            inlineStatus = FacilityAccordionCard.Text(inlineMaterials, "InlineStatus", "", 32f);
            inlineStatus.color = AccentColor;
            inlineSubmit = FoldoutAction(inlineMaterials, "InlineSubmit", "まとめて納品する", SubmitMaterials);
        }

        private void DetachInlineMaterials()
        {
            activeMaterialRegion = null;
            if (inlineMaterials == null) return;
            inlineMaterials.gameObject.SetActive(false);
            inlineMaterials.SetParent(materialsContent, false);
            foreach (var row in materialRows)
            {
                row.Id = null;
                row.Region = 0;
                row.Root.gameObject.SetActive(false);
            }
        }

        private void ExpandMaterials(RegionRow view)
        {
            if (view == null || view.Map == null || deliveries == null || inventory == null) return;
            CancelRowBuild();
            float headerY = HeaderY(view);
            DetachInlineMaterials();
            rebindingRegions = true;
            try
            {
                foreach (var row in regionRows)
                    if (row != view && row.Card.Expanded) row.Card.SetExpanded(false);
            }
            finally { rebindingRegions = false; }
            if (region != view.Id)
            {
                int previous = region;
                draft.Clear();
                foreach (var row in regionRows)
                    if (row.Id == previous && row.Map != null) RefreshRegionSummary(row);
            }
            region = view.Id;
            activeMaterialRegion = view;
            EnsureInlineMaterials();
            inlineMaterials.SetParent(view.Card.Body, false);
            inlineMaterials.gameObject.SetActive(true);
            inlineStatus.text = "素材を読み込み中…";
            inlineSubmit.interactable = false;

            var materials = RegionDeliveryManager.GetEligibleMaterials(view.Map);
            var work = new List<Action>(materials.Count);
            for (int i = 0; i < materials.Count; i++)
            {
                int slot = i;
                var material = materials[i];
                work.Add(() => BindMaterialRow(slot, view.Id, material));
            }
            RenderRows(work, scroll.verticalNormalizedPosition, () =>
            {
                if (activeMaterialRegion != view || !view.Card.Expanded) return;
                RefreshInlineSelection();
                if (materials.Count == 0) inlineStatus.text = "この地域の納品素材が未設定です。";
                status.text = string.Empty;
                // Keep the tapped region header near its previous screen position
                // if a previously expanded region above it has shrunk.
                RestoreHeaderY(view, headerY);
                RuntimeMemoryDiagnostics.Mark("delivery-inline-materials-ready");
            }, preserveScrollOffset: true);
        }

        private float HeaderY(RegionRow view) =>
            viewport.InverseTransformPoint(view.Root.TransformPoint(new Vector3(0f, view.Root.rect.yMax, 0f))).y;

        private void RestoreHeaderY(RegionRow view, float y)
        {
            float offset = regionsContent.anchoredPosition.y + y - HeaderY(view);
            float maximum = Mathf.Max(0f, regionsContent.rect.height - viewport.rect.height);
            regionsContent.anchoredPosition = new Vector2(regionsContent.anchoredPosition.x,
                Mathf.Clamp(offset, 0f, maximum));
        }

        private MaterialRow CreateMaterialRow()
        {
            var root = FacilityAccordionCard.Rect(inlineMaterials, "Material");
            root.gameObject.AddComponent<Image>().color = RowColor;
            FacilityAccordionCard.Stack(root, 10, 8f);
            root.SetSiblingIndex(inlineStatus.transform.GetSiblingIndex());
            var headingLine = FacilityAccordionCard.Line(root, "MaterialHeading");
            var iconRect = FacilityAccordionCard.Rect(headingLine, "Icon");
            var icon = iconRect.gameObject.AddComponent<Image>();
            FacilityAccordionCard.MoveImage(headingLine, icon, 84f);
            var labels = FacilityAccordionCard.Rect(headingLine, "Labels");
            FacilityAccordionCard.Stack(labels, 0, 4f);
            FacilityAccordionCard.Element(labels).flexibleWidth = 1f;
            var name = FacilityAccordionCard.Text(labels, "Name", "", 36f);
            var summary = FacilityAccordionCard.Text(labels, "Summary", "", 32f);
            summary.color = MutedColor;

            RectTransform controls = FacilityAccordionCard.Line(root, "Controls", 78f);
            TMP_InputField input = QuantityInput(FacilityAccordionCard.Rect(controls, "Amount"));
            var inputLayout = FacilityAccordionCard.Element((RectTransform)input.transform);
            inputLayout.minWidth = 180f;
            inputLayout.flexibleWidth = 1f;
            inputLayout.minHeight = inputLayout.preferredHeight = 78f;
            Button all = ActionButton(FacilityAccordionCard.Rect(controls, "All"), "全投入");
            Button clear = ActionButton(FacilityAccordionCard.Rect(controls, "Clear"), "投入解除");
            FacilityAccordionCard.MoveButton(controls, all, 78f);
            FacilityAccordionCard.MoveButton(controls, clear, 78f);

            var row = new MaterialRow
            {
                Root = root, Icon = icon, Name = name, Summary = summary,
                Input = input, All = all, Clear = clear
            };
            input.onValueChanged.AddListener(text =>
            {
                long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long amount);
                SetSelection(row, amount, false);
            });
            input.onEndEdit.AddListener(_ =>
            {
                if (IsCurrentMaterialRow(row)) RefreshMaterialRow(row, true);
            });
            all.onClick.AddListener(() =>
            {
                if (IsCurrentMaterialRow(row)) SetSelection(row, inventory.GetAmount(row.Id), true);
            });
            clear.onClick.AddListener(() => SetSelection(row, 0L, true));
            materialRows.Add(row);
            return row;
        }

        private void BindMaterialRow(int index, int regionId, MaterialSO material)
        {
            var row = index < materialRows.Count ? materialRows[index] : CreateMaterialRow();
            row.Id = material.materialId;
            row.Region = regionId;
            row.Name.text = string.IsNullOrWhiteSpace(material.displayName) ? row.Id : material.displayName;
            row.Icon.sprite = material.icon;
            row.Icon.enabled = material.icon != null;
            // Reopening the same region retains its draft, but cap it by the
            // latest inventory and outstanding total before exposing controls.
            draft.Set(row.Id, draft.Get(row.Id), inventory.GetAmount(row.Id), Remaining);
            row.Root.gameObject.SetActive(true);
            RefreshMaterialRow(row, true);
        }

        private bool IsCurrentMaterialRow(MaterialRow row) =>
            !browsingEquipment && activeMaterialRegion != null && row.Region == region &&
            row.Region == activeMaterialRegion.Id && !string.IsNullOrEmpty(row.Id) &&
            row.Root.gameObject.activeInHierarchy;

        private long Remaining => Math.Max(0L, RegionDeliveryRules.Target - deliveries.GetDelivered(region));

        private void SetSelection(MaterialRow row, long requested, bool normalize)
        {
            if (loadingRows || !IsCurrentMaterialRow(row)) return;
            draft.Set(row.Id, requested, inventory.GetAmount(row.Id), Remaining);
            RefreshMaterialRow(row, normalize);
            RefreshInlineSelection();
        }

        private void RefreshMaterialRow(MaterialRow row, bool normalize)
        {
            long owned = inventory.GetAmount(row.Id);
            long planned = draft.Get(row.Id);
            row.Summary.text = $"所持 {owned:N0}個 ／ 投入予定 {planned:N0}個";
            if (normalize) row.Input.SetTextWithoutNotify(planned.ToString(CultureInfo.InvariantCulture));
            bool usable = Remaining > 0L && owned > 0L;
            row.Input.interactable = row.All.interactable = usable;
            row.Clear.interactable = Remaining > 0L && planned > 0L;
        }

        private void RefreshInlineSelection()
        {
            if (activeMaterialRegion == null || inlineSubmit == null) return;
            inlineSubmit.interactable = !loadingRows && draft.Total > 0L && Remaining > 0L;
            RefreshRegionSummary(activeMaterialRegion);
            inlineStatus.text = Remaining == 0L ? "永久強化 獲得済み" :
                $"投入予定 {draft.Total:N0}個 ／ 納品後の残り {Remaining - draft.Total:N0}個";
        }

        private void SubmitMaterials()
        {
            if (loadingRows || browsingEquipment || activeMaterialRegion == null ||
                !activeMaterialRegion.Card.Expanded || region != activeMaterialRegion.Id || draft.Total == 0L) return;
            int id = region;
            if (!deliveries.TrySubmit(id, draft.Amounts, out string error))
            {
                status.text = error;
                GameAudio.Play(SoundCue.Error);
                return;
            }

            bool unlocked = deliveries.GetDelivered(id) == RegionDeliveryRules.Target;
            // Manager validation, consumption, save and rollback are unchanged.
            // Refresh only the expanded card and its pooled rows.
            draft.Clear();
            if (activeMaterialRegion != null && activeMaterialRegion.Id == id && isActiveAndEnabled)
            {
                RefreshRegionSummary(activeMaterialRegion);
                foreach (var row in materialRows)
                    if (IsCurrentMaterialRow(row)) RefreshMaterialRow(row, true);
                RefreshInlineSelection();
                status.text = unlocked ? "永久強化を獲得しました。" : "納品しました。";
            }
            GameAudio.Play(unlocked ? SoundCue.Clear : SoundCue.Material);
        }

        private void Submit()
        {
            if (loadingRows) return;
            if (browsingEquipment) SubmitEquipment();
        }

        private void SwitchContent(RectTransform target)
        {
            scroll.StopMovement();
            regionsContent.gameObject.SetActive(target == regionsContent);
            materialsContent.gameObject.SetActive(target == materialsContent);
            equipmentContent.gameObject.SetActive(target == equipmentContent);
            scroll.content = target;
        }

        private void ClearRows(RectTransform content)
        {
            if (content == null) return;
            for (int i = content.childCount - 1; i >= 0; i--)
            {
                Transform child = content.GetChild(i);
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }
        }

        private void RenderRows(List<Action> work, float position, Action completed, bool preserveScrollOffset = false)
        {
            // Close is always available; controls bound to partially rendered rows cannot be used.
            SetRowLoading(true);
            status.text = "読み込み中…";
            pendingRows = new FrameSlicedRowWork(work);
            rowBuild = StartCoroutine(RenderRowsRoutine(pendingRows, position, completed, preserveScrollOffset));
        }

        private IEnumerator RenderRowsRoutine(FrameSlicedRowWork work, float position, Action completed, bool preserveScrollOffset)
        {
            // First show the shell, and allow Unity to rebuild canvases naturally between rows.
            yield return null;
            while (!work.Cancelled)
            {
                bool added = false;
                bool failed = false;
                try { added = work.TryRenderNext(); }
                catch (Exception exception)
                {
                    Debug.LogException(exception, this);
                    failed = true;
                }
                if (failed)
                {
                    rowBuild = null;
                    pendingRows = null;
                    SetRowLoading(false);
                    viewportInteraction.interactable = viewportInteraction.blocksRaycasts = false;
                    submit.interactable = false;
                    status.text = "一覧の表示に失敗しました。閉じて開き直してください。";
                    yield break;
                }
                if (!added) break;
                yield return null;
            }
            if (work.Cancelled) yield break;
            // Last row has now passed a normal canvas layout cycle. Do not force a second rebuild.
            scroll.StopMovement();
            if (!preserveScrollOffset) scroll.verticalNormalizedPosition = Mathf.Clamp01(position);
            rowBuild = null;
            pendingRows = null;
            SetRowLoading(false);
            completed?.Invoke();
        }

        private void CancelRowBuild()
        {
            pendingRows?.Cancel();
            pendingRows = null;
            if (rowBuild != null)
            {
                StopCoroutine(rowBuild);
                rowBuild = null;
            }
            SetRowLoading(false);
        }

        private void SetRowLoading(bool value)
        {
            if (loadingRows == value) return;
            loadingRows = value;
            viewportInteraction.interactable = viewportInteraction.blocksRaycasts = !value;
            for (int i = 0; i < rowDependentButtons.Length; i++)
            {
                if (value)
                {
                    buttonStates[i] = rowDependentButtons[i].interactable;
                    rowDependentButtons[i].interactable = false;
                }
                else rowDependentButtons[i].interactable = buttonStates[i];
            }
        }

        private static int PageCount(int count, int size) => Mathf.Max(1, (count + size - 1) / size);

        private void SetPageControls(int page, int pages, System.Action<int> change)
        {
            pageChange = change;
            bool visible = pages > 1;
            pagingBar.gameObject.SetActive(visible);
            // Preserve the original viewport when a list fits on one page.
            viewport.anchorMax = new Vector2(viewport.anchorMax.x, visible ? .79f : .838f);
            pageLabel.text = $"{page + 1} / {pages}";
            previousPage.interactable = page > 0;
            nextPage.interactable = page + 1 < pages;
            previousPage.onClick.RemoveAllListeners();
            nextPage.onClick.RemoveAllListeners();
            previousPage.onClick.AddListener(() => pageChange?.Invoke(page - 1));
            nextPage.onClick.AddListener(() => pageChange?.Invoke(page + 1));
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
            EdgeBackNavigation.Bind(close, transform).onClick.AddListener(() => router?.CloseAll());
            progress = Label(Place(card, "Progress", .03f, .843f, .97f, .927f),
                "", 35f, TextAlignmentOptions.MidlineLeft);
            progress.color = MutedColor;

            viewport = Place(card, "Viewport", .025f, .134f, .975f, .838f);
            viewport.gameObject.AddComponent<Image>().color = new Color(.047f, .074f, .104f);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewportInteraction = viewport.gameObject.AddComponent<CanvasGroup>();
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 38f;

            regionsContent = CreateContent(viewport, "Regions");
            materialsContent = CreateContent(viewport, "Materials");
            equipmentContent = CreateContent(viewport, "EquipmentCollection");
            equipmentContent.gameObject.SetActive(false);
            materialsContent.gameObject.SetActive(false);
            scroll.content = regionsContent;
            ScrollViewLayout.Prepare(scroll);

            pagingBar = Place(card, "Paging", .025f, .795f, .975f, .838f);
            previousPage = ActionButton(Place(pagingBar, "Previous", 0f, 0f, .28f, 1f), "◀ 前");
            pageLabel = Label(Place(pagingBar, "Page", .30f, 0f, .70f, 1f), "", 31f);
            nextPage = ActionButton(Place(pagingBar, "Next", .72f, 0f, 1f, 1f), "次 ▶");
            pagingBar.gameObject.SetActive(false);

            status = Label(Place(card, "Status", .035f, .082f, .965f, .129f), "", 31f);
            status.color = AccentColor;
            back = ActionButton(Place(card, "Back", .035f, .025f, .33f, .076f), "地域一覧");
            EdgeBackNavigation.Bind(back, transform, 10).onClick.AddListener(Back);
            collectionMode = ActionButton(Place(card, "CollectionMode", .58f, .025f, .965f, .076f), "装備納品へ");
            collectionModeLabel = collectionMode.GetComponentInChildren<TMP_Text>(true);
            collectionMode.onClick.AddListener(() =>
            {
                browsingEquipment = !browsingEquipment;
                selectedEquipment = null;
                pendingEquipment = null;
                listPosition = 1f;
                regionPage = candidatePage = 0;
                ShowRegions();
            });
            submit = ActionButton(Place(card, "Submit", .58f, .025f, .965f, .076f), "納品する");
            submitLabel = submit.GetComponentInChildren<TMP_Text>(true);
            submit.onClick.AddListener(Submit);
            rowDependentButtons = new[] { previousPage, nextPage, back, collectionMode, submit };
            buttonStates = new bool[rowDependentButtons.Length];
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

        private static Image AddIcon(RectTransform row, Sprite sprite)
        {
            var icon = Place(row, "Icon", 0f, .5f, 0f, .5f);
            icon.offsetMin = new Vector2(12f, -49f);
            icon.offsetMax = new Vector2(110f, 49f);
            var image = icon.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.enabled = sprite != null;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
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
