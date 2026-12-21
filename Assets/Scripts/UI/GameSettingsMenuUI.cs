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
        private RewardedAdManager adPrivacyManager;
        private TMP_Text privacyFeedback;
        private string defaultPrivacyFeedback;
        private Vector2 privacyRowTopLeft, privacyRowSize;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        private Button offlineNotificationButton;
        private TMP_Text offlineNotificationLabel;
        private bool notificationRequestPending;
#endif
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
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            EnsureOfflineNotificationEntry();
#endif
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
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (offlineNotificationButton != null)
                offlineNotificationButton.onClick.RemoveListener(ToggleOfflineNotification);
#endif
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
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            RefreshOfflineNotification();
#endif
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
            adPrivacyButton = CreatePrivacyButton("AdPrivacyOptions", "広告のプライバシー設定");
            adPrivacyButton.onClick.AddListener(ShowAdPrivacyOptions);
            RefreshPrivacyEntries();
        }

        private Button CreatePrivacyButton(string entryName, string caption)
        {
            var template = contactButton != null ? contactButton : otherButton;
            var button = template != null
                ? Instantiate(template, selectionRoot.transform, false)
                : InventoryUiFactory.Button(selectionRoot.transform, entryName, caption, privacyRowTopLeft, privacyRowSize);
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
            if (privacyPolicyButton == null || adPrivacyButton == null) return;
            bool showAdOptions = adPrivacyManager != null && adPrivacyManager.IsPrivacyOptionsRequired;
            adPrivacyButton.gameObject.SetActive(showAdOptions);
            const float gap = 12f;
            float contactWidth = contactButton != null
                ? privacyRowSize.x * (showAdOptions ? .25f : .44f) : 0f;
            float restWidth = privacyRowSize.x - (contactButton != null ? contactWidth + gap : 0f);
            float policyWidth = showAdOptions ? (restWidth - gap) * .5f : restWidth;
            float x = privacyRowTopLeft.x;
            if (contactButton != null)
            {
                InventoryUiFactory.TopLeft((RectTransform)contactButton.transform, privacyRowTopLeft,
                    new Vector2(contactWidth, privacyRowSize.y));
                x += contactWidth + gap;
            }
            InventoryUiFactory.TopLeft((RectTransform)privacyPolicyButton.transform,
                new Vector2(x, privacyRowTopLeft.y), new Vector2(policyWidth, privacyRowSize.y));
            if (showAdOptions)
                InventoryUiFactory.TopLeft((RectTransform)adPrivacyButton.transform,
                    new Vector2(x + policyWidth + gap, privacyRowTopLeft.y),
                    new Vector2(restWidth - policyWidth - gap, privacyRowSize.y));
        }

        private void UnsubscribeAdPrivacy()
        {
            if (adPrivacyManager != null) adPrivacyManager.PrivacyOptionsChanged -= RefreshPrivacyEntries;
            adPrivacyManager = null;
        }

        private void ShowPrivacyPolicy() => Application.OpenURL(PrivacyPolicyUrl);

        private void ShowAdPrivacyOptions()
        {
            var manager = adPrivacyManager;
            if (manager == null) return;
            if (!manager.TryShowPrivacyOptions(error =>
                {
                    if (this == null || !opened) return;
                    if (privacyFeedback != null) privacyFeedback.text = error ?? defaultPrivacyFeedback;
                    RefreshPrivacyEntries();
                }, out string message) && privacyFeedback != null)
                privacyFeedback.text = message;
        }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        private void EnsureOfflineNotificationEntry()
        {
            if (selectionRoot == null) return;
            offlineNotificationButton = CreatePrivacyButton("OfflineNotification", "オフライン報酬の通知");
            // Reuse the existing shop row so the whole control stays inside the 1540px card.
            var shop = purchaseButton != null ? purchaseButton.transform as RectTransform : null;
            if (shop != null)
            {
                float top = shop.anchoredPosition.y;
                float height = shop.sizeDelta.y;
                InventoryUiFactory.TopLeft(shop, new Vector2(28f, top), new Vector2(430f, height));
                InventoryUiFactory.TopLeft((RectTransform)offlineNotificationButton.transform,
                    new Vector2(470f, top), new Vector2(502f, height));
            }
            else
            {
                InventoryUiFactory.TopLeft((RectTransform)offlineNotificationButton.transform,
                    new Vector2(28f, -1262f), new Vector2(944f, 120f));
            }
            offlineNotificationLabel = offlineNotificationButton.GetComponentInChildren<TMP_Text>(true);
            offlineNotificationButton.onClick.AddListener(ToggleOfflineNotification);
            RefreshOfflineNotification();
        }

        private void ToggleOfflineNotification()
        {
            if (notificationRequestPending) return;
            if (OfflineRewardNotification.Enabled)
            {
                OfflineRewardNotification.Disable();
                RefreshOfflineNotification();
                return;
            }

            var manager = FindFirstObjectByType<OfflineRewardManager>();
            if (manager == null || !manager.IsReady) return;
            notificationRequestPending = true;
            RefreshOfflineNotification();
            // The persistent manager owns the request so closing Settings does not abandon it.
            manager.StartCoroutine(OfflineRewardNotification.RequestPermission(allowed =>
            {
                if (this == null) return;
                notificationRequestPending = false;
                RefreshOfflineNotification(!allowed);
            }));
        }

        private void RefreshOfflineNotification(bool denied = false)
        {
            if (offlineNotificationButton == null || offlineNotificationLabel == null) return;
            offlineNotificationButton.interactable = !notificationRequestPending;
            offlineNotificationLabel.text = notificationRequestPending ? "通知の許可を確認中…"
                : OfflineRewardNotification.Enabled ? "オフライン報酬の通知：ON"
                : denied ? "オフライン報酬の通知：OFF（端末設定で許可）"
                : "オフライン報酬の通知：OFF";
        }
#endif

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
