using MixMaster.Core;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MixMaster.UI
{
    public sealed class ReleaseEventDeepLink : MonoBehaviour
    {
        private const string EventUrl = "mixtamer://event/release-breeding";
        private GameObject panel;
        private bool showNotice;
        private float automaticNoticeAt = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            var host = new GameObject(nameof(ReleaseEventDeepLink));
            DontDestroyOnLoad(host);
            host.AddComponent<ReleaseEventDeepLink>();
        }

        private void OnEnable()
        {
            Application.deepLinkActivated += OpenFromUrl;
            OpenFromUrl(Application.absoluteURL);
        }

        private void OnDisable() => Application.deepLinkActivated -= OpenFromUrl;

        private void OpenFromUrl(string url)
        {
            if (string.Equals(url, EventUrl, StringComparison.OrdinalIgnoreCase))
                showNotice = true;
        }

        private void LateUpdate()
        {
            // The canvas may not exist yet when iOS delivers the URL or the persisted gift.
            if (panel != null && panel.activeInHierarchy) return;
            var purchases = PurchaseManager.Instance;
            bool pendingGift = purchases != null && purchases.HasReleaseGiftNotice;
            if (!showNotice && !pendingGift) return;

            var scene = SceneManager.GetActiveScene();
            if (!showNotice && pendingGift)
            {
                if (GameManagersBootstrap.IsTitleScene(scene)) return;
                // Give the first-launch tutorial a chance to open before presenting the receipt.
                if (automaticNoticeAt < 0f) automaticNoticeAt = Time.unscaledTime + 1f;
                if (Time.unscaledTime < automaticNoticeAt) return;
            }
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || !canvas.isActiveAndEnabled ||
                    canvas.renderMode == RenderMode.WorldSpace || canvas.gameObject.scene != scene)
                    continue;

                var safeArea = canvas.transform.Find("SafeArea") ?? canvas.transform.Find("SafeAreaHUD");
                if (safeArea == null && canvas.name != "Canvas" && canvas.name != "Cacvas" &&
                    canvas.name != "TitleCanvas") continue;

                if (!showNotice && canvas.GetComponentInChildren<MenuTutorialPanelUI>() is MenuTutorialPanelUI tutorial &&
                    tutorial.isActiveAndEnabled) continue;
                if (panel != null) Destroy(panel);
                CreatePanel(safeArea != null && safeArea.gameObject.activeInHierarchy ? safeArea : canvas.transform,
                    canvas.GetComponentInChildren<TMP_Text>(true)?.font, pendingGift);
                if (pendingGift) purchases.AcknowledgeReleaseGiftNotice();
                automaticNoticeAt = -1f;
                return;
            }
        }

        private void CreatePanel(Transform parent, TMP_FontAsset font, bool receivedGift)
        {
            panel = new GameObject("ReleaseEventNotice", typeof(RectTransform), typeof(Canvas),
                typeof(GraphicRaycaster), typeof(Image));
            panel.transform.SetParent(parent, false);
            panel.transform.SetAsLastSibling();
            InventoryUiFactory.Stretch((RectTransform)panel.transform);
            var canvas = panel.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 900;
            panel.GetComponent<Image>().color = new Color(0.02f, 0.035f, 0.06f, 0.84f);

            var card = new GameObject("Card", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(panel.transform, false);
            SetBounds((RectTransform)card.transform, .08f, .28f, .92f, .72f);
            card.GetComponent<Image>().color = new Color(.10f, .15f, .22f);

            var title = InventoryUiFactory.Text(card.transform, "Title", "リリース記念配合イベント",
                Vector2.zero, Vector2.zero, 48f);
            title.fontStyle = FontStyles.Bold;
            title.color = new Color(1f, .84f, .50f);
            SetBounds(title.rectTransform, .07f, .73f, .93f, .95f);

            var body = InventoryUiFactory.Text(card.transform, "Details",
                (receivedGift ? "リリースボーナスを受け取りました。\n\n" : "このセーブで一度だけ受け取れます。\n\n") +
                $"親を失わない護符 ＋{PurchaseManager.InitialReleaseGiftCharms}個\n" +
                (PurchaseManager.ReleaseBreedingEventEnabled
                    ? $"配合成功率 ＋{PurchaseManager.InitialReleaseBreedingBonus}%（イベント期間中のみ）\n"
                    : "") +
                "\n配合は村の配合屋で行えます。",
                Vector2.zero, Vector2.zero, 32f);
            SetBounds(body.rectTransform, .08f, .23f, .92f, .72f);

            var close = InventoryUiFactory.Button(card.transform, "Close", "閉じる", Vector2.zero, Vector2.zero);
            SetBounds((RectTransform)close.transform, .22f, .06f, .78f, .20f);
            var closeLabel = close.GetComponentInChildren<TMP_Text>();
            closeLabel.fontSizeMax = 30f;
            foreach (var label in new[] { title, body, closeLabel })
            {
                if (font != null) label.font = font;
                label.alignment = TextAlignmentOptions.Center;
                label.fontSizeMin = 14f;
            }
            close.onClick.AddListener(Close);
            close.Select();
        }

        private void Close()
        {
            showNotice = false;
            Destroy(panel);
            panel = null;
        }

        private static void SetBounds(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = new Vector2(left, bottom);
            rect.anchorMax = new Vector2(right, top);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
