using System;
using System.Collections.Generic;
using MixMaster.Core;
using MixMaster.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>Reusable, scene-authored dungeon result and reward rows.</summary>
    [DisallowMultipleComponent]
    public sealed class DungeonResultPanelUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text mapNameText;
        [SerializeField] private TMP_Text equipmentCountText;
        [SerializeField] private TMP_Text bossBonusText;
        [SerializeField] private GameObject emptyEquipment;
        [SerializeField] private RewardItemRowUI materialRow;
        [SerializeField] private RewardItemRowUI equipmentRowPrefab;
        [SerializeField] private RectTransform equipmentContent;
        [SerializeField] private ScrollRect equipmentScroll;
        [SerializeField] private Button returnButton;
        [SerializeField] private Button retryButton;
        private readonly List<RewardItemRowUI> rewardRows = new List<RewardItemRowUI>();
        private Action returnCallback;
        private Func<bool> retryCallback;
        private bool usedReturn;
        private DungeonEquipmentDetailPanelUI detailPanel;
        private const int PageSize = 20;
        private const float PagingHeight = 68f;
        private DungeonRewardReport currentReport;
        private int pageIndex;
        private RectTransform pagingBar;
        private Button previousPageButton, nextPageButton;
        private TMP_Text pageText;
        private Vector2 originalScrollSize;

        private void Awake()
        {
            if (returnButton != null) returnButton.onClick.AddListener(Return);
            if (retryButton != null) retryButton.onClick.AddListener(Retry);
        }
        private void OnDestroy()
        {
            if (returnButton != null) returnButton.onClick.RemoveListener(Return);
            if (retryButton != null) retryButton.onClick.RemoveListener(Retry);
        }
        private void OnDisable()
        {
            if (detailPanel != null) detailPanel.Close();
            detailPanel = null;
            currentReport = null;
            // Release callbacks and report references from the reusable rows.
            foreach (RewardItemRowUI row in rewardRows)
            {
                if (row == null) continue;
                row.SetData(null, string.Empty, string.Empty);
                row.gameObject.SetActive(false);
            }
        }

        public static DungeonResultPanelUI Show(DungeonRewardReport report, Action onReturn, Func<bool> onRetry = null)
        {
            DungeonResultPanelUI panel = FindFirstObjectByType<DungeonResultPanelUI>(FindObjectsInactive.Include);
            if (panel == null)
            {
                Debug.LogError("[DungeonResult] Assets/Prefab/UI/DungeonResultPanel.prefab をCanvas下に配置してください。");
                return null;
            }
            panel.Open(report, onReturn, onRetry);
            return panel;
        }

        private void Open(DungeonRewardReport report, Action onReturn, Func<bool> onRetry)
        {
            returnCallback = onReturn;
            retryCallback = onRetry;
            usedReturn = false;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            SetButtonsInteractable(true);
            if (mapNameText != null) mapNameText.text = report != null ? report.mapName : string.Empty;
            MaterialSO material = report?.dungeonMaterial;
            string materialName = material == null ? "素材未設定" :
                string.IsNullOrWhiteSpace(material.displayName) ? material.materialId : material.displayName;
            materialRow?.SetData(material != null ? material.icon : null, materialName,
                "×" + (report?.actualMaterialAmount ?? 0L).ToString("N0"));

            long dangerMaterialAmount = report?.actualDangerMaterialAmount ?? 0L;
            bool showDangerMaterial = material != null && dangerMaterialAmount > 0;
            int count = report?.equipment.Count ?? 0;
            if (equipmentCountText != null)
                equipmentCountText.text = $"獲得装備  {count:N0}個" +
                    (showDangerMaterial ? "  /  危険ルート素材" : string.Empty);
            if (bossBonusText != null)
                bossBonusText.text = $"討伐した中ボス: {report?.defeatedMidBosses ?? 0}体   /  装備報酬に反映";
            if (emptyEquipment != null) emptyEquipment.SetActive(count == 0 && !showDangerMaterial);

            currentReport = report;
            pageIndex = 0;
            RenderPage();
            MenuTutorialPanelUI.ShowOnce(MenuTutorialId.DungeonResults, transform);
        }

        private int EntryCount => (currentReport?.equipment.Count ?? 0) +
            (currentReport?.dungeonMaterial != null && currentReport.actualDangerMaterialAmount > 0 ? 1 : 0);

        private int PageCount => Math.Max(1, EntryCount == 0 ? 1 : (EntryCount - 1) / PageSize + 1);

        private void EnsurePagingControls()
        {
            if (pagingBar != null) return;
            if (equipmentScroll == null && equipmentContent != null)
                equipmentScroll = equipmentContent.GetComponentInParent<ScrollRect>(true);
            if (equipmentScroll == null) return;
            RectTransform scroll = equipmentScroll.GetComponent<RectTransform>();
            originalScrollSize = scroll.sizeDelta;
            var bar = new GameObject("RewardPageControls", typeof(RectTransform));
            pagingBar = bar.GetComponent<RectTransform>();
            pagingBar.SetParent(scroll.parent, false);
            pagingBar.anchorMin = scroll.anchorMin;
            pagingBar.anchorMax = scroll.anchorMax;
            pagingBar.pivot = new Vector2(0f, 1f);
            pagingBar.sizeDelta = new Vector2(scroll.sizeDelta.x, PagingHeight - 8f);
            pagingBar.anchoredPosition = scroll.anchoredPosition +
                Vector2.down * (originalScrollSize.y - PagingHeight + 8f);

            previousPageButton = InventoryUiFactory.Button(pagingBar,
                "PreviousRewardPage", "◀ 前へ", Vector2.zero, new Vector2(220f, 60f));
            nextPageButton = InventoryUiFactory.Button(pagingBar,
                "NextRewardPage", "次へ ▶", Vector2.zero, new Vector2(220f, 60f));
            RectTransform next = nextPageButton.GetComponent<RectTransform>();
            next.anchorMin = next.anchorMax = new Vector2(1f, 1f);
            next.pivot = Vector2.one;
            next.anchoredPosition = Vector2.zero;
            pageText = InventoryUiFactory.Text(pagingBar, "RewardPageNumber", "",
                Vector2.zero, new Vector2(400f, 60f), 28f);
            RectTransform label = pageText.rectTransform;
            label.anchorMin = label.anchorMax = new Vector2(.5f, 1f);
            label.pivot = new Vector2(.5f, 1f);
            label.anchoredPosition = Vector2.zero;
            pageText.alignment = TextAlignmentOptions.Center;
            if (equipmentCountText != null)
            {
                pageText.font = equipmentCountText.font;
                previousPageButton.GetComponentInChildren<TMP_Text>().font = equipmentCountText.font;
                nextPageButton.GetComponentInChildren<TMP_Text>().font = equipmentCountText.font;
            }
            previousPageButton.onClick.AddListener(() => ChangePage(-1));
            nextPageButton.onClick.AddListener(() => ChangePage(1));
        }

        private void ChangePage(int delta)
        {
            if (usedReturn || currentReport == null) return;
            int target = Mathf.Clamp(pageIndex + delta, 0, PageCount - 1);
            if (target == pageIndex) return;
            if (detailPanel != null) detailPanel.Close();
            detailPanel = null;
            pageIndex = target;
            RenderPage();
        }

        private void RenderPage()
        {
            EnsurePagingControls();
            int pages = PageCount;
            if (pagingBar != null)
            {
                bool paged = pages > 1;
                pagingBar.gameObject.SetActive(paged);
                RectTransform scroll = equipmentScroll.GetComponent<RectTransform>();
                scroll.sizeDelta = originalScrollSize - new Vector2(0f, paged ? PagingHeight : 0f);
                pageText.text = $"{pageIndex + 1:N0} / {pages:N0}";
                previousPageButton.interactable = pageIndex > 0;
                nextPageButton.interactable = pageIndex + 1 < pages;
            }

            int index = 0;
            if (currentReport != null && equipmentRowPrefab != null && equipmentContent != null)
            {
                MaterialSO material = currentReport.dungeonMaterial;
                bool danger = material != null && currentReport.actualDangerMaterialAmount > 0;
                int offset = danger ? 1 : 0;
                int start = pageIndex * PageSize;
                // A custom scene without a ScrollRect must not hide rewards.
                int end = pagingBar == null ? EntryCount :
                    start + Math.Min(PageSize, EntryCount - start);
                if (danger && start == 0)
                {
                    string name = string.IsNullOrWhiteSpace(material.displayName)
                        ? material.materialId : material.displayName;
                    GetRewardRow(index++).SetData(material.icon, name,
                        $"×{currentReport.actualDangerMaterialAmount:N0}  （危険ルート）");
                }
                for (int i = Math.Max(0, start - offset); i < end - offset; i++)
                {
                    DungeonEquipmentAward award = currentReport.equipment[i];
                    if (award == null) continue;
                    EquipmentSO definition = award.definition;
                    string label = definition == null ? "装備" :
                        string.IsNullOrWhiteSpace(definition.displayName) ? definition.equipmentId : definition.displayName;
                    GetRewardRow(index++).SetData(definition != null ? definition.icon : null,
                        label + EquipmentDropOptions.Stars(award.dropOptions?.Length ?? 0),
                        $"Lv.{award.level}" +
                        (award.fromDangerRoute ? "  （危険ルート）" : string.Empty) +
                        (award.wasAutoSold ? "  （自動売却済）" : string.Empty),
                        () => OpenEquipmentDetail(award));
                }
            }
            for (int i = index; i < rewardRows.Count; i++)
            {
                rewardRows[i].SetData(null, string.Empty, string.Empty);
                rewardRows[i].gameObject.SetActive(false);
            }
            if (equipmentContent != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(equipmentContent);
            if (equipmentScroll != null)
            {
                equipmentScroll.StopMovement();
                equipmentScroll.verticalNormalizedPosition = 1f;
            }
        }

        private RewardItemRowUI GetRewardRow(int index)
        {
            if (index >= rewardRows.Count)
                rewardRows.Add(Instantiate(equipmentRowPrefab, equipmentContent));

            RewardItemRowUI row = rewardRows[index];
            row.gameObject.SetActive(true);
            return row;
        }

        public void Close()
        {
            gameObject.SetActive(false);
            returnCallback = null;
            retryCallback = null;
        }
        private void Return()
        {
            if (usedReturn) return;
            usedReturn = true;
            SetButtonsInteractable(false);
            returnCallback?.Invoke();
        }
        private void Retry()
        {
            if (usedReturn || retryCallback == null) return;
            usedReturn = true;
            SetButtonsInteractable(false);
            if (!retryCallback())
            {
                usedReturn = false;
                SetButtonsInteractable(true);
            }
        }
        private void SetButtonsInteractable(bool enabled)
        {
            if (returnButton != null) returnButton.interactable = enabled;
            if (retryButton != null) retryButton.interactable = enabled && retryCallback != null;
        }
        private void OpenEquipmentDetail(DungeonEquipmentAward award)
        {
            if (award == null || usedReturn) return;
            if (detailPanel != null) detailPanel.Close();
            detailPanel = DungeonEquipmentDetailPanelUI.Show(transform, award);
            if (detailPanel != null)
                MenuTutorialPanelUI.ShowOnce(MenuTutorialId.DungeonRewardEquipment, detailPanel.transform);
        }
    }
}
