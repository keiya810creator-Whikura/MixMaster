using System;
using System.Collections.Generic;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class ConsumablePanelUI : MonoBehaviour
    {
        [SerializeField] private bool shopMode;
        [SerializeField] private Transform rowsRoot;
        [SerializeField] private ConsumableItemRowUI rowPrefab;
        [SerializeField] private Button closeButton;
        [SerializeField] private TMP_Text goldText, statusText, selectedText;
        [SerializeField] private TMP_Dropdown purchaseQuantityDropdown;
        [SerializeField] private Button[] shortcutAssignmentButtons = new Button[5];
        [SerializeField] private TMP_Text[] shortcutAssignmentTexts = new TMP_Text[5];
        [SerializeField] private ConsumableAutoUseControls hpAutoUse, mpAutoUse;
        private readonly List<ConsumableItemRowUI> rows = new List<ConsumableItemRowUI>();
        private readonly List<UnityAction> assignmentActions = new List<UnityAction>();
        private ConsumableManager manager;
        private GameManager game;
        private string selectedItemId;
        // Existing scene instances and the authored shop/inventory prefabs share
        // this responsive layout, without changing any serialized references.
        private RectTransform wideCard;
        private float layoutWidth = -1f, layoutHeight = -1f;
        public bool IsShop => shopMode;
        public event Action Closed;
        public static ConsumablePanelUI Find(bool shop)
        {
            foreach (var panel in FindObjectsByType<ConsumablePanelUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (panel.shopMode == shop && panel.gameObject.scene.IsValid()) return panel;
            return null;
        }
        private void Awake()
        {
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (purchaseQuantityDropdown != null)
            {
                purchaseQuantityDropdown.ClearOptions();
                purchaseQuantityDropdown.AddOptions(new List<string> { "1個ずつ購入", "10個ずつ購入", "100個ずつ購入" });
                purchaseQuantityDropdown.onValueChanged.AddListener(QuantityChanged);
            }
            for (int i = 0; i < shortcutAssignmentButtons.Length; i++)
            {
                int slot = i; UnityAction action = () => Assign(slot); assignmentActions.Add(action);
                if (shortcutAssignmentButtons[i] != null) shortcutAssignmentButtons[i].onClick.AddListener(action);
            }
        }
        private void OnEnable() { EnsureWideLayout(); Connect(); Refresh(); }
        private void LateUpdate()
        {
            if (wideCard != null && (Mathf.Abs(wideCard.rect.width - layoutWidth) > .5f ||
                Mathf.Abs(wideCard.rect.height - layoutHeight) > .5f))
                LayoutWidePanel();
        }
        private int lastCooldown = -1;
        private int lastLureSeconds = -1;
        private bool lastLureTown, lastLurePermanent;
        private void Update()
        {
            if (manager == null) { Connect(); Refresh(); return; }
            if (shopMode) return;
            if (Mathf.CeilToInt(manager.RecoveryCooldownRemaining) != lastCooldown) { Refresh(); return; }
            int seconds = Mathf.CeilToInt(manager.LureSecondsRemaining);
            bool town = manager.NormalLureInTown, permanent = manager.PermanentLureActive;
            if (seconds == lastLureSeconds && town == lastLureTown && permanent == lastLurePermanent) return;
            bool resized = (seconds > 0) != (lastLureSeconds > 0) || town != lastLureTown || permanent != lastLurePermanent;
            lastLureSeconds = seconds; lastLureTown = town; lastLurePermanent = permanent;
            foreach (var row in rows)
                if (row != null && row.gameObject.activeSelf) row.RefreshLureState(manager);
            if (resized) LayoutWidePanel();
        }
        private void OnDisable()
        {
            if (manager != null) manager.Changed -= Refresh;
            if (game != null) game.GoldChanged -= GoldChanged;
            manager = null; game = null; Closed?.Invoke();
        }
        private void OnDestroy()
        {
            if (closeButton != null) closeButton.onClick.RemoveListener(Close);
            if (purchaseQuantityDropdown != null) purchaseQuantityDropdown.onValueChanged.RemoveListener(QuantityChanged);
            for (int i = 0; i < assignmentActions.Count; i++)
                if (shortcutAssignmentButtons[i] != null) shortcutAssignmentButtons[i].onClick.RemoveListener(assignmentActions[i]);
        }
        private void Connect()
        {
            if (manager == null)
            {
                manager = ConsumableManager.Instance;
                if (manager != null) manager.Changed += Refresh;
            }
            if (game == null) { game = GameManager.Instance; if (game != null) game.GoldChanged += GoldChanged; }
        }
        public void Show()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Connect();
            Refresh();
            MenuTutorialPanelUI.ShowOnce(shopMode ? MenuTutorialId.ConsumableShop : MenuTutorialId.ConsumableInventory, transform);
        }
        public void Close()
        {
            GameAudio.Play(SoundCue.Back);
            gameObject.SetActive(false);
        }
        private int PurchaseQuantity => purchaseQuantityDropdown == null || purchaseQuantityDropdown.value == 0
            ? 1 : purchaseQuantityDropdown.value == 1 ? 10 : 100;
        private void QuantityChanged(int value) => Refresh();
        private void GoldChanged(long value) => Refresh();
        public void Refresh()
        {
            lastCooldown = manager != null ? Mathf.CeilToInt(manager.RecoveryCooldownRemaining) : 0;
            lastLureSeconds = manager != null ? Mathf.CeilToInt(manager.LureSecondsRemaining) : 0;
            lastLureTown = manager != null && manager.NormalLureInTown;
            lastLurePermanent = manager != null && manager.PermanentLureActive;
            if (goldText != null) goldText.text = "所持ゴールド " + (game != null ? game.Gold : 0L).ToString("N0") + " G";
            if (manager == null || manager.Catalog == null || manager.Catalog.items == null || rowsRoot == null || rowPrefab == null)
            {
                LayoutWidePanel();
                return;
            }
            int index = 0;
            foreach (ConsumableDefinition item in manager.Catalog.items)
            {
                if (item == null || string.IsNullOrEmpty(item.itemId) ||
                    (item.IsUnlimited && (shopMode || manager.UsableQuantity(item) == 0L))) continue;
                if (rows.Count <= index) rows.Add(Instantiate(rowPrefab, rowsRoot));
                var row = rows[index++]; row.gameObject.SetActive(true);
                string id = item.itemId; int amount = PurchaseQuantity;
                long price = ConsumableManager.PurchasePrice(item);
                bool canBuy = game != null && price >= 0 && price <= long.MaxValue / amount &&
                    game.Gold >= price * amount && manager.Quantity(id) <= long.MaxValue - amount;
                row.Bind(item, manager.UsableQuantity(item), shopMode, amount, canBuy,
                    () => Act(id), () => Select(id), shopMode ? 0f : manager.CooldownRemaining(id));
                row.RefreshLureState(manager);
            }
            for (int i = index; i < rows.Count; i++) rows[i].gameObject.SetActive(false);
            if (hpAutoUse != null) hpAutoUse.Bind(manager);
            if (mpAutoUse != null) mpAutoUse.Bind(manager);
            ConsumableDefinition selected = manager.Catalog.Get(selectedItemId);
            if (selectedText != null) selectedText.text = selected == null ? "アイテムの「登録」を押して枠を選択" : "登録するアイテム：" + selected.displayName + "（同じ枠で解除）";
            for (int i = 0; i < shortcutAssignmentTexts.Length && i < ConsumableManager.ShortcutCount; i++)
            {
                ConsumableDefinition assigned = manager.Catalog.Get(manager.Shortcut(i));
                if (shortcutAssignmentTexts[i] != null) shortcutAssignmentTexts[i].text = (i + 1) + "：" + (assigned != null ? assigned.displayName : "未登録");
            }
            LayoutWidePanel();
        }

        private void EnsureWideLayout()
        {
            if (wideCard != null) return;
            var card = closeButton != null ? closeButton.transform.parent as RectTransform : null;
            if (card == null) card = transform.Find("Card") as RectTransform;
            if (card == null || card == transform) return;
            // The full-screen dim background remains outside the safe frame.
            // If the screen already has one, reuse it and never double inset.
            SafeAreaLayout safe = card.parent != null ? card.parent.GetComponent<SafeAreaLayout>() : null;
            if (safe == null)
            {
                Transform oldParent = card.parent;
                int oldSibling = card.GetSiblingIndex();
                var frame = new GameObject("SafeArea", typeof(RectTransform));
                frame.layer = card.gameObject.layer;
                var rect = (RectTransform)frame.transform;
                rect.SetParent(oldParent, false);
                rect.SetSiblingIndex(oldSibling);
                MonsterInventoryLayout.Stretch(rect, 0f, 0f, 0f, 0f);
                card.SetParent(rect, false);
                safe = frame.AddComponent<SafeAreaLayout>();
            }
            safe.Apply();
            MonsterInventoryLayout.Stretch(card, 8f, 12f, 8f, 12f);
            wideCard = card;
        }

        private static void BottomBand(RectTransform rect, float x, float bottom, float width, float height)
        {
            if (rect == null) return;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, bottom);
            rect.sizeDelta = new Vector2(Mathf.Max(1f, width), Mathf.Max(1f, height));
        }

        private static float BottomText(TMP_Text text, float x, float bottom, float width, float font, float minimum)
        {
            if (text == null) return 0f;
            MonsterInventoryLayout.Style(text, font, TextAlignmentOptions.MidlineLeft);
            float height = MonsterInventoryLayout.Measure(text, width, minimum);
            BottomBand(text.rectTransform, x, bottom, width, height);
            return height;
        }

        private void LayoutWidePanel()
        {
            if (wideCard == null) return;
            float width = wideCard.rect.width;
            float height = wideCard.rect.height;
            if (width < 300f || height < 300f) return;
            layoutWidth = width;
            layoutHeight = height;
            const float pad = 16f, gap = 12f, closeWidth = 144f;
            float inner = width - pad * 2f;
            float top = 12f;
            TMP_Text title = wideCard.Find("Title")?.GetComponent<TMP_Text>();
            float titleH = MonsterInventoryLayout.Text(title, pad, top, Mathf.Max(1f, inner - closeWidth - gap), 44f);
            float closeH = MonsterInventoryLayout.Button(closeButton, width - pad - closeWidth, top, closeWidth);
            top += Mathf.Max(72f, Mathf.Max(titleH, closeH)) + gap;
            top += MonsterInventoryLayout.Text(goldText, pad, top, inner, 36f) + gap;
            if (shopMode && purchaseQuantityDropdown != null)
                top += MonsterInventoryLayout.Dropdown(purchaseQuantityDropdown, pad, top,
                    Mathf.Min(inner, Mathf.Max(360f, inner * .56f))) + gap;

            // Keep status/options fixed at the bottom, and give the item list
            // all of the extra vertical space. The five shortcut slots share
            // the actual safe width and wrap their labels without shrinking.
            float bottom = 12f;
            bottom += BottomText(statusText, pad, bottom, inner, 32f, 74f) + gap;
            if (!shopMode)
            {
                TMP_Text hint = wideCard.Find("ShortcutHelp")?.GetComponent<TMP_Text>();
                bottom += BottomText(hint, pad, bottom, inner, 30f, 48f) + gap;
                if (shortcutAssignmentButtons.Length > 0)
                {
                    int count = shortcutAssignmentButtons.Length;
                    float slotWidth = Mathf.Max(1f, (inner - gap * (count - 1)) / count);
                    float slotHeight = 86f;
                    for (int i = 0; i < count; i++)
                    {
                        var label = i < shortcutAssignmentTexts.Length ? shortcutAssignmentTexts[i] : null;
                        if (label == null && shortcutAssignmentButtons[i] != null)
                            label = shortcutAssignmentButtons[i].GetComponentInChildren<TMP_Text>(true);
                        MonsterInventoryLayout.Style(label, 32f, TextAlignmentOptions.Center);
                        slotHeight = Mathf.Max(slotHeight, MonsterInventoryLayout.Measure(label, slotWidth - 16f, 62f) + 12f);
                        if (label != null) MonsterInventoryLayout.Stretch(label.rectTransform, 8f, 6f, 8f, 6f);
                    }
                    for (int i = 0; i < count; i++)
                        if (shortcutAssignmentButtons[i] != null)
                            BottomBand(shortcutAssignmentButtons[i].transform as RectTransform,
                                pad + i * (slotWidth + gap), bottom, slotWidth, slotHeight);
                    bottom += slotHeight + gap;
                }
                bottom += BottomText(selectedText, pad, bottom, inner, 32f, 52f) + gap;
                if (mpAutoUse != null)
                {
                    float block = mpAutoUse.LayoutWide(inner);
                    BottomBand(mpAutoUse.transform as RectTransform, pad, bottom, inner, block);
                    bottom += block + gap;
                }
                if (hpAutoUse != null)
                {
                    float block = hpAutoUse.LayoutWide(inner);
                    BottomBand(hpAutoUse.transform as RectTransform, pad, bottom, inner, block);
                    bottom += block + gap;
                }
            }
            var itemScroll = rowsRoot != null ? rowsRoot.GetComponentInParent<ScrollRect>(true) : null;
            if (itemScroll != null && itemScroll.transform.parent == wideCard)
            {
                MonsterInventoryLayout.Stretch((RectTransform)itemScroll.transform, pad, top, pad, bottom);
                float rowWidth = inner;
                if (rowsRoot.GetComponent<VerticalLayoutGroup>() is VerticalLayoutGroup layout)
                    rowWidth -= layout.padding.horizontal;
                foreach (var row in rows)
                    if (row != null && row.gameObject.activeSelf) row.LayoutWide(rowWidth, shopMode);
            }
        }

        private void Act(string id)
        {
            if (manager == null) return;
            string message;
            bool success = shopMode
                ? manager.TryPurchase(id, PurchaseQuantity, out message)
                : manager.TryUse(id, out message);
            if (!success) GameAudio.Play(SoundCue.Error);
            else if (shopMode) GameAudio.Play(SoundCue.Confirm);
            if (statusText != null) statusText.text = message;
            Refresh();
        }
        private void Select(string id) { selectedItemId = id; Refresh(); }
        private void Assign(int slot)
        {
            if (manager == null || string.IsNullOrEmpty(selectedItemId)) return;
            manager.SetShortcut(slot, manager.Shortcut(slot) == selectedItemId ? null : selectedItemId);
        }
    }
}
