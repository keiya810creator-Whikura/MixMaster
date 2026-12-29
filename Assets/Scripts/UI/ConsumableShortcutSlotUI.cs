using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    public sealed class ConsumableShortcutSlotUI : MonoBehaviour
    {
        [SerializeField, Range(0, 4)] private int slotIndex;
        [SerializeField] private Button useButton;
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text quantityText, nameText;
        [SerializeField] private TMP_Text cooldownText;
        private ConsumableManager manager;
        private int lastCooldown = -1;
        private int lastLureSeconds = -1;
        private bool lastLureAvailable;
        private void Awake() { if (useButton != null) useButton.onClick.AddListener(Use); }
        private void OnEnable() { Connect(); Refresh(); }
        private void Update()
        {
            if (manager == null) { Connect(); Refresh(); return; }
            string id = manager.Shortcut(slotIndex);
            int seconds = Mathf.CeilToInt(manager.CooldownRemaining(id));
            ConsumableDefinition item = manager.Catalog != null ? manager.Catalog.Get(id) : null;
            bool lure = item != null && item.effect == ConsumableEffect.MonsterLure;
            int lureSeconds = lure ? Mathf.CeilToInt(manager.LureSecondsRemaining) : -1;
            bool lureAvailable = lure && manager.NormalLureNextAddition(item) > 0f;
            if (seconds != lastCooldown || lureSeconds != lastLureSeconds || lureAvailable != lastLureAvailable) Refresh();
        }
        private void OnDisable() { if (manager != null) manager.Changed -= Refresh; manager = null; }
        private void OnDestroy() { if (useButton != null) useButton.onClick.RemoveListener(Use); }
        private void Connect() { manager = ConsumableManager.Instance; if (manager != null) manager.Changed += Refresh; }
        private void Use()
        {
            if (manager != null && !manager.TryUse(manager.Shortcut(slotIndex), out _))
                GameAudio.Play(SoundCue.Error);
        }
        // Also upgrades existing unpacked scene slots without moving their layout.
        private void EnsureCooldownText()
        {
            if (cooldownText != null) return;
            Transform child = transform.Find("CooldownText");
            if (child != null) cooldownText = child.GetComponent<TMP_Text>();
            if (cooldownText != null) return;

            var overlay = new GameObject("CooldownText", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            overlay.transform.SetParent(transform, false);
            cooldownText = overlay.GetComponent<TMP_Text>();
            var rect = (RectTransform)overlay.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(4f, 4f);
            rect.offsetMax = new Vector2(-4f, -4f);
            cooldownText.font = nameText != null ? nameText.font : TMP_Settings.defaultFontAsset;
            cooldownText.fontSize = 72f;
            cooldownText.enableAutoSizing = true;
            cooldownText.fontSizeMin = 12f;
            cooldownText.fontSizeMax = 72f;
            cooldownText.fontStyle = FontStyles.Bold;
            cooldownText.alignment = TextAlignmentOptions.Center;
            cooldownText.textWrappingMode = TextWrappingModes.NoWrap;
            cooldownText.color = Color.white;
            cooldownText.raycastTarget = false;
        }

        public void Refresh()
        {
            string id = manager != null ? manager.Shortcut(slotIndex) : null;
            ConsumableDefinition item = manager != null && manager.Catalog != null ? manager.Catalog.Get(id) : null;
            long count = item != null ? manager.UsableQuantity(item) : 0;
            float cooldown = manager != null ? manager.CooldownRemaining(id) : 0f;
            lastCooldown = Mathf.CeilToInt(cooldown);
            bool lure = item != null && item.effect == ConsumableEffect.MonsterLure;
            lastLureSeconds = lure ? Mathf.CeilToInt(manager.LureSecondsRemaining) : -1;
            float next = lure ? manager.NormalLureNextAddition(item) : 0f;
            lastLureAvailable = lure && next > 0f;
            if (icon != null) { icon.sprite = item != null ? item.icon : null; icon.enabled = icon.sprite != null; }
            if (quantityText != null) quantityText.text = item == null ? "" : item.effect == ConsumableEffect.PermanentMonsterLure && count > 0
                ? (manager.PermanentLureActive ? "ON" : "OFF") : item.IsUnlimited && count > 0 ? "∞" : count.ToString("N0");
            if (nameText != null)
            {
                nameText.text = item == null ? "未登録" : item.displayName.Replace("回復ポーション", "");
                if (lure)
                    nameText.text = manager.PermanentLureActive ? "無限鈴ON"
                        : manager.NormalLureInTown ? "村：追加不可"
                        : manager.NormalLureLocked ? "上限：追加不可"
                        : next > 0f && next < ConsumableManager.LureDuration(item)
                            ? "上限まで＋" + next.ToString("0.##") + "秒" : nameText.text;
            }
            if (useButton != null) useButton.interactable = item != null && count > 0 && cooldown <= 0f &&
                (!lure || lastLureAvailable);
            EnsureCooldownText();
            bool showCooldown = item != null && (lastCooldown > 0 || lastLureSeconds > 0);
            cooldownText.text = lastLureSeconds > 0
                ? ConsumableManager.FormatLureTime(lastLureSeconds)
                : lastCooldown > 0 ? lastCooldown.ToString() : "";
            cooldownText.gameObject.SetActive(showCooldown);
            if (showCooldown) cooldownText.transform.SetAsLastSibling();
        }
    }
}
