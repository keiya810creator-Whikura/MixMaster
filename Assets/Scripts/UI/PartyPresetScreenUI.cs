using System;
using System.Collections.Generic;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    public sealed class PartyPresetScreenUI : MonoBehaviour
    {
        public const string ResourcePath = "UI/PartyPresets/PartyPresetPanel";
        [SerializeField] private RectTransform listContent;
        [SerializeField] private PartyPresetRowUI rowPrefab;
        [SerializeField] private TMP_InputField nameInput;
        [SerializeField] private TMP_Text countText, selectedText, summaryText, messageText, saveLabel;
        [SerializeField] private ScrollRect summaryScroll;
        [SerializeField] private Button closeButton, saveButton, applyButton, renameButton, deleteButton;
        private Button recommendedEquipmentButton, unequipEquipmentButton;
        [Header("Confirmation")]
        [SerializeField] private GameObject confirmationRoot;
        [SerializeField] private TMP_Text confirmationTitle, confirmationText;
        [SerializeField] private Button confirmButton, cancelButton;
        private readonly List<PartyPresetRowUI> rows = new List<PartyPresetRowUI>();
        private PartyPresetManager manager;
        private MonsterManager monsters;
        private EquipmentManager equipment;
        private SkillProgressionManager skills;
        private MonsterCatalogSO catalog;
        private int selectedSlot, confirmationRevision, rowsRevision = -1;
        private Action confirmedAction;
        private bool opened, dirty, wideLayoutReady;

        private void Awake()
        {
            if (closeButton != null) EdgeBackNavigation.Bind(closeButton, transform).onClick.AddListener(Close);
            if (saveButton != null) saveButton.onClick.AddListener(Save);
            if (applyButton != null) applyButton.onClick.AddListener(Apply);
            if (renameButton != null) renameButton.onClick.AddListener(Rename);
            if (deleteButton != null) deleteButton.onClick.AddListener(Delete);
            EnsureRecommendedEquipmentButton();
            if (confirmButton != null) confirmButton.onClick.AddListener(Confirm);
            if (cancelButton != null) EdgeBackNavigation.Bind(cancelButton, transform, 30).onClick.AddListener(CancelConfirmation);
            CancelConfirmation();
        }
        private void Start() { if (!opened) gameObject.SetActive(false); }
        private void LateUpdate() { if (opened && dirty) { dirty = false; Refresh(false); } }
        private void OnDisable() { Unsubscribe(); CancelConfirmation(); opened = false; }

        public static PartyPresetScreenUI OpenDefault(Transform parent)
        {
            var screen = FindFirstObjectByType<PartyPresetScreenUI>(FindObjectsInactive.Include);
            if (screen == null)
            {
                var prefab = Resources.Load<GameObject>(ResourcePath);
                if (prefab == null || parent == null) { Debug.LogWarning("[PartyPresets] プリセットPrefabまたはCanvasが見つかりません。"); return null; }
                screen = Instantiate(prefab, parent, false).GetComponent<PartyPresetScreenUI>();
            }
            if (screen != null) screen.Open();
            return screen;
        }

        public void Open()
        {
            gameObject.SetActive(true); transform.SetAsLastSibling(); opened = true;
            EnsureWideLayout();
            Unsubscribe(); manager = PartyPresetManager.Instance;
            if (manager != null)
            {
                manager.Changed += MarkDirty;
                monsters = manager.GetComponent<MonsterManager>(); equipment = manager.GetComponent<EquipmentManager>(); skills = manager.GetComponent<SkillProgressionManager>();
                if (monsters != null)
                {
                    monsters.PartyChanged += MarkDirty; monsters.MonsterSold += MonsterSold;
                    monsters.MonstersBulkSold += MarkDirty; monsters.MonsterLeveledUp += MonsterChanged;
                }
                if (equipment != null) equipment.InventoryChanged += MarkDirty;
                if (skills != null) skills.Changed += MarkDirty;
            }
            catalog = MonsterCatalogSO.Load();
            CancelConfirmation(); SelectSlot(Mathf.Clamp(selectedSlot, 0, PartyPresetData.MaxPresets - 1));
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.PartyPresets, transform);
        }

        private void Unsubscribe()
        {
            if (manager != null) manager.Changed -= MarkDirty;
            if (monsters != null)
            {
                monsters.PartyChanged -= MarkDirty; monsters.MonsterSold -= MonsterSold;
                monsters.MonstersBulkSold -= MarkDirty; monsters.MonsterLeveledUp -= MonsterChanged;
            }
            if (equipment != null) equipment.InventoryChanged -= MarkDirty;
            if (skills != null) skills.Changed -= MarkDirty;
            manager = null; monsters = null; equipment = null; skills = null;
        }
        private void MarkDirty() => dirty = true;
        private void MonsterSold(string _) => MarkDirty();
        private void MonsterChanged(OwnedMonsterRecord _) => MarkDirty();

        private void SelectSlot(int slot)
        {
            if (slot < 0 || slot >= PartyPresetData.MaxPresets) return;
            selectedSlot = slot; CancelConfirmation(); SetMessage(string.Empty); Refresh(true);
            if (summaryScroll != null) { summaryScroll.StopMovement(); summaryScroll.verticalNormalizedPosition = 1f; }
        }

        private void Refresh(bool resetName)
        {
            bool ready = manager != null;
            if (rowPrefab != null && listContent != null)
            {
                while (rows.Count < PartyPresetData.MaxPresets) rows.Add(Instantiate(rowPrefab, listContent, false));
                if (resetName || rowsRevision != (ready ? manager.Revision : -1))
                {
                    for (int i = 0; i < rows.Count; i++) rows[i].Bind(i, ready ? manager.GetPreset(i) : null, i == selectedSlot, catalog, SelectSlot);
                    rowsRevision = ready ? manager.Revision : -1;
                }
            }
            PartyPresetRecord preset = ready ? manager.GetPreset(selectedSlot) : null;
            if (countText != null) countText.text = "保存済み " + (ready ? manager.Count : 0) + " / " + PartyPresetData.MaxPresets;
            if (selectedText != null) selectedText.text = "選択中：" + (selectedSlot + 1).ToString("00") + "  " + (preset != null ? preset.name : "未保存");
            if (nameInput != null && resetName) nameInput.SetTextWithoutNotify(preset != null ? preset.name : PartyPresetData.DefaultName(selectedSlot));
            if (summaryText != null) { summaryText.richText = true; summaryText.text = PartyPresetContent.Summary(preset, monsters, equipment, skills); }
            if (saveLabel != null) saveLabel.text = preset == null ? "保存" : "上書き保存";
            if (saveButton != null) saveButton.interactable = ready;
            if (recommendedEquipmentButton != null) recommendedEquipmentButton.interactable = ready && equipment != null;
            if (unequipEquipmentButton != null) unequipEquipmentButton.interactable = ready && equipment != null;
            if (renameButton != null) renameButton.interactable = ready && preset != null;
            if (deleteButton != null) deleteButton.interactable = ready && preset != null;
            string reason = string.Empty;
            bool canApply = ready && preset != null && manager.CanApply(selectedSlot, out reason);
            if (applyButton != null) applyButton.interactable = canApply;
            if (!ready) SetMessage("パーティ設定を読み込めません。");
            else if (preset != null && !canApply) SetMessage(reason);
            if (resetName) Canvas.ForceUpdateCanvases();
        }

        private void EnsureRecommendedEquipmentButton()
        {
            if (recommendedEquipmentButton != null || countText == null) return;
            var countRect = countText.rectTransform;
            countRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 250f);
            recommendedEquipmentButton = RecommendedEquipmentUI.Button(countText.transform.parent,
                "RecommendedEquipment", "現在のパーティにおすすめ装備", new Vector2(292f, -99f),
                new Vector2(390f, 48f), countText, EquipRecommendedParty);
            unequipEquipmentButton = RecommendedEquipmentUI.Button(countText.transform.parent,
                "UnequipEquipment", "装備一括解除", new Vector2(694f, -99f),
                new Vector2(278f, 48f), countText, UnequipParty);
        }

        private void EnsureWideLayout()
        {
            if (wideLayoutReady || countText == null) return;
            var card = countText.transform.parent as RectTransform;
            if (card == null) return;
            CollectionWideLayout.SafeCard(card, true);
            CollectionWideLayout.Top(CollectionWideLayout.Rect(card, "Title"), 16f, 164f, 12f, 76f);
            CollectionWideLayout.RightTop(CollectionWideLayout.Rect(closeButton), 12f, 12f, 150f, 74f);
            CollectionWideLayout.Label(CollectionWideLayout.Rect(card, "Title")?.GetComponent<TMP_Text>(),
                30f, 44f, TextAlignmentOptions.MidlineLeft);
            CollectionWideLayout.ButtonLabel(closeButton);

            // The old fixed coordinates fit the old 1000x1760 card. The
            // scroll list and saved-content area now divide the available
            // height; only the compact input/operation bands remain fixed.
            CollectionWideLayout.Band(CollectionWideLayout.Rect(countText), 0f, .24f, 1f, 1f,
                16f, -174f, -6f, -96f);
            CollectionWideLayout.Band(CollectionWideLayout.Rect(recommendedEquipmentButton), .24f, .72f, 1f, 1f,
                6f, -174f, -6f, -96f);
            CollectionWideLayout.Band(CollectionWideLayout.Rect(unequipEquipmentButton), .72f, 1f, 1f, 1f,
                6f, -174f, -16f, -96f);
            CollectionWideLayout.Label(countText, 26f, 34f, TextAlignmentOptions.MidlineLeft);
            CollectionWideLayout.ButtonLabel(recommendedEquipmentButton, 24f, 30f);
            CollectionWideLayout.ButtonLabel(unequipEquipmentButton, 24f, 30f);
            CollectionWideLayout.Top(CollectionWideLayout.Rect(card, "Guide"), 16f, 16f, 182f, 62f);
            CollectionWideLayout.Label(CollectionWideLayout.Rect(card, "Guide")?.GetComponent<TMP_Text>(),
                24f, 30f, TextAlignmentOptions.MidlineLeft);
            var listScroll = listContent != null ? listContent.GetComponentInParent<ScrollRect>(true) : null;
            const float split = .52f;
            CollectionWideLayout.Band(CollectionWideLayout.Rect(listScroll), 0f, 1f, split, 1f,
                16f, 0f, -16f, -252f);
            CollectionWideLayout.Top(CollectionWideLayout.Rect(selectedText), 16f, 16f, 12f, 72f, split);
            CollectionWideLayout.Top(CollectionWideLayout.Rect(card, "NameHint"), 16f, 16f, 86f, 38f, split);
            CollectionWideLayout.Top(CollectionWideLayout.Rect(nameInput), 16f, 16f, 132f, 76f, split);
            CollectionWideLayout.Band(CollectionWideLayout.Rect(summaryScroll), 0f, 1f, 0f, split,
                16f, 278f, -16f, -220f);
            CollectionWideLayout.Bottom(CollectionWideLayout.Rect(messageText), 16f, 16f, 192f, 78f);
            CollectionWideLayout.Band(CollectionWideLayout.Rect(applyButton), 0f, .5f, 0f, 0f,
                16f, 104f, -8f, 184f);
            CollectionWideLayout.Band(CollectionWideLayout.Rect(saveButton), .5f, 1f, 0f, 0f,
                8f, 104f, -16f, 184f);
            CollectionWideLayout.Band(CollectionWideLayout.Rect(renameButton), 0f, .5f, 0f, 0f,
                16f, 12f, -8f, 92f);
            CollectionWideLayout.Band(CollectionWideLayout.Rect(deleteButton), .5f, 1f, 0f, 0f,
                8f, 12f, -16f, 92f);
            CollectionWideLayout.Label(selectedText, 26f, 36f, TextAlignmentOptions.MidlineLeft);
            CollectionWideLayout.Label(messageText, 24f, 30f, TextAlignmentOptions.MidlineLeft);
            if (nameInput != null)
                CollectionWideLayout.Label(nameInput.textComponent, 28f, 36f, TextAlignmentOptions.MidlineLeft);
            foreach (var button in new[] { applyButton, saveButton, renameButton, deleteButton })
                CollectionWideLayout.ButtonLabel(button);

            // Keep confirmation modal visible and centered without expanding
            // its destructive action to the entire screen height.
            var window = confirmationRoot != null ? CollectionWideLayout.Rect(confirmationRoot.transform, "Window") : null;
            if (window != null)
            {
                CollectionWideLayout.SafeCard(window);
                CollectionWideLayout.Band(window, 0f, 1f, .5f, .5f, 8f, -320f, -8f, 320f);
                CollectionWideLayout.Top(CollectionWideLayout.Rect(confirmationTitle), 20f, 20f, 20f, 80f);
                CollectionWideLayout.Stretch(CollectionWideLayout.Rect(confirmationText), 20f, 114f, 20f, 126f);
                CollectionWideLayout.Band(CollectionWideLayout.Rect(cancelButton), 0f, .5f, 0f, 0f, 20f, 20f, -8f, 104f);
                CollectionWideLayout.Band(CollectionWideLayout.Rect(confirmButton), .5f, 1f, 0f, 0f, 8f, 20f, -20f, 104f);
                CollectionWideLayout.Label(confirmationTitle, 30f, 42f, TextAlignmentOptions.Center);
                CollectionWideLayout.Label(confirmationText, 28f, 36f, TextAlignmentOptions.MidlineLeft);
                CollectionWideLayout.ButtonLabel(cancelButton);
                CollectionWideLayout.ButtonLabel(confirmButton);
            }
            wideLayoutReady = true;
        }

        private void EquipRecommendedParty()
        {
            if (manager == null || equipment == null) return;
            Ask("パーティにおすすめ装備", "現在編成中の主人公と仲間におすすめ装備を割り当てます。\n他の個体の装備とロック・お気に入り装備は維持します。\n保存済みのプリセットは変更しません。",
                () =>
                {
                    equipment.EquipRecommendedParty(out string message);
                    Refresh(false);
                    SetMessage(message);
                });
        }

        private void UnequipParty()
        {
            if (manager == null || equipment == null) return;
            Ask("パーティの装備一括解除",
                "現在の主人公と仲間の装備を全て解除します。\nロック・お気に入りの装備も解除しますが、所持品と保護設定は残ります。\nファームと共通の個体は装備も共有します。保存済みプリセットは変更しません。",
                () =>
                {
                    equipment.UnequipParty(out string message);
                    Refresh(false);
                    SetMessage(message);
                });
        }

        private void Save()
        {
            if (manager == null) return;
            int slot = selectedSlot; string name = nameInput != null ? nameInput.text : string.Empty;
            Action action = () => { manager.SavePreset(slot, name, true, out string message); Refresh(true); SetMessage(message); };
            if (manager.IsSaved(slot)) Ask("上書き保存", "「" + manager.GetPreset(slot).name + "」を現在のパーティで上書きします。", action);
            else { manager.SavePreset(slot, name, false, out string message); Refresh(true); SetMessage(message); }
        }

        private void Apply()
        {
            if (manager == null) return;
            int slot = selectedSlot; var preset = manager.GetPreset(slot); if (preset == null) return;
            Ask("プリセットを呼び出す", "「" + preset.name + "」へ切り替えます。\nプレイヤーと仲間のスキル・装備も変更します。\n保存した装備を別の個体が使用中の場合は付け替えます。",
                () => { manager.ApplyPreset(slot, out string message); Refresh(false); SetMessage(message); });
        }

        private void Rename()
        {
            if (manager == null) return;
            manager.RenamePreset(selectedSlot, nameInput != null ? nameInput.text : string.Empty, out string message);
            Refresh(true); SetMessage(message);
        }

        private void Delete()
        {
            if (manager == null) return;
            int slot = selectedSlot; var preset = manager.GetPreset(slot); if (preset == null) return;
            Ask("プリセットを削除", "「" + preset.name + "」を削除します。\n所持モンスターや装備はそのまま残ります。",
                () => { manager.DeletePreset(slot, out string message); Refresh(true); SetMessage(message); });
        }

        private void Ask(string title, string text, Action action)
        {
            if (confirmationRoot == null) return;
            confirmationRevision = manager.Revision; confirmedAction = action;
            if (confirmationTitle != null) confirmationTitle.text = title;
            if (confirmationText != null) confirmationText.text = text;
            confirmationRoot.SetActive(true); confirmationRoot.transform.SetAsLastSibling();
        }
        private void Confirm()
        {
            Action action = confirmedAction; int revision = confirmationRevision; CancelConfirmation();
            if (manager == null || revision != manager.Revision) { SetMessage("プリセットが更新されました。選び直してください。"); Refresh(true); return; }
            action?.Invoke();
        }
        private void CancelConfirmation() { confirmedAction = null; if (confirmationRoot != null) confirmationRoot.SetActive(false); }
        private void SetMessage(string text) { if (messageText != null) messageText.text = text; }
        public void Close() { CancelConfirmation(); opened = false; gameObject.SetActive(false); }
    }
}
