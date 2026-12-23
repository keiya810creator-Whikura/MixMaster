using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class GameSettingsMenuUI : MonoBehaviour
    {
        public const string ResourcePath = "UI/Settings/GameSettingsMenu";
        private const string ContactUrl = "https://x.com/Fireball_srash";
        private const string PrivacyPolicyUrl = "https://keiya810creator-whikura.github.io/MixMaster/privacy/";
        private const string MusicCredit = "楽曲提供：魔王魂　様";

        [SerializeField] private GameObject selectionRoot, otherSettingsRoot;
        [SerializeField, FormerlySerializedAs("placeholderRoot")] private GameObject creditsRoot;
        [SerializeField] private TMP_Text titleText, saveStatusText, creditsText;
        [SerializeField] private Button otherButton, creditsButton, contactButton, backButton, closeButton;
        [SerializeField, HideInInspector] private Button volumeButton;
        [SerializeField] private Toggle materialLogToggle, damageTextToggle, healingTextToggle, buffTextToggle,
            debuffTextToggle, skillEffectsToggle, attackRangeToggle;
        private DisplaySettingsManager settings;
        private Slider musicVolumeSlider, effectVolumeSlider;
        private TMP_Text musicVolumeText, effectVolumeText;
        [SerializeField] private Button recordsButton, goalsButton, helpButton;
        private Button privacyPolicyButton, adPrivacyButton;
        private GameObject privacyPage;
        private TMP_Text privacyPageFeedback;
        private RewardedAdManager adPrivacyManager;
        private TMP_Text privacyFeedback;
        private string defaultPrivacyFeedback;
        private Vector2 privacyRowTopLeft, privacyRowSize;
        [SerializeField] private Button offlineNotificationButton, offlineNotificationTestButton;
        private TMP_Text offlineNotificationLabel, offlineNotificationTestLabel;
        private bool notificationRequestPending;
        private GameGuidePanelUI guide;
        private bool opened;
        [SerializeField] private Button purchaseButton;
        [SerializeField] private Sprite purchaseProductFrame;
        private GameObject purchasePage;
        private TMP_Text purchaseStatus;
        private readonly Button[] productButtons = new Button[PurchaseManager.ProductIds.Length];
        private readonly TMP_Text[] productPrices = new TMP_Text[PurchaseManager.ProductIds.Length];
        private static readonly string[] ProductNames =
        {
            "広告削除", "常鳴りの魔寄せ鈴 ＋ 悠久の帰還翼",
            "配合のお守り ×5", "配合のお守り ×50"
        };

        private void Awake()
        {
            PrepareLegacySelection();
            EnsureGuideButtons();
            EnsurePurchaseEntry();
            EnsurePrivacyEntries();
            EnsureOfflineNotificationEntry();
            if (recordsButton != null) recordsButton.onClick.AddListener(ShowRecords);
            if (goalsButton != null) goalsButton.onClick.AddListener(ShowGoals);
            if (helpButton != null) helpButton.onClick.AddListener(ShowHelp);
            if (otherButton != null) otherButton.onClick.AddListener(ShowOther);
            if (creditsButton != null) creditsButton.onClick.AddListener(ShowCredits);
            if (contactButton != null) contactButton.onClick.AddListener(ShowContact);
            if (backButton != null) backButton.onClick.AddListener(Back);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (materialLogToggle != null) materialLogToggle.onValueChanged.AddListener(SetMaterialLog);
            if (damageTextToggle != null) damageTextToggle.onValueChanged.AddListener(SetDamageText);
            if (healingTextToggle != null) healingTextToggle.onValueChanged.AddListener(SetHealingText);
            if (buffTextToggle != null) buffTextToggle.onValueChanged.AddListener(SetBuffText);
            if (debuffTextToggle != null) debuffTextToggle.onValueChanged.AddListener(SetDebuffText);
            if (skillEffectsToggle != null) skillEffectsToggle.onValueChanged.AddListener(SetSkillEffects);
            if (attackRangeToggle != null) attackRangeToggle.onValueChanged.AddListener(SetAttackRange);
        }

        private void Start() { if (!opened) gameObject.SetActive(false); }
        private void OnDisable()
        {
            GameAudio.SaveVolume();
            if (PurchaseManager.Instance != null) PurchaseManager.Instance.Changed -= RefreshPurchases;
            Unsubscribe();
            UnsubscribeAdPrivacy();
            opened = false;
            if (guide != null) guide.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            Unsubscribe();
            UnsubscribeAdPrivacy();
            if (offlineNotificationButton != null)
                offlineNotificationButton.onClick.RemoveListener(ToggleOfflineNotification);
            if (offlineNotificationTestButton != null)
                offlineNotificationTestButton.onClick.RemoveListener(TestOfflineNotification);
            if (privacyPolicyButton != null) privacyPolicyButton.onClick.RemoveListener(ShowPrivacyPolicy);
            if (adPrivacyButton != null) adPrivacyButton.onClick.RemoveListener(ShowAdPrivacyOptions);
            if (purchaseButton != null) purchaseButton.onClick.RemoveListener(ShowPurchases);
            if (recordsButton != null) recordsButton.onClick.RemoveListener(ShowRecords);
            if (goalsButton != null) goalsButton.onClick.RemoveListener(ShowGoals);
            if (helpButton != null) helpButton.onClick.RemoveListener(ShowHelp);
            if (otherButton != null) otherButton.onClick.RemoveListener(ShowOther);
            if (creditsButton != null) creditsButton.onClick.RemoveListener(ShowCredits);
            if (contactButton != null) contactButton.onClick.RemoveListener(ShowContact);
            if (backButton != null) backButton.onClick.RemoveListener(Back);
            if (closeButton != null) closeButton.onClick.RemoveListener(Close);
            if (materialLogToggle != null) materialLogToggle.onValueChanged.RemoveListener(SetMaterialLog);
            if (damageTextToggle != null) damageTextToggle.onValueChanged.RemoveListener(SetDamageText);
            if (healingTextToggle != null) healingTextToggle.onValueChanged.RemoveListener(SetHealingText);
            if (buffTextToggle != null) buffTextToggle.onValueChanged.RemoveListener(SetBuffText);
            if (debuffTextToggle != null) debuffTextToggle.onValueChanged.RemoveListener(SetDebuffText);
            if (skillEffectsToggle != null) skillEffectsToggle.onValueChanged.RemoveListener(SetSkillEffects);
            if (attackRangeToggle != null) attackRangeToggle.onValueChanged.RemoveListener(SetAttackRange);
        }

        public static GameSettingsMenuUI OpenDefault(Transform parent)
        {
            if (parent == null) return null;
            var menu = parent.GetComponentInChildren<GameSettingsMenuUI>(true);
            if (menu == null)
            {
                var prefab = Resources.Load<GameObject>(ResourcePath);
                if (prefab == null) { Debug.LogWarning("[GameSettings] GameSettingsMenu.prefabが見つかりません。"); return null; }
                menu = Instantiate(prefab, parent, false).GetComponent<GameSettingsMenuUI>();
            }
            if (menu != null) menu.Open();
            return menu;
        }

        public void Open()
        {
            gameObject.SetActive(true); transform.SetAsLastSibling(); opened = true;
            Unsubscribe(); settings = DisplaySettingsManager.Instance;
            if (settings != null) settings.Changed += Refresh;
            if (PurchaseManager.Instance != null)
            {
                PurchaseManager.Instance.Changed -= RefreshPurchases;
                PurchaseManager.Instance.Changed += RefreshPurchases;
            }
            UnsubscribeAdPrivacy();
            adPrivacyManager = RewardedAdManager.Instance;
            if (adPrivacyManager != null) adPrivacyManager.PrivacyOptionsChanged += RefreshPrivacyEntries;
            RefreshPrivacyEntries();
            if (privacyFeedback != null) privacyFeedback.text = defaultPrivacyFeedback;
            RefreshOfflineNotification();
            ShowNotificationStatus();
            ShowSelection(); Refresh();
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.Settings, selectionRoot != null ? selectionRoot.transform : transform);
        }

        private void Unsubscribe()
        {
            if (settings != null) settings.Changed -= Refresh;
            settings = null;
        }

        public void ShowSelection() { if (guide != null) guide.gameObject.SetActive(false); ShowPage("設定", selectionRoot); }
        private void ShowRecords() => ShowGuide(GameGuidePage.Records);
        private void ShowGoals() => ShowGuide(GameGuidePage.Goals);
        private void ShowHelp() => ShowGuide(GameGuidePage.Help);
        private void ShowGuide(GameGuidePage page)
        {
            guide = GameGuidePanelUI.OpenDefault(transform, page, ShowSelection);
        }
        private void PrepareLegacySelection()
        {
            if (selectionRoot != null)
            {
                Transform volume = volumeButton != null ? volumeButton.transform : selectionRoot.transform.Find("Volume");
                if (volume != null && volume.IsChildOf(selectionRoot.transform))
                    volume.gameObject.SetActive(false);
            }

            UpdateLegacyCaption(creditsButton, "クレジット");
            UpdateLegacyCaption(contactButton, "お問合せ");
        }

        private static void UpdateLegacyCaption(Button button, string caption)
        {
            var label = button != null ? button.GetComponentInChildren<TMP_Text>(true) : null;
            if (label != null && label.text == caption + "（未実装）")
                label.text = caption;
        }

        private void EnsureGuideButtons()
        {
            if (selectionRoot == null || otherButton == null || recordsButton != null && goalsButton != null && helpButton != null) return;
            Button Create(string name, string caption)
            {
                var existing = selectionRoot.transform.Find(name);
                var button = existing != null ? existing.GetComponent<Button>() : null;
                if (button == null)
                {
                    button = Instantiate(otherButton, selectionRoot.transform, false); button.name = name;
                    button.onClick = new Button.ButtonClickedEvent();
                }
                var label = button.GetComponentInChildren<TMP_Text>(true); if (label != null) label.text = caption;
                return button;
            }
            if (recordsButton == null) recordsButton = Create("Records", "プレイ記録・配合履歴");
            if (goalsButton == null) goalsButton = Create("Goals", "目標リスト");
            if (helpButton == null) helpButton = Create("Help", "ヘルプ");
            var buttons = new[] { otherButton, recordsButton, goalsButton, helpButton, creditsButton, contactButton };
            for (int i = 0; i < buttons.Length; i++) if (buttons[i] != null)
                InventoryUiFactory.TopLeft((RectTransform)buttons[i].transform, new Vector2(28, -232 - i * 180), new Vector2(944, 112));
        }

        private void EnsurePurchaseEntry()
        {
            if (selectionRoot == null) return;
            if (purchaseButton == null)
                purchaseButton = selectionRoot.transform.Find("Purchases")?.GetComponent<Button>();
            if (purchaseButton == null)
            {
                var prefab = Resources.Load<GameObject>(ResourcePath);
                var template = prefab != null ? prefab.GetComponent<GameSettingsMenuUI>()?.purchaseButton : null;
                if (template == null) return;
                purchaseButton = Instantiate(template, selectionRoot.transform, false);
                purchaseButton.name = template.name;
                if (selectionRoot.transform.Find("Information") is RectTransform information &&
                    Mathf.Approximately(information.anchoredPosition.y, -1320f))
                {
                    InventoryUiFactory.TopLeft(information, new Vector2(28, -1396), new Vector2(944, 100));
                }
            }
            purchaseButton.onClick.AddListener(ShowPurchases);
        }

        private void EnsurePrivacyEntries()
        {
            if (selectionRoot == null) return;

            privacyFeedback = selectionRoot.transform.Find("Information")?.GetComponent<TMP_Text>();
            if (privacyFeedback != null) defaultPrivacyFeedback = privacyFeedback.text;
            RectTransform source = contactButton != null ? contactButton.transform as RectTransform : null;
            // Use the existing contact row. This keeps the purchase button, safe area,
            // and lower status text in their original positions.
            privacyRowTopLeft = source != null ? source.anchoredPosition : new Vector2(28, -1132);
            privacyRowSize = source != null ? source.sizeDelta : new Vector2(944, 112);
            privacyPolicyButton = CreatePrivacyButton("PrivacyPolicy", "プライバシーポリシー");
            privacyPolicyButton.onClick.AddListener(ShowPrivacyPolicy);
            RefreshPrivacyEntries();
        }

        private Button CreatePrivacyButton(string entryName, string caption, Transform parent = null)
        {
            parent = parent != null ? parent : selectionRoot.transform;
            var template = contactButton != null ? contactButton : otherButton;
            var button = template != null
                ? Instantiate(template, parent, false)
                : InventoryUiFactory.Button(parent, entryName, caption, privacyRowTopLeft, privacyRowSize);
            button.name = entryName;
            button.onClick = new Button.ButtonClickedEvent();
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.text = caption;
                label.enableAutoSizing = true;
                label.fontSizeMin = 16f;
                label.fontSizeMax = 26f;
            }
            return button;
        }

        private void RefreshPrivacyEntries()
        {
            if (privacyPolicyButton == null) return;
            bool showAdOptions = adPrivacyManager != null && adPrivacyManager.IsPrivacyOptionsRequired;
            // Keep one privacy entry in Settings. Google UMP's consent-revision
            // form remains accessible inside it whenever the SDK requires it.
            var label = privacyPolicyButton.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
                label.text = showAdOptions ? "プライバシー設定" : "プライバシーポリシー";
            if (adPrivacyButton != null)
            {
                adPrivacyButton.gameObject.SetActive(showAdOptions);
                adPrivacyButton.interactable = showAdOptions;
            }
            const float gap = 12f;
            float contactWidth = contactButton != null ? privacyRowSize.x * .44f : 0f;
            float policyWidth = privacyRowSize.x - (contactButton != null ? contactWidth + gap : 0f);
            float x = privacyRowTopLeft.x;
            if (contactButton != null)
            {
                InventoryUiFactory.TopLeft((RectTransform)contactButton.transform, privacyRowTopLeft,
                    new Vector2(contactWidth, privacyRowSize.y));
                x += contactWidth + gap;
            }
            InventoryUiFactory.TopLeft((RectTransform)privacyPolicyButton.transform,
                new Vector2(x, privacyRowTopLeft.y), new Vector2(policyWidth, privacyRowSize.y));
        }

        private void UnsubscribeAdPrivacy()
        {
            if (adPrivacyManager != null) adPrivacyManager.PrivacyOptionsChanged -= RefreshPrivacyEntries;
            adPrivacyManager = null;
        }

        private void ShowPrivacyPolicy()
        {
            if (adPrivacyManager == null || !adPrivacyManager.IsPrivacyOptionsRequired)
            {
                Application.OpenURL(PrivacyPolicyUrl);
                return;
            }
            if (privacyPage == null)
            {
                privacyPage = new GameObject("PrivacyPage", typeof(RectTransform));
                privacyPage.transform.SetParent(selectionRoot.transform.parent, false);
                InventoryUiFactory.Stretch((RectTransform)privacyPage.transform);
                var policy = CreatePrivacyButton("PolicyLink", "プライバシーポリシー", privacyPage.transform);
                InventoryUiFactory.TopLeft((RectTransform)policy.transform, new Vector2(28, -250), new Vector2(944, 120));
                policy.onClick.AddListener(() => Application.OpenURL(PrivacyPolicyUrl));
                adPrivacyButton = CreatePrivacyButton("AdPrivacyOptions", "広告の同意設定", privacyPage.transform);
                InventoryUiFactory.TopLeft((RectTransform)adPrivacyButton.transform, new Vector2(28, -400), new Vector2(944, 120));
                adPrivacyButton.onClick.AddListener(ShowAdPrivacyOptions);
                privacyPageFeedback = InventoryUiFactory.Text(privacyPage.transform, "PrivacyFeedback",
                    "広告に関する同意を変更できます。", new Vector2(28, -550), new Vector2(944, 100), 24f);
                if (titleText != null) privacyPageFeedback.font = titleText.font;
            }
            RefreshPrivacyEntries();
            ShowPage("プライバシー", privacyPage);
        }

        private void ShowAdPrivacyOptions()
        {
            var manager = adPrivacyManager;
            if (manager == null) return;
            if (!manager.TryShowPrivacyOptions(error =>
                {
                    if (this == null || !opened) return;
                    if (privacyPageFeedback != null)
                        privacyPageFeedback.text = error ?? "広告に関する同意を変更できます。";
                    RefreshPrivacyEntries();
                }, out string message) && privacyPageFeedback != null)
                privacyPageFeedback.text = message;
        }

        private void EnsureOfflineNotificationEntry()
        {
            if (selectionRoot == null) return;
            // Authored in the current prefab for Edit/Play Mode; recover old
            // unpacked scenes at runtime without producing duplicate controls.
            if (offlineNotificationButton == null)
                offlineNotificationButton = selectionRoot.transform.Find("OfflineNotification")?.GetComponent<Button>();
            if (offlineNotificationButton == null)
                offlineNotificationButton = CreatePrivacyButton("OfflineNotification", "オフライン報酬の通知");
            if (offlineNotificationTestButton == null)
                offlineNotificationTestButton = selectionRoot.transform.Find("OfflineNotificationTest")?.GetComponent<Button>();
            if (offlineNotificationTestButton == null)
                offlineNotificationTestButton = CreatePrivacyButton("OfflineNotificationTest", "通知テスト");
            var shop = purchaseButton != null ? purchaseButton.transform as RectTransform : null;
            float top = shop != null ? shop.anchoredPosition.y : -1262f;
            float height = shop != null ? shop.sizeDelta.y : 120f;
            if (shop != null)
            {
                InventoryUiFactory.TopLeft(shop, new Vector2(28f, top), new Vector2(340f, height));
                FitNotificationLabel(purchaseButton, 30f);
            }
            InventoryUiFactory.TopLeft((RectTransform)offlineNotificationButton.transform,
                new Vector2(shop != null ? 380f : 28f, top), new Vector2(shop != null ? 432f : 784f, height));
            InventoryUiFactory.TopLeft((RectTransform)offlineNotificationTestButton.transform,
                new Vector2(824f, top), new Vector2(148f, height));
            offlineNotificationLabel = FitNotificationLabel(offlineNotificationButton, 26f);
            offlineNotificationTestLabel = FitNotificationLabel(offlineNotificationTestButton, 24f);
            offlineNotificationButton.onClick.AddListener(ToggleOfflineNotification);
            offlineNotificationTestButton.onClick.AddListener(TestOfflineNotification);
            RefreshOfflineNotification();
        }

        private static TMP_Text FitNotificationLabel(Button button, float maxSize)
        {
            var label = button != null ? button.GetComponentInChildren<TMP_Text>(true) : null;
            if (label == null) return null;
            label.enableAutoSizing = true;
            label.fontSizeMin = 16f;
            label.fontSizeMax = maxSize;
            var rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(10f, 12f);
            rect.offsetMax = new Vector2(-10f, -12f);
            return label;
        }

        private void ToggleOfflineNotification()
        {
            if (notificationRequestPending) return;
            if (OfflineRewardNotification.Enabled && OfflineRewardNotification.PermissionGranted)
            {
                OfflineRewardNotification.Disable();
                RefreshOfflineNotification();
                if (privacyFeedback != null) privacyFeedback.text = defaultPrivacyFeedback;
                return;
            }

            var manager = FindFirstObjectByType<OfflineRewardManager>();
            if (manager == null || !manager.IsReady)
            {
                if (privacyFeedback != null) privacyFeedback.text = "記録データを読み込み中です。";
                return;
            }
            notificationRequestPending = true;
            RefreshOfflineNotification();
            // The persistent manager owns the request so closing Settings does not abandon it.
            manager.StartCoroutine(OfflineRewardNotification.RequestPermission(allowed =>
            {
                if (this == null) return;
                notificationRequestPending = false;
                RefreshOfflineNotification(!allowed);
                if (allowed) ShowNotificationStatus();
                else if (privacyFeedback != null)
                    privacyFeedback.text = "端末の設定から通知を許可してください。";
            }));
        }

        private void TestOfflineNotification()
        {
            bool scheduled = OfflineRewardNotification.ScheduleTest();
            if (privacyFeedback != null)
                privacyFeedback.text = scheduled
                    ? "通知テストを10秒後に予約しました。"
                    : "端末の通知許可を確認してください。";
            RefreshOfflineNotification();
        }

        private void RefreshOfflineNotification(bool denied = false)
        {
            if (offlineNotificationButton == null || offlineNotificationLabel == null) return;
            bool permission = OfflineRewardNotification.PermissionGranted;
            bool enabled = OfflineRewardNotification.Enabled && permission;
            offlineNotificationButton.interactable = !notificationRequestPending;
            offlineNotificationLabel.text = notificationRequestPending ? "通知の許可を確認中…"
                : enabled ? "オフライン報酬の通知：ON"
                : denied || OfflineRewardNotification.Enabled && !permission
                    ? "通知：OFF（端末設定で許可）"
                    : "オフライン報酬の通知：OFF";
            if (!OfflineRewardNotification.NativeAvailable && !notificationRequestPending)
                offlineNotificationLabel.text += "（Editor）";
            if (offlineNotificationTestButton != null)
                offlineNotificationTestButton.interactable = !notificationRequestPending &&
                    enabled && OfflineRewardNotification.NativeAvailable;
            if (offlineNotificationTestLabel != null)
                offlineNotificationTestLabel.text = OfflineRewardNotification.NativeAvailable ? "通知テスト" : "実機テスト";
        }

        private void ShowNotificationStatus()
        {
            if (privacyFeedback == null || !OfflineRewardNotification.Enabled) return;
            var manager = FindFirstObjectByType<OfflineRewardManager>();
            if (!OfflineRewardNotification.PermissionGranted)
                privacyFeedback.text = "端末の設定から通知を許可してください。";
            else if (!OfflineRewardNotification.NativeAvailable)
                privacyFeedback.text = "Editorでは設定のみ確認できます。通知は実機でテストしてください。";
            else if (manager == null || !manager.IsReady ||
                (manager.LastCompletedProfile?.gains?.Count ?? 0) == 0)
                privacyFeedback.text = "3分間の記録を採用すると通知を予約できます。";
            else if (manager.IsInTestMode)
                privacyFeedback.text = "テストモードでは通常の6時間通知は予約されません。";
            else
            {
                double seconds = OfflineRewardRules.ReminderDelay(manager.PendingReward?.elapsedSeconds ?? 0d);
                privacyFeedback.text = seconds <= 0d ? "報酬が満杯です。受け取ると次回の通知を予約できます。"
                    : $"あと{System.Math.Ceiling(seconds / 60d):N0}分のオフライン時間で通知されます。";
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused || !opened) return;
            RefreshOfflineNotification();
            // iOS's notification authorization cache refreshes asynchronously
            // after coming back from the device settings screen.
            StartCoroutine(RefreshNotificationAfterFocus());
        }

        private System.Collections.IEnumerator RefreshNotificationAfterFocus()
        {
            yield return new WaitForSecondsRealtime(.5f);
            if (opened) RefreshOfflineNotification();
        }

        private void ShowPurchases()
        {
            if (purchasePage == null)
            {
                purchasePage = new GameObject("PurchasePage", typeof(RectTransform));
                purchasePage.transform.SetParent(selectionRoot.transform.parent, false);
                InventoryUiFactory.Stretch((RectTransform)purchasePage.transform);
                const string charmEffect = "配合1回につき1個消費。成功・失敗どちらでも両親を保護。";
                string[] descriptions =
                {
                    $"復活（街へ戻るまで{PlayerDeathManager.MaxContinues}回）・所持金を保つ帰還・配合成功率＋15%・放置報酬2倍を広告なしで利用。",
                    "鈴は敵の引き寄せをオン・オフ。翼は消費せず街へ帰還。",
                    charmEffect,
                    charmEffect
                };
                Sprite frame = purchaseProductFrame;
                if (frame == null && purchaseButton != null && purchaseButton.image != null)
                    frame = purchaseButton.image.sprite;
                for (int i = 0; i < productButtons.Length; i++)
                {
                    string productId = PurchaseManager.ProductIds[i];
                    float top = -225f - i * 212f;
                    var description = InventoryUiFactory.Text(purchasePage.transform, productId + "Description",
                        descriptions[i], new Vector2(28, top), new Vector2(944, 64), 33f);
                    MatchPurchaseFont(description);
                    var button = InventoryUiFactory.Button(purchasePage.transform, productId, ProductNames[i],
                        new Vector2(28, top - 72f), new Vector2(944, 128));
                    if (frame != null)
                    {
                        button.image.sprite = frame;
                        button.image.color = Color.white;
                    }

                    var colors = button.colors;
                    colors.highlightedColor = colors.selectedColor = new Color(1f, .95f, .82f);
                    colors.pressedColor = new Color(.86f, .75f, .60f);
                    colors.disabledColor = new Color(.75f, .75f, .75f, .85f);
                    button.colors = colors;
                    StyleProductLabel(button.GetComponentInChildren<TMP_Text>(true), .08f, .67f,
                        TextAlignmentOptions.MidlineLeft, new Color(1f, .96f, .85f));

                    var price = InventoryUiFactory.Text(button.transform, "Price", string.Empty,
                        Vector2.zero, Vector2.zero, 34f);
                    StyleProductLabel(price, .69f, .92f, TextAlignmentOptions.MidlineRight,
                        new Color(1f, .83f, .49f));

                    button.onClick.AddListener(() => PurchaseManager.Instance?.Buy(productId));
                    productButtons[i] = button;
                    productPrices[i] = price;
                }
                var restore = InventoryUiFactory.Button(purchasePage.transform, "RestorePurchases", "購入を復元",
                    new Vector2(28, -1100), new Vector2(944, 104));
                restore.onClick.AddListener(() => PurchaseManager.Instance?.RestorePurchases());
                MatchPurchaseFont(restore.GetComponentInChildren<TMP_Text>(true));
                purchaseStatus = InventoryUiFactory.Text(purchasePage.transform, "PurchaseStatus", "",
                    new Vector2(28, -1220), new Vector2(944, 130), 30f);
                MatchPurchaseFont(purchaseStatus);
            }

            ShowPage("ショップ", purchasePage);
            RefreshPurchases();
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.Purchases, purchasePage.transform);
        }

        private void StyleProductLabel(TMP_Text label, float left, float right,
            TextAlignmentOptions alignment, Color color)
        {
            MatchPurchaseFont(label);
            label.rectTransform.anchorMin = new Vector2(left, .16f);
            label.rectTransform.anchorMax = new Vector2(right, .84f);
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
            label.fontSize = label.fontSizeMax = 36f;
            label.fontSizeMin = 22f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = alignment;
            label.color = color;
        }

        private void MatchPurchaseFont(TMP_Text label)
        {
            if (label != null && titleText != null) label.font = titleText.font;
        }

        private void RefreshPurchases()
        {
            if (purchasePage == null || !purchasePage.activeInHierarchy) return;
            var purchases = PurchaseManager.Instance;
            for (int i = 0; i < productButtons.Length; i++)
            {
                string id = PurchaseManager.ProductIds[i];
                bool owned = purchases?.Owns(id) == true;
                string price = owned ? "購入済み" : purchases?.LocalPrice(id);
                productButtons[i].interactable = purchases?.CanBuy(id) == true;
                productPrices[i].text = string.IsNullOrEmpty(price) ? "価格未取得" : price;
            }
            purchaseStatus.text = (purchases?.Status ?? "ストアを利用できません。") +
                "\n配合のお守り " + (purchases?.Charms ?? 0L).ToString("N0") + "個";
        }

        public void ShowOther()
        {
            EnsureVolumeSliders();
            ShowPage("その他設定", otherSettingsRoot);
            Refresh();
            if (musicVolumeSlider == null || effectVolumeSlider == null) return;
            musicVolumeSlider.SetValueWithoutNotify(GameAudio.MusicVolume);
            effectVolumeSlider.SetValueWithoutNotify(GameAudio.EffectVolume);
            musicVolumeText.text = $"BGM  {GameAudio.MusicVolume}%";
            effectVolumeText.text = $"SE  {GameAudio.EffectVolume}%";
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.DisplayAndAudio, otherSettingsRoot.transform);
        }

        public void ShowVolume() => ShowOther();

        private void Back()
        {
            GameAudio.Play(SoundCue.Back);
            ShowSelection();
        }

        private void EnsureVolumeSliders()
        {
            if (otherSettingsRoot == null || musicVolumeSlider != null) return;
            Transform parent = otherSettingsRoot.transform;
            musicVolumeSlider = CreateVolumeSlider(parent, "BgmVolume", 28f, out musicVolumeText);
            effectVolumeSlider = CreateVolumeSlider(parent, "SeVolume", 512f, out effectVolumeText);

            musicVolumeSlider.onValueChanged.AddListener(value =>
            {
                GameAudio.SetMusicVolume(Mathf.RoundToInt(value));
                musicVolumeText.text = $"BGM  {GameAudio.MusicVolume}%";
            });
            effectVolumeSlider.onValueChanged.AddListener(value =>
            {
                GameAudio.SetEffectVolume(Mathf.RoundToInt(value));
                effectVolumeText.text = $"SE  {GameAudio.EffectVolume}%";
            });

            if (saveStatusText != null)
                InventoryUiFactory.TopLeft(saveStatusText.rectTransform, new Vector2(28f, -1390f), new Vector2(944f, 34f));
        }

        private Slider CreateVolumeSlider(Transform parent, string name, float x, out TMP_Text label)
        {
            label = InventoryUiFactory.Text(parent, name + "Label", string.Empty,
                new Vector2(x, -1290f), new Vector2(460f, 34f), 25f);
            if (titleText != null) label.font = titleText.font;

            var root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Slider));
            root.transform.SetParent(parent, false);
            var track = root.GetComponent<Image>();
            InventoryUiFactory.TopLeft(track.rectTransform, new Vector2(x, -1330f), new Vector2(460f, 46f));
            track.color = new Color(.11f, .15f, .21f);

            var fillArea = new GameObject("TrackArea", typeof(RectTransform));
            fillArea.transform.SetParent(root.transform, false);
            var trackArea = (RectTransform)fillArea.transform;
            InventoryUiFactory.Stretch(trackArea);
            trackArea.offsetMin = new Vector2(18f, 9f);
            trackArea.offsetMax = new Vector2(-18f, -9f);

            var fillObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(trackArea, false);
            var fill = fillObject.GetComponent<Image>();
            InventoryUiFactory.Stretch(fill.rectTransform);
            fill.color = new Color(.32f, .68f, .87f);
            fill.raycastTarget = false;

            var handleObject = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleObject.transform.SetParent(trackArea, false);
            var handle = handleObject.GetComponent<Image>();
            InventoryUiFactory.Stretch(handle.rectTransform);
            handle.rectTransform.sizeDelta = new Vector2(30f, 8f);
            handle.color = new Color(.9f, .96f, 1f);
            handle.raycastTarget = false;

            var slider = root.GetComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.maxValue = 100;
            slider.wholeNumbers = true;
            return slider;
        }
        public void ShowCredits()
        {
            if (creditsRoot == null) return;
            if (creditsText == null)
            {
                creditsText = creditsRoot.GetComponentInChildren<TMP_Text>(true);
                if (creditsText != null) creditsText.text = MusicCredit;
            }
            ShowPage("クレジット", creditsRoot);
        }

        public void ShowContact() => Application.OpenURL(ContactUrl);

        private void ShowPage(string title, GameObject page)
        {
            if (otherSettingsRoot != null && otherSettingsRoot.activeSelf && page != otherSettingsRoot)
                GameAudio.SaveVolume();
            if (purchasePage != null) purchasePage.SetActive(page == purchasePage);
            if (privacyPage != null) privacyPage.SetActive(page == privacyPage);
            if (selectionRoot != null) selectionRoot.SetActive(page == selectionRoot);
            if (otherSettingsRoot != null) otherSettingsRoot.SetActive(page == otherSettingsRoot);
            if (creditsRoot != null) creditsRoot.SetActive(page == creditsRoot);
            if (titleText != null) titleText.text = title;
            if (backButton != null) backButton.gameObject.SetActive(page != selectionRoot);
        }

        private void Refresh()
        {
            SetToggle(materialLogToggle, DisplayOption.MaterialLog);
            SetToggle(damageTextToggle, DisplayOption.DamageText);
            SetToggle(healingTextToggle, DisplayOption.HealingText);
            SetToggle(buffTextToggle, DisplayOption.BuffText);
            SetToggle(debuffTextToggle, DisplayOption.DebuffText);
            SetToggle(skillEffectsToggle, DisplayOption.SkillEffects);
            SetToggle(attackRangeToggle, DisplayOption.AttackRange);
            if (saveStatusText != null)
                saveStatusText.text = settings == null ? "設定を読み込めません。" : settings.SavePending
                    ? "設定は反映済みです。保存を再試行しています。" : "変更は自動で保存されます。";
        }

        private void SetToggle(Toggle toggle, DisplayOption option)
        {
            if (toggle == null) return;
            toggle.interactable = settings != null;
            toggle.SetIsOnWithoutNotify(DisplaySettingsManager.IsDisabled(option));
        }

        private void Set(DisplayOption option, bool disabled) { if (settings != null) settings.SetDisabled(option, disabled); }
        private void SetMaterialLog(bool value) => Set(DisplayOption.MaterialLog, value);
        private void SetDamageText(bool value) => Set(DisplayOption.DamageText, value);
        private void SetHealingText(bool value) => Set(DisplayOption.HealingText, value);
        private void SetBuffText(bool value) => Set(DisplayOption.BuffText, value);
        private void SetDebuffText(bool value) => Set(DisplayOption.DebuffText, value);
        private void SetSkillEffects(bool value) => Set(DisplayOption.SkillEffects, value);
        private void SetAttackRange(bool value) => Set(DisplayOption.AttackRange, value);
        public void Close()
        {
            GameAudio.Play(SoundCue.Back);
            gameObject.SetActive(false);
        }
    }
}
