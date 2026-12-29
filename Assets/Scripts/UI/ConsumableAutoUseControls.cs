using System.Collections.Generic;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    public sealed class ConsumableAutoUseControls : MonoBehaviour
    {
        [SerializeField] private ConsumableEffect effect;
        [SerializeField] private Toggle enabledToggle;
        [SerializeField] private TMP_Dropdown potionDropdown;
        [SerializeField] private Slider thresholdSlider;
        [SerializeField] private TMP_Text thresholdText;
        private ConsumableManager manager;
        private readonly List<string> ids = new List<string>();
        private void Awake()
        {
            if (enabledToggle != null) enabledToggle.onValueChanged.AddListener(ToggleChanged);
            if (potionDropdown != null) potionDropdown.onValueChanged.AddListener(PotionChanged);
            if (thresholdSlider != null)
            {
                thresholdSlider.minValue = 0; thresholdSlider.maxValue = 100; thresholdSlider.wholeNumbers = true;
                thresholdSlider.onValueChanged.AddListener(ThresholdChanged);
            }
        }
        private void OnDestroy()
        {
            if (enabledToggle != null) enabledToggle.onValueChanged.RemoveListener(ToggleChanged);
            if (potionDropdown != null) potionDropdown.onValueChanged.RemoveListener(PotionChanged);
            if (thresholdSlider != null) thresholdSlider.onValueChanged.RemoveListener(ThresholdChanged);
        }
        public void Bind(ConsumableManager value)
        {
            if (manager != value || ids.Count == 0)
            {
                manager = value; ids.Clear(); var names = new List<string>();
                if (manager != null && manager.Catalog != null && manager.Catalog.items != null)
                    foreach (var item in manager.Catalog.items)
                        if (item != null && item.effect == effect) { ids.Add(item.itemId); names.Add(item.displayName); }
                if (potionDropdown != null) { potionDropdown.ClearOptions(); potionDropdown.AddOptions(names); }
            }
            if (manager == null) return;
            ConsumableAutoUseRule rule = manager.AutoUseRule(effect);
            if (enabledToggle != null) enabledToggle.SetIsOnWithoutNotify(rule.enabled);
            if (potionDropdown != null) potionDropdown.SetValueWithoutNotify(Mathf.Max(0, ids.IndexOf(rule.itemId)));
            if (thresholdSlider != null) thresholdSlider.SetValueWithoutNotify(rule.thresholdPercent);
            if (thresholdText != null) thresholdText.text = (effect == ConsumableEffect.RestoreHp ? "HP" : "MP") +
                " " + rule.thresholdPercent + "％以下で自動使用";
        }
        // Keep the original controls and callbacks. Resize only their rects
        // inside the wide inventory card, including the dropdown's item labels.
        internal float LayoutWide(float width)
        {
            const float pad = 12f, gap = 12f, toggleSize = 58f;
            float inner = Mathf.Max(1f, width - pad * 2f);
            float labelHeight = MonsterInventoryLayout.Text(thresholdText, pad + toggleSize + gap,
                pad, Mathf.Max(1f, inner - toggleSize - gap), 34f);
            if (enabledToggle != null)
            {
                MonsterInventoryLayout.Place(enabledToggle.transform as RectTransform, pad, pad, toggleSize, toggleSize);
                if (enabledToggle.graphic != null && enabledToggle.graphic.transform != enabledToggle.transform)
                    MonsterInventoryLayout.Stretch(enabledToggle.graphic.rectTransform, 8f, 8f, 8f, 8f);
            }
            float y = pad + Mathf.Max(toggleSize, labelHeight) + gap;
            bool sideBySide = inner >= 600f;
            float potionWidth = sideBySide ? Mathf.Min(400f, inner * .45f) : inner;
            float dropdownHeight = MonsterInventoryLayout.Dropdown(potionDropdown, pad, y, potionWidth);
            if (thresholdSlider != null)
            {
                float sliderX = sideBySide ? pad + potionWidth + gap : pad;
                float sliderY = sideBySide ? y + Mathf.Max(0f, (dropdownHeight - 56f) * .5f) : y + dropdownHeight + gap;
                float sliderWidth = sideBySide ? inner - potionWidth - gap : inner;
                MonsterInventoryLayout.Place(thresholdSlider.transform as RectTransform, sliderX, sliderY,
                    Mathf.Max(1f, sliderWidth), 56f);
                if (thresholdSlider.handleRect != null)
                    thresholdSlider.handleRect.sizeDelta = new Vector2(36f, 52f);
                return Mathf.Max(y + dropdownHeight, sliderY + 56f) + pad;
            }
            return y + dropdownHeight + pad;
        }

        private void ToggleChanged(bool value) => Commit();
        private void PotionChanged(int value) => Commit();
        private void ThresholdChanged(float value) => Commit();
        private void Commit()
        {
            int index = potionDropdown != null ? potionDropdown.value : -1;
            if (manager == null || index < 0 || index >= ids.Count) return;
            manager.SetAutoUse(effect, enabledToggle != null && enabledToggle.isOn, ids[index],
                thresholdSlider != null ? Mathf.RoundToInt(thresholdSlider.value) : 50);
            Bind(manager);
        }
    }
}
