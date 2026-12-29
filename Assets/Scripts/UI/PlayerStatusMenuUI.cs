using System;
using System.Text;
using MixMaster.Core;
using MixMaster.Player;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>
    /// Player status, auto-attack setting, and entry to player equipment.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerStatusMenuUI : MonoBehaviour
    {
        [Header("Status")]
        [SerializeField] private TMP_Text levelText;
        [SerializeField] private TMP_Text resourcesText;
        [SerializeField] private TMP_Text coreStatsText;
        [SerializeField] private TMP_Text combatStatsText;
        [SerializeField] private TMP_Text resistancesText;
        [SerializeField] private TMP_Text equipmentPreviewText;
        [SerializeField] private TMP_Text growthInfoText;
        [SerializeField] private Button skillSettingsButton;
        public void SetGrowthControls(TMP_Text text,Button button) { growthInfoText=text;skillSettingsButton=button; }
        [SerializeField] private Image portraitImage;
        [SerializeField] private Sprite portraitOverride;
        [SerializeField] private Toggle autoAttackToggle;
        [SerializeField] private TMP_Text autoAttackStateText;

        [Header("Navigation")]
        [SerializeField] private GameObject statusPage;
        [SerializeField] private GameObject equipmentPage;
        [SerializeField] private TMP_Text equipmentPageText;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button equipmentButton;
        private Button recommendedEquipmentButton;
        [SerializeField] private Button backButton;
        [SerializeField] private Button equipmentCloseButton;
        [SerializeField] private bool showEquipmentOverviewOnClick = true;
        [SerializeField] private EquipmentInventoryUI equipmentInventory;

        public void SetEquipmentInventory(EquipmentInventoryUI inventory)
        {
            equipmentInventory = inventory;
        }

        public void SetAutoAttackControls(Toggle toggle, TMP_Text stateText)
        {
            autoAttackToggle = toggle;
            autoAttackStateText = stateText;
        }

        [Header("Future Equipment UI")]
        [SerializeField] private UnityEvent onEquipmentMenuRequested =
            new UnityEvent();

        private PlayerManager player;
        private EquipmentManager equipment;
        private PlayerController portraitPlayer;
        private bool subscribed;
        private float nextRefreshTime;
        private float equipmentPreviewMinimumHeight;
        private float equipmentSectionMinimumHeight;
        private float measuredPreviewWidth;
        private string measuredPreviewText;

        public UnityEvent EquipmentMenuRequested => onEquipmentMenuRequested;

        public void SetReferences(
            TMP_Text level, TMP_Text resources, TMP_Text core,
            TMP_Text combat, TMP_Text resistances, TMP_Text gearSummary,
            Image portrait, GameObject mainPage, GameObject gearPage,
            TMP_Text gearPageText, Button close, Button equip,
            Button back, Button closeGear)
        {
            levelText = level;
            resourcesText = resources;
            coreStatsText = core;
            combatStatsText = combat;
            resistancesText = resistances;
            equipmentPreviewText = gearSummary;
            portraitImage = portrait;
            statusPage = mainPage;
            equipmentPage = gearPage;
            equipmentPageText = gearPageText;
            closeButton = close;
            equipmentButton = equip;
            backButton = back;
            equipmentCloseButton = closeGear;
        }

        private void Awake()
        {
            EnsureGrowthControls();
            EnsureRecommendedEquipmentButton();
            if (autoAttackToggle != null)
                autoAttackToggle.onValueChanged.AddListener(SetAutoAttack);
            if (closeButton != null) EdgeBackNavigation.Bind(closeButton, transform).onClick.AddListener(Close);
            if (equipmentButton != null)
                equipmentButton.onClick.AddListener(OpenEquipment);
            if (backButton != null)
                EdgeBackNavigation.Bind(backButton, transform, 10).onClick.AddListener(BackToStatus);
            if (equipmentCloseButton != null)
                EdgeBackNavigation.Bind(equipmentCloseButton, transform).onClick.AddListener(Close);
        }

        private void OnEnable()
        {
            Subscribe();
            BackToStatus();
        }

        private void OnDisable()
        {
            RecommendedEquipmentUI.Hide(transform);
            Unsubscribe();
        }

        private void OnDestroy()
        {
            if(skillSettingsButton!=null)skillSettingsButton.onClick.RemoveListener(OpenSkills);
            Unsubscribe();
            if (autoAttackToggle != null)
                autoAttackToggle.onValueChanged.RemoveListener(SetAutoAttack);
            if (closeButton != null) closeButton.onClick.RemoveListener(Close);
            if (equipmentButton != null)
                equipmentButton.onClick.RemoveListener(OpenEquipment);
            if (backButton != null)
                backButton.onClick.RemoveListener(BackToStatus);
            if (equipmentCloseButton != null)
                equipmentCloseButton.onClick.RemoveListener(Close);
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefreshTime)
                return;

            nextRefreshTime = Time.unscaledTime + 0.3f;
            if (player == null)
                Subscribe();

            // EquipmentManager currently has no changed event. Poll only
            // while the menu is visible to keep the overview up-to-date.
            Refresh();
        }

        public void Open()
        {
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);

            Subscribe();
            BackToStatus();
        }

        public void Close()
        {
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        public void OpenEquipment()
        {
            if (equipmentInventory != null)
            {
                equipmentInventory.Open();
            }
            else
            {
                Canvas canvas = GetComponentInParent<Canvas>();
                if (canvas != null)
                    equipmentInventory = EquipmentInventoryUI.OpenDefault(transform.parent);
            }

            if (equipmentInventory != null)
            {
                onEquipmentMenuRequested?.Invoke();
                return;
            }

            if (showEquipmentOverviewOnClick)
            {
                if (statusPage != null) statusPage.SetActive(false);
                if (equipmentPage != null) equipmentPage.SetActive(true);
                RefreshEquipment();
            }

            onEquipmentMenuRequested?.Invoke();
        }

        public void BackToStatus()
        {
            if (equipmentPage != null) equipmentPage.SetActive(false);
            if (statusPage != null) statusPage.SetActive(true);
            Refresh();
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.PlayerStatus, statusPage != null ? statusPage.transform : transform);
        }

        private void Subscribe()
        {
            if (player == null)
                player = FindFirstObjectByType<PlayerManager>();
            if (equipment == null)
                equipment = FindFirstObjectByType<EquipmentManager>();
            if (portraitPlayer == null)
                portraitPlayer = FindFirstObjectByType<PlayerController>();

            if (player == null || subscribed)
                return;

            player.HpChanged += HandleResourceChange;
            player.MpChanged += HandleResourceChange;
            player.ExperienceChanged += HandleResourceChange;
            player.LeveledUp += HandleLevelUp;
            player.AutoAttackSettingChanged += RefreshAutoAttack;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (subscribed && player != null)
            {
                player.HpChanged -= HandleResourceChange;
                player.MpChanged -= HandleResourceChange;
                player.ExperienceChanged -= HandleResourceChange;
                player.LeveledUp -= HandleLevelUp;
                player.AutoAttackSettingChanged -= RefreshAutoAttack;
            }

            subscribed = false;
        }

        private void HandleResourceChange(long current, long max)
        {
            Refresh();
        }

        private void HandleLevelUp(int newLevel)
        {
            Refresh();
        }

        private void SetAutoAttack(bool enabled)
        {
            if (player == null) { RefreshAutoAttack(false); return; }
            player.SetAutoAttackEnabled(enabled);
            FindFirstObjectByType<SaveManager>()?.SaveGame();
        }

        private void RefreshAutoAttack(bool enabled)
        {
            if (autoAttackToggle == null) return;
            autoAttackToggle.interactable = player != null;
            autoAttackToggle.SetIsOnWithoutNotify(player != null && player.AutoAttackEnabled);
            if (autoAttackStateText != null)
                autoAttackStateText.text = player != null && player.AutoAttackEnabled ? "ON" : "OFF";
        }

        public void Refresh()
        {
            EnsureGrowthControls();
            SetText(growthInfoText, FormatGrowthInfo(player));
            ResizeGrowthSection();
            RefreshAutoAttack(player != null && player.AutoAttackEnabled);
            if (player == null)
            {
                SetText(levelText, "プレイヤー");
                SetText(resourcesText, "プレイヤーデータを取得中...");
                SetText(coreStatsText, string.Empty);
                SetText(combatStatsText, string.Empty);
                SetText(resistancesText, string.Empty);
                RefreshEquipment();
                return;
            }

            CharacterStats s = player.Stats;
            if (s == null)
                return;

            SetText(levelText, "プレイヤー　Lv." + player.Level.ToString("N0"));

            long required = player.ExperienceToNextLevel;
            string exp = required > 0L
                ? player.Experience.ToString("N0") + " / " +
                  required.ToString("N0")
                : "MAX";

            SetText(resourcesText,
                "HP      " + player.CurrentHp.ToString("N0") +
                " / " + s.maxHp.ToString("N0") +
                "\nMP      " + player.CurrentMp.ToString("N0") +
                " / " + s.maxMp.ToString("N0") +
                "\nEXP     " + exp);

            SetText(coreStatsText,
                "最大HP       " + s.maxHp.ToString("N0") +
                "\n最大MP       " + s.maxMp.ToString("N0") +
                "\n攻撃力       " + s.attack.ToString("N0") +
                "\n魔力           " + s.magic.ToString("N0") +
                "\n防御力       " + s.defense.ToString("N0") +
                "\n魔法防御   " + s.magicDefense.ToString("N0"));

            SetText(combatStatsText,
                "クリティカル率         " + FormatPercent(s.criticalRate) +
                "\nクリティカル倍率     x" +
                s.criticalMultiplier.ToString("0.##") +
                "\n移動速度                 " + s.moveSpeed.ToString("0.##") +
                "\n攻撃速度                 " + s.attackSpeed.ToString("0.##") +
                "\n攻撃範囲                 " + s.attackRange.ToString("0.##") +
                "\nドロップ率補正         +" +
                (s.dropRateBonus * 100f).ToString("0.##") + "%");

            ElementResistanceSet res = s.resistances;
            SetText(resistancesText, res == null
                ? "属性耐性データなし"
                : "火  " + FormatPercent(res.fire) +
                  "      水  " + FormatPercent(res.water) +
                  "\n風  " + FormatPercent(res.wind) +
                  "      雷  " + FormatPercent(res.lightning) +
                  "\n光  " + FormatPercent(res.light) +
                  "      闇  " + FormatPercent(res.dark));

            RefreshPortrait();
            RefreshEquipment();
        }

        private void EnsureRecommendedEquipmentButton()
        {
            if (recommendedEquipmentButton != null || equipmentPreviewText == null) return;
            var section = equipmentPreviewText.transform.parent;
            if (section.Find("Heading") is RectTransform heading && heading.sizeDelta.x > 560f)
                heading.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 560f);
            recommendedEquipmentButton = RecommendedEquipmentUI.Button(section,
                "RecommendedEquipment", "おすすめ装備", new Vector2(610f, -10f),
                new Vector2(240f, 48f), equipmentPreviewText, EquipRecommended);
        }

        private void EquipRecommended()
        {
            if (equipment == null) equipment = FindFirstObjectByType<EquipmentManager>();
            string message = "装備データを取得できません。";
            if (equipment != null) equipment.EquipRecommendedPlayer(out message);
            Refresh();
            RecommendedEquipmentUI.Show(transform, equipmentPreviewText, message);
        }

        private void EnsureGrowthControls()
        {
            if(growthInfoText==null)
                foreach(var text in GetComponentsInChildren<TMP_Text>(true))if(text.gameObject.name=="GrowthInfo"){growthInfoText=text;break;}
            if(growthInfoText==null)return;
            if (skillSettingsButton == null)
            {
                var section = growthInfoText.transform.parent;
                var existing = section.Find("OpenSkillSettings");
                skillSettingsButton = existing != null ? existing.GetComponent<Button>() :
                    InventoryUiFactory.Button(section, "OpenSkillSettings", "スキル設定",
                        new Vector2(660f, -10f), new Vector2(190f, 48f));
            }
            if(skillSettingsButton!=null){skillSettingsButton.onClick.RemoveListener(OpenSkills);skillSettingsButton.onClick.AddListener(OpenSkills);}
        }
        private void ResizeGrowthSection()
        {
            if (growthInfoText == null || !(growthInfoText.transform.parent is RectTransform section))
                return;

            RectTransform rect = growthInfoText.rectTransform;
            float width = Mathf.Max(1f, rect.rect.width);
            float preferredHeight = growthInfoText.GetPreferredValues(growthInfoText.text, width, 0f).y;
            float textHeight = Mathf.Max(170f, Mathf.Ceil(preferredHeight));
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, textHeight);

            float sectionHeight = Mathf.Max(245f, -rect.anchoredPosition.y + textHeight + 15f);
            var layout = section.GetComponent<LayoutElement>();
            if (layout != null)
            {
                layout.minHeight = sectionHeight;
                layout.preferredHeight = sectionHeight;
            }
            else
                section.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, sectionHeight);
        }

        public void OpenSkills()
        {
            if(!SkillScreenUI.OpenForOwner("player"))Debug.LogWarning("[PlayerStatusMenuUI] スキル設定を開けません。GameManagerとCanvasを確認してください。",this);
        }
        public static string FormatGrowthInfo(PlayerManager player)
        {
            if(player==null)return "育成データを取得中...";
            var species=player.ReincarnationSpecies;var growth=player.LevelUpGrowth;
            string form=species!=null?species.displayName:"人間";
            return "現在の姿："+form+"（転生 "+player.ReincarnationCount+"回）"+
                "\nレベルアップ：HP +"+growth.maxHp.ToString("N0")+"　MP +"+growth.maxMp.ToString("N0")+
                "\n攻撃 +"+growth.attack.ToString("N0")+"　魔法攻撃 +"+growth.magic.ToString("N0")+
                "\n防御 +"+growth.defense.ToString("N0")+"　魔法防御 +"+growth.magicDefense.ToString("N0")+
                "\nスキルポイント +1（所持 "+player.SkillPoints.ToString("N0")+"）";
        }
        private void RefreshPortrait()
        {
            if (portraitImage == null)
                return;

            if (portraitPlayer == null)
                portraitPlayer = FindFirstObjectByType<PlayerController>();

            Sprite sprite = portraitOverride != null
                ? portraitOverride
                : portraitPlayer != null ? portraitPlayer.AppearanceSprite : null;
            if (portraitImage.sprite != sprite)
                portraitImage.sprite = sprite;
            portraitImage.enabled = sprite != null;
        }

        private void RefreshEquipment()
        {
            if (equipment == null)
                equipment = FindFirstObjectByType<EquipmentManager>();

            var info = new StringBuilder();
            if (equipment == null)
            {
                info.Append("装備データを取得中...");
            }
            else
            {
                int count = equipment.PlayerEquipmentUniqueIds.Count;
                for (int i = 0; i < EquipmentManager.MaxEquipmentSlots; i++)
                {
                    info.Append("装備 ").Append(i + 1).Append("   ");
                    if (i < count)
                    {
                        EquipmentRecord item = equipment.FindEquipment(
                            equipment.PlayerEquipmentUniqueIds[i]);
                        if (item != null)
                        {
                            EquipmentSO definition =
                                equipment.GetEquipmentDefinition(item.equipmentId);
                            string equipmentName = definition != null &&
                                !string.IsNullOrWhiteSpace(definition.displayName)
                                    ? definition.displayName
                                    : string.IsNullOrEmpty(item.equipmentId)
                                        ? "不明な装備" : item.equipmentId;

                            info.Append(equipmentName);
                            info.Append("  Lv.").Append(item.level);
                            info.Append("  ")
                                .Append(InventoryStatFilter.FormatEquipmentModifiers(equipment, item));
                        }
                        else info.Append("空き");
                    }
                    else info.Append("空き");

                    if (i + 1 < EquipmentManager.MaxEquipmentSlots)
                        info.Append('\n');
                }

                var totals = equipment.GetOptionTotals(equipment.PlayerEquipmentUniqueIds);
                var options = new StringBuilder();
                for (int i = 0; i < totals.Length; i++)
                {
                    if (totals[i] == 0) continue;
                    var kind = (EquipmentOptionKind)i;
                    options.Append('\n').Append(EquipmentDropOptions.Name(kind)).Append(' ')
                        .Append(EquipmentDropOptions.FormatBonus(kind, totals[i]));
                }

                if (options.Length > 0)
                    info.Append("\n\n").Append(EquipmentDropOptions.Highlight(
                        "装備オプション合計" + options.ToString()));
            }

            if (equipmentPreviewText != null) equipmentPreviewText.richText = true;
            if (equipmentPageText != null) equipmentPageText.richText = true;
            SetText(equipmentPreviewText, info.ToString());
            FitEquipmentPreview();

            SetText(equipmentPageText,
                info.ToString() +
                "\n\n所持装備数   " +
                (equipment != null
                    ? equipment.Inventory.Count.ToString("N0") : "-"));
        }

        private void FitEquipmentPreview()
        {
            if (equipmentPreviewText == null ||
                !equipmentPreviewText.isActiveAndEnabled ||
                !equipmentPreviewText.transform.parent.TryGetComponent(out LayoutElement section))
                return;

            RectTransform rect = equipmentPreviewText.rectTransform;
            float width = rect.rect.width;
            string text = equipmentPreviewText.text;
            if (width <= 0f || (width == measuredPreviewWidth && text == measuredPreviewText))
                return;

            measuredPreviewWidth = width;
            measuredPreviewText = text;
            if (equipmentPreviewMinimumHeight == 0f)
            {
                equipmentPreviewMinimumHeight = rect.rect.height;
                equipmentSectionMinimumHeight = section.preferredHeight;
            }

            float height = Mathf.Max(equipmentPreviewMinimumHeight,
                equipmentPreviewText.GetPreferredValues(text, width, 0f).y);
            if (Mathf.Approximately(rect.rect.height, height)) return;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            section.preferredHeight = equipmentSectionMinimumHeight + height - equipmentPreviewMinimumHeight;
        }

        private static string FormatPercent(float value)
        {
            return (value * 100f).ToString("0.##") + "%";
        }

        private static void SetText(TMP_Text label, string value)
        {
            if (label != null && label.text != value)
                label.text = value;
        }
    }
}
