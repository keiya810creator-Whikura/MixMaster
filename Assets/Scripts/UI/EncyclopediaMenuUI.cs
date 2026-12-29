using System;
using System.Collections.Generic;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class EncyclopediaMenuUI : MonoBehaviour
    {
        public const string ResourcePath = "UI/Encyclopedia/EncyclopediaMenu";
        [SerializeField] private GameObject selectionRoot;
        [SerializeField] private Transform panelRoot;
        [SerializeField] private Button monsterButton, equipmentButton, closeButton;
        [SerializeField] private EncyclopediaPanelUI monsterPrefab, equipmentPrefab;
        private EncyclopediaPanelUI monsters, equipment, titles;
        [SerializeField] private Button titleButton;
        [SerializeField] private EncyclopediaPanelUI titlePrefab;
        [SerializeField] private Button rewardsButton;
        private ProgressionPanelUI rewardPanel;
        private Button restoreConfirmationButton;

        private void Awake()
        {
            if (monsterButton != null) monsterButton.onClick.AddListener(ShowMonsters);
            if (equipmentButton != null) equipmentButton.onClick.AddListener(ShowEquipment);
            if (closeButton != null) EdgeBackNavigation.Bind(closeButton, transform).onClick.AddListener(Close);
            if (rewardsButton == null && selectionRoot != null)
            {
                rewardsButton = selectionRoot.transform.Find("CollectionRewards")?.GetComponent<Button>();
                if (rewardsButton == null)
                    rewardsButton = InventoryUiFactory.Button(selectionRoot.transform, "CollectionRewards", "図鑑達成報酬",
                        Vector2.zero, new Vector2(700, 72));
            }
            if (rewardsButton != null)
            {
                rewardsButton.onClick.AddListener(ShowRewards);
                var source = equipmentButton != null ? equipmentButton.GetComponentInChildren<TMP_Text>(true) : null;
                if (source != null) rewardsButton.GetComponentInChildren<TMP_Text>(true).font = source.font;
            }
            EnsureTitleButton();
            if (titleButton != null) titleButton.onClick.AddListener(ShowTitles);
            EnsureRestoreConfirmationButton();
            LayoutSelection();
            if (selectionRoot != null) selectionRoot.SetActive(false);
        }

        private void EnsureTitleButton()
        {
            if (titleButton != null || selectionRoot == null) return;
            titleButton = selectionRoot.transform.Find("Titles")?.GetComponent<Button>();
            if (titleButton != null) return;
            // Compatibility with older scene instances of the selection panel.
            titleButton = InventoryUiFactory.Button(selectionRoot.transform, "Titles", "称号図鑑",
                new Vector2(60, -412), new Vector2(700, 96));
            var label = titleButton.GetComponentInChildren<TMP_Text>(true);
            var source = equipmentButton != null ? equipmentButton.GetComponentInChildren<TMP_Text>(true) : null;
            if (label != null && source != null) label.font = source.font;

        }

        private void EnsureRestoreConfirmationButton()
        {
            if (selectionRoot == null || restoreConfirmationButton != null) return;
            restoreConfirmationButton = InventoryUiFactory.Button(selectionRoot.transform,
                "RestoreAutoSellConfirmation", "売却指定の確認を再表示", Vector2.zero, new Vector2(700, 72));
            var label = restoreConfirmationButton.GetComponentInChildren<TMP_Text>(true);
            var source = equipmentButton != null ? equipmentButton.GetComponentInChildren<TMP_Text>(true) : null;
            if (label != null && source != null) label.font = source.font;
            restoreConfirmationButton.onClick.AddListener(RestoreAutoSellConfirmation);
            restoreConfirmationButton.gameObject.SetActive(false);
        }

        // Also normalize existing scene instances, including those with either
        // button serialized and the other generated at runtime.
        private void LayoutSelection()
        {
            if (selectionRoot == null) return;
            var card = selectionRoot.transform as RectTransform;
            CollectionWideLayout.SafeCard(card, true);
            CollectionWideLayout.Label(CollectionWideLayout.Rect(card, "Title")?.GetComponent<TMP_Text>(),
                32f, 48f, TextAlignmentOptions.Center);
            foreach (var button in new[] { monsterButton, equipmentButton, titleButton, rewardsButton, restoreConfirmationButton, closeButton })
                CollectionWideLayout.ButtonLabel(button, 30f, 40f);
            Place(selectionRoot.transform.Find("Title") as RectTransform, .05f, .87f, .95f, .97f);
            Place(monsterButton, .075f, .73f, .925f, .84f);
            Place(equipmentButton, .075f, .60f, .925f, .71f);
            Place(titleButton, .075f, .47f, .925f, .58f);
            Place(rewardsButton, .075f, .34f, .925f, .45f);
            Place(restoreConfirmationButton, .075f, .21f, .925f, .32f);
            Place(closeButton, .33f, .055f, .67f, .165f);
        }

        private static void Place(Button button, float x0, float y0, float x1, float y1)
        {
            if (button != null) Place(button.transform as RectTransform, x0, y0, x1, y1);
        }

        private static void Place(RectTransform rect, float x0, float y0, float x1, float y1)
        {
            if (rect == null) return;
            rect.anchorMin = new Vector2(x0, y0);
            rect.anchorMax = new Vector2(x1, y1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private void RefreshRestoreConfirmation()
        {
            if (restoreConfirmationButton == null) return;
            var manager = FindFirstObjectByType<MonsterManager>();
            var gear = FindFirstObjectByType<EquipmentManager>();
            restoreConfirmationButton.gameObject.SetActive((manager != null && manager.AutoSellSkipConfirmation) ||
                (gear != null && gear.AutoSellSkipConfirmation));
            var label = restoreConfirmationButton.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = "売却指定の確認を再表示";
        }

        private void RestoreAutoSellConfirmation()
        {
            var manager = FindFirstObjectByType<MonsterManager>();
            var gear = FindFirstObjectByType<EquipmentManager>();
            bool monsterSkip = manager != null && manager.AutoSellSkipConfirmation;
            bool equipmentSkip = gear != null && gear.AutoSellSkipConfirmation;
            if (!monsterSkip && !equipmentSkip) return;
            if (monsterSkip) manager.SetAutoSellSkipConfirmation(false);
            if (equipmentSkip) gear.SetAutoSellSkipConfirmation(false);
            var save = FindFirstObjectByType<SaveManager>();
            if (save == null || !save.SaveGame())
            {
                if (monsterSkip) manager.SetAutoSellSkipConfirmation(true);
                if (equipmentSkip) gear.SetAutoSellSkipConfirmation(true);
                var label = restoreConfirmationButton.GetComponentInChildren<TMP_Text>(true);
                if (label != null) label.text = "保存失敗・もう一度タップ";
                return;
            }
            RefreshRestoreConfirmation();
        }

        private void OnDestroy()
        {
            if (monsterButton != null) monsterButton.onClick.RemoveListener(ShowMonsters);
            if (equipmentButton != null) equipmentButton.onClick.RemoveListener(ShowEquipment);
            if (titleButton != null) titleButton.onClick.RemoveListener(ShowTitles);
            if (rewardsButton != null) rewardsButton.onClick.RemoveListener(ShowRewards);
            if (closeButton != null) closeButton.onClick.RemoveListener(Close);
            if (restoreConfirmationButton != null) restoreConfirmationButton.onClick.RemoveListener(RestoreAutoSellConfirmation);
        }

        private void Start()
        {
            // A manually placed prefab starts closed; a button may have
            // already opened it in the same frame, so preserve that state.
            if (selectionRoot != null && !selectionRoot.activeSelf && monsters == null && equipment == null && titles == null)
                gameObject.SetActive(false);
        }

        public static EncyclopediaMenuUI OpenDefault(Transform parent)
        {
            var menu = FindFirstObjectByType<EncyclopediaMenuUI>(FindObjectsInactive.Include);
            if (menu == null)
            {
                var prefab = Resources.Load<GameObject>(ResourcePath);
                if (prefab == null || parent == null)
                {
                    Debug.LogWarning("[Encyclopedia] 図鑑PrefabまたはCanvasが見つかりません。");
                    return null;
                }
                menu = Instantiate(prefab, parent, false).GetComponent<EncyclopediaMenuUI>();
            }
            if (menu != null) menu.Open();
            return menu;
        }

        public void Open()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            ShowSelection();
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.EncyclopediaMenu, selectionRoot != null ? selectionRoot.transform : transform);
        }

        private void ShowSelection()
        {
            if (monsters != null) monsters.Hide();
            if (equipment != null) equipment.Hide();
            if (titles != null) titles.Hide();
            if (selectionRoot != null) { selectionRoot.SetActive(true); selectionRoot.transform.SetAsLastSibling(); }
            LayoutSelection();
            RefreshRestoreConfirmation();
        }

        public void ShowMonsters()
        {
            if (monsters == null) monsters = FindPlacedPanel(EncyclopediaKind.Monster);
            if (monsters == null && monsterPrefab != null)
                monsters = Instantiate(monsterPrefab, panelRoot != null ? panelRoot : transform, false);
            ShowPanel(monsters);
        }

        public void ShowEquipment()
        {
            if (equipment == null) equipment = FindPlacedPanel(EncyclopediaKind.Equipment);
            if (equipment == null && equipmentPrefab != null)
                equipment = Instantiate(equipmentPrefab, panelRoot != null ? panelRoot : transform, false);
            ShowPanel(equipment);
        }

        public void ShowTitles()
        {
            if (titles == null) titles = FindPlacedPanel(EncyclopediaKind.Title);
            if (titles == null)
            {
                var source = titlePrefab != null ? titlePrefab :
                    Resources.Load<EncyclopediaPanelUI>("UI/Encyclopedia/TitleEncyclopedia");
                if (source != null) titles = Instantiate(source, panelRoot != null ? panelRoot : transform, false);
            }
            ShowPanel(titles);
        }

        private static EncyclopediaPanelUI FindPlacedPanel(EncyclopediaKind kind)
        {
            foreach (var panel in FindObjectsByType<EncyclopediaPanelUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (panel.Kind == kind) return panel;
            return null;
        }

        private void ShowPanel(EncyclopediaPanelUI panel)
        {
            if (panel == null) return;
            if (monsters != null && monsters != panel) monsters.Hide();
            if (equipment != null && equipment != panel) equipment.Hide();
            if (titles != null && titles != panel) titles.Hide();
            if (selectionRoot != null) selectionRoot.SetActive(false);
            panel.Open(ShowSelection);
        }

        private void ShowRewards()
        {
            if (rewardPanel == null) rewardPanel = ProgressionPanelUI.Create(transform, "CollectionRewards");
            var manager = EncyclopediaManager.Instance;
            var rows = new List<ProgressionPanelUI.Item>();
            string note = string.Empty;
            if (manager != null)
            {
                note = $"適用中　モンスタードロップ率 +{manager.MonsterDropRateBonus * 100f:0.#}％　" +
                    $"称号付与率 +{manager.TitleRateBonus * 100f:0.#}％\n" +
                    $"装備最低レベル +{manager.MinimumEquipmentLevelBonus}";
                foreach (CollectionGroup group in Enum.GetValues(typeof(CollectionGroup)))
                {
                    manager.CollectionCount(group, out int owned, out int total);
                    string rewardLabel = CollectionRewards.RewardLabel(group);
                    foreach (int percent in CollectionRewards.Milestones)
                    {
                        bool claimed = manager.RewardClaimed(group, percent);
                        int remaining = CollectionRewards.Remaining(owned, total, percent);
                        bool ready = !claimed && total > 0 && remaining == 0;
                        string status = claimed ? "受取済み" : ready ? "タップで受取" :
                            total == 0 ? "対象なし" : $"残り {remaining:N0} 種";
                        rows.Add(new ProgressionPanelUI.Item(
                            $"{CollectionRewards.Name(group)}　獲得 {owned:N0}/{total:N0}種　目標 {percent}％\n" +
                            $"{rewardLabel}　{status}",
                            ready ? () => { manager.ClaimCollectionReward(group, percent); ShowRewards(); } : (Action)null));
                    }
                }
            }
            rewardPanel.Show("図鑑達成報酬", rows, note, keepPage: true);
            CollectionWideLayout.Progression(rewardPanel);
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.CollectionRewards, rewardPanel.transform);
        }

        public void Close()
        {
            if (rewardPanel != null) rewardPanel.Close();
            if (monsters != null) monsters.Hide();
            if (equipment != null) equipment.Hide();
            if (titles != null) titles.Hide();
            if (selectionRoot != null) selectionRoot.SetActive(false);
            gameObject.SetActive(false);
        }
    }
}
