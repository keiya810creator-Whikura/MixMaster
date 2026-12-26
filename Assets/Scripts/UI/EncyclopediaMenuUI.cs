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

        private void Awake()
        {
            if (monsterButton != null) monsterButton.onClick.AddListener(ShowMonsters);
            if (equipmentButton != null) equipmentButton.onClick.AddListener(ShowEquipment);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (rewardsButton == null && selectionRoot != null)
                rewardsButton = InventoryUiFactory.Button(selectionRoot.transform, "CollectionRewards", "図鑑達成報酬",
                    new Vector2(60, -410), new Vector2(700, 60));
            if (rewardsButton != null)
            {
                rewardsButton.onClick.AddListener(ShowRewards);
                var source = equipmentButton != null ? equipmentButton.GetComponentInChildren<TMP_Text>(true) : null;
                if (source != null) rewardsButton.GetComponentInChildren<TMP_Text>(true).font = source.font;
            }
            EnsureTitleButton();
            if (titleButton != null) titleButton.onClick.AddListener(ShowTitles);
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
            if (selectionRoot.transform is RectTransform card)
                card.sizeDelta = new Vector2(card.sizeDelta.x, Mathf.Max(card.sizeDelta.y, 720f));
            if (rewardsButton != null && rewardsButton.transform is RectTransform rewards)
                InventoryUiFactory.TopLeft(rewards, new Vector2(60, -540), new Vector2(700, 60));
        }

        private void OnDestroy()
        {
            if (monsterButton != null) monsterButton.onClick.RemoveListener(ShowMonsters);
            if (equipmentButton != null) equipmentButton.onClick.RemoveListener(ShowEquipment);
            if (titleButton != null) titleButton.onClick.RemoveListener(ShowTitles);
            if (rewardsButton != null) rewardsButton.onClick.RemoveListener(ShowRewards);
            if (closeButton != null) closeButton.onClick.RemoveListener(Close);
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
