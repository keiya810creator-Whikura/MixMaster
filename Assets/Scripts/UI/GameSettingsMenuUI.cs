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
        private const string DiscordUrl = "https://discord.gg/zBPrH2SU";
        private const string WikiUrl = "https://keiya810creator-whikura.github.io/MixMaster/wiki/";
        private const float CommunityRowY = -1250f;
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
        private Vector2 privacyRowTopLeft, privacyRowSize;
        [SerializeField] private Button offlineNotificationButton;
        [SerializeField] private TMP_Text offlineNotificationStatus;
        [SerializeField] private Button discordCommunityButton, strategyWikiButton;
        private TMP_Text offlineNotificationLabel;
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
            ConfigureSelectionLayout(selectionRoot != null ? selectionRoot.transform : null);
            EnsurePrivacyEntries();
            EnsureOfflineNotificationEntry();
            EnsureCommunityEntries();
            if (recordsButton != null) recordsButton.onClick.AddListener(ShowRecords);
            if (goalsButton != null) goalsButton.onClick.AddListener(ShowGoals);
            if (helpButton != null) helpButton.onClick.AddListener(ShowHelp);
            if (otherButton != null) otherButton.onClick.AddListener(ShowOther);
            if (creditsButton != null) creditsButton.onClick.AddListener(ShowCredits);
            if (contactButton != null) contactButton.onClick.AddListener(ShowContact);
            if (backButton != null) EdgeBackNavigation.Bind(backButton, transform, 10).onClick.AddListener(Back);
            if (closeButton != null) EdgeBackNavigation.Bind(closeButton, transform).onClick.AddListener(Close);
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
            if (discordCommunityButton != null) discordCommunityButton.onClick.RemoveListener(OpenDiscordCommunity);
            if (strategyWikiButton != null) strategyWikiButton.onClick.RemoveListener(OpenStrategyWiki);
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
            RefreshOfflineNotification();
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
        }

        // Keep the primary panel layout identical in authored and older scene menus.
        // Leave the bottom information row and the shared Back button unchanged.
        public static void ConfigureSelectionLayout(Transform parent)
        {
            if (parent == null) return;
            void Place(string name, float x, float y, float width, float height)
            {
                if (parent.Find(name) is RectTransform rect)
                    InventoryUiFactory.TopLeft(rect, new Vector2(x, y), new Vector2(width, height));
            }

            string[] rows = { "Other", "Records", "Goals", "Help", "Credits", "Contact" };
            for (int i = 0; i < rows.Length; i++)
                Place(rows[i], 28f, -232f - i * 150f, 944f, 112f);
            RestoreLegacyShopButton(parent.Find("Purchases")?.GetComponent<Button>());
            Place("Purchases", 140f, -1112f, 720f, 120f);
            Place("DiscordCommunity", 28f, CommunityRowY, 460f, 96f);
            Place("StrategyWiki", 512f, CommunityRowY, 460f, 96f);
            Place("Information", 28f, -1396f, 944f, 100f);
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

            RectTransform source = contactButton != null ? contactButton.transform as RectTransform : null;
            // Use the compact primary-panel contact row without touching the shop.
            privacyRowTopLeft = source != null ? source.anchoredPosition : new Vector2(28, -982);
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
            if (otherSettingsRoot == null) return;
            Transform parent = otherSettingsRoot.transform;
            // Recover the buttons on older, unpacked scenes as well as the
            // current prefab. In particular, migrate the previous shop row.
            Button FindOrCreate(Button assigned, string name, string caption)
            {
                // Prefer current authored children over stale scene overrides.
                var authored = parent.Find(name)?.GetComponent<Button>();
                var legacy = selectionRoot != null ? selectionRoot.transform.Find(name)?.GetComponent<Button>() : null;
                var button = authored != null ? authored : assigned != null ? assigned : legacy;
                if (legacy != null && legacy != button) legacy.gameObject.SetActive(false);
                if (assigned != null && assigned != button) assigned.gameObject.SetActive(false);
                if (button == null) button = CreatePrivacyButton(name, caption, parent);
                if (button.transform.parent != parent) button.transform.SetParent(parent, false);
                button.gameObject.SetActive(true);
                return button;
            }
            offlineNotificationButton = FindOrCreate(offlineNotificationButton, "OfflineNotification", "オフライン報酬の通知");
            // Do not expose the temporary test button in release UI. Old
            // unpacked settings objects can still contain the previous node.
            foreach (Transform page in new[] { parent, selectionRoot != null ? selectionRoot.transform : null })
            {
                if (page == null) continue;
                for (int i = 0; i < page.childCount; i++)
                {
                    Transform child = page.GetChild(i);
                    if (child.name == "OfflineNotificationTest") child.gameObject.SetActive(false);
                }
            }
            if (offlineNotificationStatus == null)
                offlineNotificationStatus = parent.Find("NotificationStatus")?.GetComponent<TMP_Text>();
            if (offlineNotificationStatus == null)
            {
                offlineNotificationStatus = InventoryUiFactory.Text(parent, "NotificationStatus", "通知は端末で許可すると利用できます。",
                    new Vector2(28f, -1108f), new Vector2(944f, 50f), 24f);
                if (titleText != null) offlineNotificationStatus.font = titleText.font;
            }
            ConfigureOfflineNotificationLayout(parent, purchaseButton, otherButton,
                offlineNotificationButton, offlineNotificationStatus);
            offlineNotificationLabel = offlineNotificationButton.GetComponentInChildren<TMP_Text>(true);
            offlineNotificationButton.onClick.AddListener(ToggleOfflineNotification);
            RefreshOfflineNotification();
        }

        // The authored resource prefab exposes the two buttons in Edit Mode.
        // Older unpacked menus get equivalent standard buttons at runtime.
        private void EnsureCommunityEntries()
        {
            if (selectionRoot == null) return;
            Transform parent = selectionRoot.transform;

            Button FindOrCreate(Button assigned, string name, string caption)
            {
                var authored = parent.Find(name)?.GetComponent<Button>();
                var legacy = otherSettingsRoot != null ? otherSettingsRoot.transform.Find(name)?.GetComponent<Button>() : null;
                var button = authored != null ? authored : assigned != null ? assigned : legacy;
                if (legacy != null && legacy != button) legacy.gameObject.SetActive(false);
                if (assigned != null && assigned != button) assigned.gameObject.SetActive(false);
                if (button == null)
                    button = CreatePrivacyButton(name, caption, parent);
                if (button.transform.parent != parent) button.transform.SetParent(parent, false);
                button.gameObject.SetActive(true);
                return button;
            }

            discordCommunityButton = FindOrCreate(discordCommunityButton, "DiscordCommunity", "Discord 公式コミュニティ");
            strategyWikiButton = FindOrCreate(strategyWikiButton, "StrategyWiki", "公式攻略Wiki");

            ConfigureCommunityButton(discordCommunityButton, "Discord 公式コミュニティ",
                28f, new Color32(88, 101, 242, 255), Color.white);
            ConfigureCommunityButton(strategyWikiButton, "公式攻略Wiki",
                512f, new Color32(230, 179, 77, 255), new Color32(28, 34, 48, 255));

            discordCommunityButton.onClick.RemoveListener(OpenDiscordCommunity);
            discordCommunityButton.onClick.AddListener(OpenDiscordCommunity);
            strategyWikiButton.onClick.RemoveListener(OpenStrategyWiki);
            strategyWikiButton.onClick.AddListener(OpenStrategyWiki);
        }

        private static void ConfigureCommunityButton(Button button, string caption, float x, Color background, Color foreground)
        {
            if (button == null) return;
            InventoryUiFactory.TopLeft((RectTransform)button.transform, new Vector2(x, CommunityRowY), new Vector2(460f, 96f));
            var image = button.GetComponent<Image>();
            if (image != null)
            {
                // Retain the standard Settings button shape, not the Shop artwork.
                image.sprite = null;
                image.overrideSprite = null;
                image.type = Image.Type.Simple;
                image.material = null;
                image.color = background;
                button.targetGraphic = image;
            }
            button.transition = Selectable.Transition.ColorTint;
            button.colors = ColorBlock.defaultColorBlock;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label == null) return;
            label.text = caption;
            label.color = foreground;
            label.enableAutoSizing = true;
            label.fontSizeMin = 18f;
            label.fontSizeMax = 28f;
            label.fontStyle = FontStyles.Bold;
            label.raycastTarget = false;
            var rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(10f, 8f);
            rect.offsetMax = new Vector2(-10f, -8f);
        }

        private void OpenDiscordCommunity() => Application.OpenURL(DiscordUrl);
        private void OpenStrategyWiki() => Application.OpenURL(WikiUrl);

        private static void RestoreLegacyShopButton(Button shop)
        {
            // Restore the original, centered shop button only if it was
            // resized by the previous notification-in-shop implementation.
            if (shop != null && shop.transform is RectTransform shopRect &&
                Mathf.Approximately(shopRect.sizeDelta.x, 340f) &&
                Mathf.Approximately(shopRect.anchoredPosition.x, 28f))
            {
                InventoryUiFactory.TopLeft(shopRect, new Vector2(140f, shopRect.anchoredPosition.y),
                    new Vector2(720f, shopRect.sizeDelta.y));
                var shopLabel = shop.GetComponentInChildren<TMP_Text>(true);
                if (shopLabel != null)
                {
                    shopLabel.enableAutoSizing = true;
                    shopLabel.fontSizeMin = 24f;
                    shopLabel.fontSizeMax = 36f;
                    shopLabel.rectTransform.offsetMin = new Vector2(64f, 18f);
                    shopLabel.rectTransform.offsetMax = new Vector2(-64f, -18f);
                }
            }

        }

        // Also called by the explicit editor placement tool for old unpacked scenes.
        public static void ConfigureOfflineNotificationLayout(Transform parent, Button shop, Button normalButton,
            Button notification, TMP_Text status)
        {
            if (parent == null) return;
            RestoreLegacyShopButton(shop);
            // Keep notification and audio above the bottom navigation.
            string[] rows = { "MaterialLog", "DamageText", "HealingText", "BuffText", "DebuffText", "SkillEffects", "AttackRange" };
            for (int i = 0; i < rows.Length; i++)
            {
                if (!(parent.Find(rows[i]) is RectTransform row)) continue;
                InventoryUiFactory.TopLeft(row, new Vector2(28f, -204f - 113f * i), new Vector2(944f, 105f));
                if (row.Find("Label") is RectTransform label)
                    InventoryUiFactory.TopLeft(label, new Vector2(24f, -6f), new Vector2(792f, 42f));
                if (row.Find("Description") is RectTransform description)
                    InventoryUiFactory.TopLeft(description, new Vector2(24f, -52f), new Vector2(792f, 42f));
                if (row.Find("Checkbox") is RectTransform check)
                    InventoryUiFactory.TopLeft(check, new Vector2(848f, -25f), new Vector2(56f, 56f));
            }

            void Place(Button button, float x, float width)
            {
                if (button == null) return;
                if (button.transform.parent != parent) button.transform.SetParent(parent, false);
                InventoryUiFactory.TopLeft((RectTransform)button.transform, new Vector2(x, -1000f), new Vector2(width, 104f));
                Image image = button.GetComponent<Image>();
                Image template = normalButton != null ? normalButton.GetComponent<Image>() : null;
                if (image != null)
                {
                    image.sprite = template != null ? template.sprite : null;
                    image.overrideSprite = null;
                    image.type = template != null ? template.type : Image.Type.Simple;
                    image.color = template != null ? template.color : new Color(.21f, .32f, .42f);
                    image.material = template != null ? template.material : null;
                    image.preserveAspect = false;
                    button.targetGraphic = image;
                }
                if (normalButton != null)
                {
                    button.transition = normalButton.transition;
                    button.colors = normalButton.colors;
                    button.spriteState = normalButton.spriteState;
                }
                var label = button.GetComponentInChildren<TMP_Text>(true);
                var templateLabel = normalButton != null ? normalButton.GetComponentInChildren<TMP_Text>(true) : null;
                if (label == null) return;
                if (templateLabel != null)
                {
                    label.font = templateLabel.font;
                    label.fontSharedMaterial = templateLabel.fontSharedMaterial;
                    label.color = templateLabel.color;
                    label.fontStyle = templateLabel.fontStyle;
                }
                else
                {
                    label.color = Color.white;
                    label.fontStyle = FontStyles.Normal;
                }
                label.enableAutoSizing = true;
                label.fontSizeMin = 18f;
                label.fontSizeMax = 28f;
                var rect = label.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(10f, 12f);
                rect.offsetMax = new Vector2(-10f, -12f);
            }
            Place(notification, 28f, 944f);
            if (status != null)
            {
                InventoryUiFactory.TopLeft(status.rectTransform, new Vector2(28f, -1108f), new Vector2(944f, 50f));
                status.enableAutoSizing = true;
                status.fontSizeMin = 16f;
                status.fontSizeMax = 24f;
            }
        }

        private void ToggleOfflineNotification()
        {
            if (notificationRequestPending) return;
            if (OfflineRewardNotification.Enabled && OfflineRewardNotification.PermissionGranted)
            {
                OfflineRewardNotification.Disable();
                RefreshOfflineNotification();
                if (offlineNotificationStatus != null) offlineNotificationStatus.text = "通知は端末で許可すると利用できます。";
                return;
            }

            var manager = FindFirstObjectByType<OfflineRewardManager>();
            if (manager == null || !manager.IsReady)
            {
                if (offlineNotificationStatus != null) offlineNotificationStatus.text = "記録データを読み込み中です。";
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
                else if (offlineNotificationStatus != null)
                    offlineNotificationStatus.text = "端末の設定から通知を許可してください。";
            }));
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
        }

        private void ShowNotificationStatus()
        {
            if (offlineNotificationStatus == null) return;
            if (!OfflineRewardNotification.Enabled)
            {
                offlineNotificationStatus.text = "通知は端末で許可すると利用できます。";
                return;
            }
            var manager = FindFirstObjectByType<OfflineRewardManager>();
            if (!OfflineRewardNotification.PermissionGranted)
                offlineNotificationStatus.text = "端末の設定から通知を許可してください。";
            else if (!OfflineRewardNotification.NativeAvailable)
                offlineNotificationStatus.text = "Editorでは設定のみ確認できます。端末通知は実機でのみ配信されます。";
            else if (manager == null || !manager.IsReady ||
                (manager.LastCompletedProfile?.gains?.Count ?? 0) == 0)
                offlineNotificationStatus.text = "3分間の記録を採用すると通知を予約できます。";
            else if (manager.IsInTestMode)
                offlineNotificationStatus.text = "テストモードでは通常の6時間通知は予約されません。";
            else
            {
                double seconds = OfflineRewardRules.ReminderDelay(manager.PendingReward?.elapsedSeconds ?? 0d);
                offlineNotificationStatus.text = seconds <= 0d ? "報酬が満杯です。受け取ると次回の通知を予約できます。"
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
                const string charmEffect = "配合1回につき1個消費。成功・失敗どちらでも両親を保護。成功時は親のSP（使用済み含む）を子に継承し、親SPは0になります。";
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
            RefreshOfflineNotification();
            ShowNotificationStatus();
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
                InventoryUiFactory.TopLeft(saveStatusText.rectTransform, new Vector2(28f, -1262f), new Vector2(944f, 34f));
        }

        private Slider CreateVolumeSlider(Transform parent, string name, float x, out TMP_Text label)
        {
            label = InventoryUiFactory.Text(parent, name + "Label", string.Empty,
                new Vector2(x, -1168f), new Vector2(460f, 34f), 25f);
            if (titleText != null) label.font = titleText.font;

            var root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Slider));
            root.transform.SetParent(parent, false);
            var track = root.GetComponent<Image>();
            InventoryUiFactory.TopLeft(track.rectTransform, new Vector2(x, -1208f), new Vector2(460f, 46f));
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
