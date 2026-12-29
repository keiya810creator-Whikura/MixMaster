using System;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    public sealed class ConsumableItemRowUI : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text nameText, descriptionText, quantityText, priceText, actionText;
        [SerializeField] private Button actionButton, shortcutButton;
        private Action action, select;
        private ConsumableDefinition boundItem;
        private long boundOwned;
        private bool boundShop;
        private void Awake()
        {
            if (actionButton != null) actionButton.onClick.AddListener(Act);
            if (shortcutButton != null) shortcutButton.onClick.AddListener(Select);
        }
        private void OnDestroy()
        {
            if (actionButton != null) actionButton.onClick.RemoveListener(Act);
            if (shortcutButton != null) shortcutButton.onClick.RemoveListener(Select);
        }
        // Called from the safe-area panel after binding and on width changes.
        // Reflow the old prefab instead of shrinking text into its fixed slots.
        internal void LayoutWide(float width, bool shop)
        {
            if (width <= 0f) return;
            const float pad = 12f, gap = 10f, portrait = 120f;
            bool sideActions = width >= 680f;
            float buttonWidth = sideActions ? Mathf.Min(220f, width * .24f) : 0f;
            float textX = pad + portrait + gap;
            float textWidth = Mathf.Max(1f, width - textX - pad - (sideActions ? buttonWidth + gap : 0f));
            if (icon != null)
            {
                icon.preserveAspect = true;
                MonsterInventoryLayout.Place(icon.rectTransform, pad, pad, portrait, portrait);
            }
            float y = pad;
            y += MonsterInventoryLayout.Text(nameText, textX, y, textWidth, 36f) + 4f;
            y += MonsterInventoryLayout.Text(descriptionText, textX, y, textWidth, 32f) + 4f;
            if (shop && priceText != null && quantityText != null && textWidth >= 480f)
            {
                float quantityWidth = (textWidth - gap) * .5f;
                MonsterInventoryLayout.Style(quantityText, 32f, TextAlignmentOptions.TopLeft);
                MonsterInventoryLayout.Style(priceText, 32f, TextAlignmentOptions.TopLeft);
                float q = MonsterInventoryLayout.Measure(quantityText, quantityWidth, 46f);
                float p = MonsterInventoryLayout.Measure(priceText, textWidth - quantityWidth - gap, 46f);
                if (q <= 46f && p <= 46f)
                {
                    MonsterInventoryLayout.Place(quantityText.rectTransform, textX, y, quantityWidth, q);
                    MonsterInventoryLayout.Place(priceText.rectTransform, textX + quantityWidth + gap, y, textWidth - quantityWidth - gap, p);
                    y += Mathf.Max(q, p);
                }
                else
                {
                    y += MonsterInventoryLayout.Text(quantityText, textX, y, textWidth, 32f) + 4f;
                    y += MonsterInventoryLayout.Text(priceText, textX, y, textWidth, 32f);
                }
            }
            else
            {
                y += MonsterInventoryLayout.Text(quantityText, textX, y, textWidth, 32f);
                if (shop) y += MonsterInventoryLayout.Text(priceText, textX, y + 4f, textWidth, 32f) + 4f;
            }
            float bottom = Mathf.Max(y, pad + portrait);
            if (sideActions)
            {
                float buttonX = width - pad - buttonWidth;
                float by = pad;
                by += MonsterInventoryLayout.Button(actionButton, buttonX, by, buttonWidth) + gap;
                if (!shop) by += MonsterInventoryLayout.Button(shortcutButton, buttonX, by, buttonWidth) + gap;
                bottom = Mathf.Max(bottom, by);
            }
            else
            {
                // On unusual narrow layouts the actions move below the item.
                float w = Mathf.Max(1f, (width - pad * 2f - (shop ? 0f : gap)) / (shop ? 1f : 2f));
                float by = bottom + gap;
                float a = MonsterInventoryLayout.Button(actionButton, pad, by, w);
                float b = shop ? 0f : MonsterInventoryLayout.Button(shortcutButton, pad + w + gap, by, w);
                bottom = by + Mathf.Max(a, b);
            }
            float rowHeight = Mathf.Ceil(bottom + pad);
            var element = GetComponent<LayoutElement>();
            if (element != null)
            {
                element.minHeight = rowHeight;
                element.preferredHeight = rowHeight;
            }
        }

        private void Act() => action?.Invoke();
        private void Select() => select?.Invoke();
        public void Bind(ConsumableDefinition item, long owned, bool shop, int amount, bool canBuy, Action onAction, Action onSelect, float cooldownRemaining = 0f)
        {
            action = onAction; select = onSelect;
            boundItem = item; boundOwned = owned; boundShop = shop;
            if (icon != null) { icon.sprite = item.icon; icon.enabled = item.icon != null; }
            if (nameText != null) nameText.text = item.displayName;
            if (descriptionText != null) descriptionText.text = item.Description;
            if (quantityText != null) quantityText.text = item.IsUnlimited ? "無制限" : "所持 " + owned.ToString("N0") + "個";
            long price = ConsumableManager.PurchasePrice(item);
            if (priceText != null) priceText.text = shop
                ? price < 0 ? "価格未設定" : price.ToString("N0") + " G / 個" : "";
            if (actionText != null) actionText.text = shop ? amount + "個購入" : cooldownRemaining > 0f ? Mathf.CeilToInt(cooldownRemaining).ToString() : item.effect == ConsumableEffect.PermanentMonsterLure ? "切替" : item.IsFreeKeyItem ? "開く" : "使用";
            if (actionButton != null) actionButton.interactable = shop ? canBuy : owned > 0 && cooldownRemaining <= 0f;
            if (shortcutButton != null) shortcutButton.gameObject.SetActive(!shop);
        }

        // Refresh just the finite bell row each second, not the whole inventory.
        internal void RefreshLureState(ConsumableManager manager)
        {
            if (boundShop || manager == null || boundItem == null ||
                boundItem.effect != ConsumableEffect.MonsterLure) return;
            float remaining = manager.LureSecondsRemaining;
            float next = manager.NormalLureNextAddition(boundItem);
            bool partial = next > 0f && next < ConsumableManager.LureDuration(boundItem);
            string state = manager.PermanentLureActive ? "無制限の鈴が有効な間は追加不可"
                : manager.NormalLureInTown ? "村では追加不可"
                : manager.NormalLureLocked ? "上限到達：効果終了まで追加不可"
                : next > 0f ? "次の1個で＋" + next.ToString("0.##") + "秒" +
                    (partial ? "（上限まで）" : "") : "使用できません";
            if (descriptionText != null)
                descriptionText.text = boundItem.Description + "\n残り " +
                    ConsumableManager.FormatLureTime(remaining) + "　累計 " +
                    ConsumableManager.FormatLureTime(manager.LureAllocatedSeconds) + "/10:00\n" + state;
            if (actionText != null) actionText.text = next <= 0f ? "追加不可"
                : partial ? "上限まで追加" : remaining > 0f ? "追加" : "使用";
            if (actionButton != null) actionButton.interactable = boundOwned > 0 && next > 0f;
        }
    }
}
