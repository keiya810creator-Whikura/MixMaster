using System;
using System.Collections.Generic;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // Lazily created once per screen canvas. It never opens the monster
    // inventory: the existing individual detail view is borrowed in place
    // and restored to its original inactive parent when closed.
    internal sealed class SelectionNotebookPanel : MonoBehaviour
    {
        private static SelectionNotebookPanel instance;
        private readonly List<string> recentIds = new List<string>(SelectionNotebookHistory.Capacity);
        private readonly Row[] rows = new Row[SelectionNotebookHistory.PageSize];
        private MonsterManager monsters;
        private GameManager game;
        private MonsterCatalogSO catalog;
        private OwnedMonsterListUI inventory;
        private RectTransform safeFrame;
        private InventoryBottomSheet sheet;
        private TMP_Text hint, pageLabel;
        private Button previous, next, refresh;
        private int page;
        private bool subscribed, newerAvailable, rowsDirty, closing;
        private float lastWidth = -1f;
        private OwnedMonsterDetailUI borrowedDetail;
        private Transform originalParent;
        private int originalSibling;
        private Vector2 originalAnchorMin, originalAnchorMax, originalPivot, originalSize;
        private Vector3 originalPosition, originalScale;
        private Quaternion originalRotation;

        private sealed class Row
        {
            internal Button Button;
            internal Image Portrait;
            internal TMP_Text Name, Total, Values;
            internal string Id;
        }

        internal static bool TryOpen()
        {
            MonsterManager manager = GameManager.Instance?.GetComponent<MonsterManager>() ??
                FindFirstObjectByType<MonsterManager>();
            if (manager == null) return false;
            var owner = FindFirstObjectByType<OwnedMonsterListUI>(FindObjectsInactive.Include);
            var canvas = owner != null ? owner.GetComponentInParent<Canvas>(true) : null;
            if (canvas == null || owner.ResolveDetailPanel() == null) return false;
            var root = canvas.rootCanvas;
            if (root == null || !root.gameObject.activeInHierarchy) return false;
            if (instance == null || instance.transform.parent != root.transform)
            {
                if (instance != null) instance.Close();
                var go = new GameObject("SelectionNotebookPanel", typeof(RectTransform), typeof(Image));
                go.SetActive(false);
                go.layer = root.gameObject.layer;
                go.transform.SetParent(root.transform, false);
                var rect = (RectTransform)go.transform;
                MonsterInventoryLayout.Stretch(rect, 0f, 0f, 0f, 0f);
                go.GetComponent<Image>().color = Color.clear; // block touches beyond safe area too
                instance = go.AddComponent<SelectionNotebookPanel>();
                instance.Build();
            }
            if (instance.monsters != manager) instance.Unsubscribe();
            instance.inventory = owner;
            instance.monsters = manager;
            instance.game = GameManager.Instance;
            instance.catalog = MonsterCatalogSO.Load();
            instance.Open();
            return true;
        }

        private void Build()
        {
            var frameObject = new GameObject("SafeArea", typeof(RectTransform));
            frameObject.layer = gameObject.layer;
            frameObject.transform.SetParent(transform, false);
            safeFrame = (RectTransform)frameObject.transform;
            MonsterInventoryLayout.Stretch(safeFrame, 0f, 0f, 0f, 0f);
            frameObject.AddComponent<SafeAreaLayout>();
            sheet = InventoryBottomSheet.Create(safeFrame, "NotebookSheet", Close);
            sheet.Title.text = "厳選ノート";
            hint = InventoryUiFactory.Text(sheet.Content, "Hint", "", Vector2.zero, Vector2.zero, 32f);
            pageLabel = InventoryUiFactory.Text(sheet.Content, "Page", "", Vector2.zero, Vector2.zero, 32f);
            previous = NewButton("Previous", "前へ", () => { page--; RenderPage(true); });
            next = NewButton("Next", "次へ", () => { page++; RenderPage(true); });
            refresh = NewButton("Refresh", "最新に更新", CaptureAndShow);
            for (int i = 0; i < rows.Length; i++) rows[i] = CreateRow(i);
        }

        private Button NewButton(string id, string text, Action click)
        {
            var button = InventoryUiFactory.Button(sheet.Content, id, text, Vector2.zero, new Vector2(200f, 72f));
            button.onClick.AddListener(() => click());
            return button;
        }

        private Row CreateRow(int index)
        {
            var go = new GameObject("Recent" + index, typeof(RectTransform), typeof(Image), typeof(Button));
            go.layer = gameObject.layer;
            go.transform.SetParent(sheet.Content, false);
            var background = go.GetComponent<Image>();
            background.color = new Color(.14f, .22f, .30f, 1f);
            var button = go.GetComponent<Button>();
            button.targetGraphic = background;
            var portraitObject = new GameObject("Portrait", typeof(RectTransform), typeof(Image));
            portraitObject.layer = gameObject.layer;
            portraitObject.transform.SetParent(go.transform, false);
            var portrait = portraitObject.GetComponent<Image>();
            portrait.preserveAspect = true;
            portrait.raycastTarget = false;
            var row = new Row
            {
                Button = button,
                Portrait = portrait,
                Name = InventoryUiFactory.Text(go.transform, "Name", "", Vector2.zero, Vector2.zero, 36f),
                Total = InventoryUiFactory.Text(go.transform, "Total", "", Vector2.zero, Vector2.zero, 36f),
                Values = InventoryUiFactory.Text(go.transform, "Values", "", Vector2.zero, Vector2.zero, 30f)
            };
            row.Name.richText = row.Total.richText = row.Values.richText = true;
            button.onClick.AddListener(() => OpenDetails(row.Id));
            return row;
        }

        private void Open()
        {
            if (borrowedDetail != null) ReturnDetail();
            closing = false;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            safeFrame.GetComponent<SafeAreaLayout>()?.Apply();
            Subscribe();
            CaptureAndShow();
            GameAudio.Play(SoundCue.Confirm);
        }

        private void Subscribe()
        {
            if (subscribed || monsters == null) return;
            monsters.MonsterObtained += OnObtained;
            monsters.MonsterSold += OnSold;
            monsters.MonstersBulkSold += OnBulkSold;
            if (game != null) game.ModeChanged += OnModeChanged;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (subscribed && monsters != null)
            {
                monsters.MonsterObtained -= OnObtained;
                monsters.MonsterSold -= OnSold;
                monsters.MonstersBulkSold -= OnBulkSold;
            }
            if (subscribed && game != null) game.ModeChanged -= OnModeChanged;
            subscribed = false;
        }

        private void OnModeChanged(GameMode mode) => Close();

        // Keep the current page stable while combat continues. New acquisitions
        // are shown on the next open or an explicit refresh, not by jumping
        // the list underneath a player's finger.
        private void OnObtained(OwnedMonsterRecord record)
        {
            if (newerAvailable) return;
            newerAvailable = true;
            refresh.GetComponentInChildren<TMP_Text>(true).text = "新着あり・更新";
            refresh.GetComponent<Image>().color = new Color(.19f, .50f, .35f);
        }

        private void OnSold(string id)
        {
            if (recentIds.Contains(id)) rowsDirty = true;
        }

        private void OnBulkSold() => rowsDirty = true;

        private void CaptureAndShow()
        {
            SelectionNotebookHistory.Capture(monsters?.OwnedMonsters, record => record?.uniqueId, recentIds);
            page = 0;
            newerAvailable = rowsDirty = false;
            refresh.GetComponentInChildren<TMP_Text>(true).text = "最新に更新";
            refresh.GetComponent<Image>().color = new Color(.23f, .34f, .42f);
            hint.text = recentIds.Count == 0
                ? "まだ所持中の獲得個体がいません。"
                : $"直近の所持中の獲得個体 {recentIds.Count}体（最新順）\n金=MAX、青=90以上。タップで個体詳細。自動売却済みは含みません。";
            RenderPage(true);
        }

        private void RenderPage(bool resetScroll)
        {
            int pages = SelectionNotebookHistory.PageCount(recentIds.Count);
            page = Mathf.Clamp(page, 0, pages - 1);
            pageLabel.text = (page + 1) + " / " + pages;
            previous.interactable = page > 0;
            next.interactable = page + 1 < pages;
            for (int i = 0; i < rows.Length; i++)
            {
                int index = page * rows.Length + i;
                var row = rows[i];
                bool visible = index < recentIds.Count;
                row.Button.gameObject.SetActive(visible);
                row.Id = visible ? recentIds[index] : null;
                if (!visible)
                {
                    row.Portrait.sprite = null;
                    continue;
                }
                BindRow(row, monsters?.FindOwnedMonster(row.Id));
            }
            float height = Layout();
            if (resetScroll || !sheet.IsOpen) sheet.Show(height, resetScroll);
            else sheet.RefreshHeight(height);
        }

        private void BindRow(Row row, OwnedMonsterRecord record)
        {
            row.Button.interactable = record != null;
            if (record == null)
            {
                row.Portrait.sprite = null;
                row.Portrait.enabled = false;
                row.Name.text = "所持していません";
                row.Total.text = "売却・配合等で手放した個体";
                row.Values.text = "";
                return;
            }
            MonsterSO species = catalog?.GetMonster(record.monsterId);
            string speciesName = species != null && !string.IsNullOrWhiteSpace(species.displayName)
                ? species.displayName : record.monsterId;
            TitleSO title = catalog?.GetTitle(record.titleId);
            string titleName = title != null && !string.IsNullOrWhiteSpace(title.displayName)
                ? "《" + title.displayName + "》" : "";
            row.Name.text = titleName + MonsterNameBadge.Format(record, speciesName);
            row.Portrait.sprite = MonsterAppearance.Portrait(record, catalog);
            row.Portrait.enabled = row.Portrait.sprite != null;
            var iv = record.individualValues;
            if (iv == null)
            {
                row.Total.text = "個体値データなし";
                row.Values.text = "";
                return;
            }
            int total = MonsterAutoSellRules.Total(iv);
            string sum = total.ToString("N0");
            if (total == MonsterAutoSellRules.MaximumTotal) sum = "<color=#FFD700><b>" + sum + "</b></color>";
            else if (total >= 990) sum = "<color=#55E0FF><b>" + sum + "</b></color>";
            row.Total.text = "合計 " + sum + " / 1,100";
            row.Values.text = "HP " + Iv(iv.hp) + "　MP " + Iv(iv.mp) + "　攻撃 " + Iv(iv.attack) +
                "\n魔力 " + Iv(iv.magic) + "　防御 " + Iv(iv.defense) + "　魔防 " + Iv(iv.magicDefense) +
                "\nクリ率 " + Iv(iv.criticalRate) + "　クリ倍 " + Iv(iv.criticalMultiplier) + "　移動 " + Iv(iv.moveSpeed) +
                "\n攻速 " + Iv(iv.attackSpeed) + "　射程 " + Iv(iv.attackRange);
        }

        private static string Iv(int raw)
        {
            int value = MonsterIndividualValues.Clamp(raw);
            return value == 100 ? "<color=#FFD700><b>100</b></color>" :
                value >= 90 ? "<color=#55E0FF>" + value + "</color>" : value.ToString();
        }

        private float Layout()
        {
            lastWidth = MonsterInventoryLayout.Width(safeFrame);
            float width = Mathf.Max(200f, lastWidth - 48f);
            const float pad = 16f, gap = 10f;
            float inner = width - pad * 2f, y = pad;
            y += MonsterInventoryLayout.Text(hint, pad, y, inner, 30f) + gap;
            y += MonsterInventoryLayout.Button(refresh, pad, y, inner) + gap;
            float buttonWidth = (inner - 2f * gap) / 3f;
            float prevH = MonsterInventoryLayout.Button(previous, pad, y, buttonWidth);
            float nextH = MonsterInventoryLayout.Button(next, pad + 2f * (buttonWidth + gap), y, buttonWidth);
            MonsterInventoryLayout.Style(pageLabel, 32f, TextAlignmentOptions.Center);
            float pageH = MonsterInventoryLayout.Measure(pageLabel, buttonWidth, 68f);
            float controlsH = Mathf.Max(pageH, Mathf.Max(prevH, nextH));
            MonsterInventoryLayout.Place(pageLabel.rectTransform, pad + buttonWidth + gap, y, buttonWidth, controlsH);
            y += controlsH + gap;
            foreach (var row in rows)
            {
                if (!row.Button.gameObject.activeSelf) continue;
                const float rowPad = 12f;
                float portraitSize = Mathf.Min(126f, inner * .25f);
                MonsterInventoryLayout.Place(row.Portrait.rectTransform, rowPad, rowPad, portraitSize, portraitSize);
                float x = rowPad + portraitSize + gap;
                float textWidth = Mathf.Max(1f, inner - x - rowPad);
                float top = rowPad;
                top += MonsterInventoryLayout.Text(row.Name, x, top, textWidth, 34f) + 3f;
                top += MonsterInventoryLayout.Text(row.Total, x, top, textWidth, 36f) + 3f;
                top += MonsterInventoryLayout.Text(row.Values, x, top, textWidth, 30f);
                float rowH = Mathf.Max(top + rowPad, portraitSize + 2f * rowPad);
                MonsterInventoryLayout.Place((RectTransform)row.Button.transform, pad, y, inner, rowH);
                y += rowH + gap;
            }
            return y + pad;
        }

        private void OpenDetails(string id)
        {
            if (borrowedDetail != null || string.IsNullOrEmpty(id)) return;
            OwnedMonsterRecord record = monsters?.FindOwnedMonster(id);
            if (record == null) { rowsDirty = true; return; }
            var detail = inventory != null ? inventory.ResolveDetailPanel() : null;
            if (detail == null || detail.gameObject.activeInHierarchy || !(detail.transform is RectTransform rect))
            {
                GameAudio.Play(SoundCue.Error);
                return;
            }

            detail.Hide(); // ensure reparenting does not enable the old panel
            originalParent = rect.parent;
            originalSibling = rect.GetSiblingIndex();
            originalAnchorMin = rect.anchorMin;
            originalAnchorMax = rect.anchorMax;
            originalPivot = rect.pivot;
            originalSize = rect.sizeDelta;
            originalPosition = rect.anchoredPosition3D;
            originalScale = rect.localScale;
            originalRotation = rect.localRotation;
            borrowedDetail = detail;
            rect.SetParent(safeFrame, false);
            rect.SetAsLastSibling();
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            rect.pivot = new Vector2(.5f, .5f);
            MonsterInventoryLayout.Stretch(rect, 0f, 0f, 0f, 0f);
            try
            {
                detail.SetReadOnlyMode(false);
                detail.Show(record, catalog, true);
            }
            catch (Exception error)
            {
                ReturnDetail();
                Debug.LogWarning("[SelectionNotebook] 個体詳細を開けません: " + error.Message, this);
                GameAudio.Play(SoundCue.Error);
            }
        }

        private void ReturnDetail()
        {
            var detail = borrowedDetail;
            borrowedDetail = null;
            if (detail == null) return;
            detail.Hide();
            if (originalParent != null && detail.transform is RectTransform rect)
            {
                rect.SetParent(originalParent, false);
                rect.SetSiblingIndex(originalSibling);
                rect.anchorMin = originalAnchorMin;
                rect.anchorMax = originalAnchorMax;
                rect.pivot = originalPivot;
                rect.sizeDelta = originalSize;
                rect.anchoredPosition3D = originalPosition;
                rect.localScale = originalScale;
                rect.localRotation = originalRotation;
            }
            originalParent = null;
        }

        private void LateUpdate()
        {
            if (inventory == null || monsters == null) { Close(); return; }
            if (borrowedDetail != null)
            {
                if (!borrowedDetail.gameObject.activeSelf || borrowedDetail.SelectedRecord == null ||
                    monsters.FindOwnedMonster(borrowedDetail.SelectedRecord.uniqueId) == null)
                {
                    ReturnDetail();
                    rowsDirty = true;
                }
                else return; // preserve the note's exact page underneath details
            }
            if (rowsDirty)
            {
                rowsDirty = false;
                RenderPage(false);
            }
            else if (sheet.IsOpen && Mathf.Abs(lastWidth - MonsterInventoryLayout.Width(safeFrame)) > .5f)
                sheet.RefreshHeight(Layout());
        }

        private void Close()
        {
            if (closing) return;
            closing = true;
            ReturnDetail();
            Unsubscribe();
            sheet?.HideImmediate();
            GameAudio.Play(SoundCue.Back);
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            Unsubscribe();
            ReturnDetail();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            ReturnDetail();
            if (instance == this) instance = null;
        }
    }
}
