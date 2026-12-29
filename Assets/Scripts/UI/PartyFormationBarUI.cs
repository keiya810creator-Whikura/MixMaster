using System;
using System.Collections.Generic;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class PartyFormationBarUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text partyCountText;
        [SerializeField] private Button[] slotButtons = new Button[3];
        [SerializeField] private Image[] slotIcons = new Image[3];
        [SerializeField] private TMP_Text[] slotNames = new TMP_Text[3];
        [SerializeField] private Button clearAllButton;

        private readonly Color[] emptySlotColors = new Color[3];

        private MonsterManager manager;
        private MonsterCatalogSO catalog;
        private OwnedMonsterListUI listUI;
        private bool isSubscribed;
        private bool pinned;
        private bool initialized;

        private void Awake()
        {
            listUI = GetComponentInParent<OwnedMonsterListUI>();
            EnsureClearAllButton();
            if (clearAllButton != null)
                clearAllButton.onClick.AddListener(ClearAllParty);

            for (int i = 0; i < slotButtons.Length; i++)
            {
                if (slotButtons[i] == null)
                    continue;

                if (i < emptySlotColors.Length &&
                    slotButtons[i].targetGraphic is Image background)
                    emptySlotColors[i] = background.color;

                int index = i;
                slotButtons[i].onClick.AddListener(
                    () => OpenMemberAt(index));
            }
            initialized = true;
        }

        private void OnEnable()
        {
            Subscribe();
            Refresh();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            if (clearAllButton != null)
                clearAllButton.onClick.RemoveListener(ClearAllParty);
        }

        private void ClearAllParty()
        {
            if (manager == null)
                manager = FindFirstObjectByType<MonsterManager>();

            manager?.ClearParty();
        }

        private void EnsureClearAllButton()
        {
            if (clearAllButton != null)
                return;

            Transform existing = transform.Find("ClearAllPartyButton");
            if (existing != null)
                clearAllButton = existing.GetComponent<Button>();

            if (clearAllButton != null)
                return;

            GameObject go = new GameObject(
                "ClearAllPartyButton",
                typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.one;
            rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-12f, -7f);
            rect.sizeDelta = new Vector2(165f, 38f);

            Image background = go.GetComponent<Image>();
            background.color = new Color(0.36f, 0.23f, 0.24f, 1f);

            GameObject labelObject = new GameObject(
                "Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObject.transform.SetParent(go.transform, false);

            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
            label.text = "編成一括解除";
            label.fontSize = 22f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.raycastTarget = false;

            clearAllButton = go.GetComponent<Button>();
        }

        public void SetReferences(
            TMP_Text count,
            Button[] buttons,
            Image[] icons,
            TMP_Text[] names)
        {
            partyCountText = count;
            slotButtons = buttons;
            slotIcons = icons;
            slotNames = names;
        }

        private void Subscribe()
        {
            if (manager == null)
                manager = FindFirstObjectByType<MonsterManager>();

            if (manager == null || isSubscribed)
                return;

            manager.PartyChanged += Refresh;
            isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!isSubscribed)
                return;

            if (manager != null)
                manager.PartyChanged -= Refresh;

            isSubscribed = false;
        }

        public void Refresh()
        {
            Subscribe();

            if (catalog == null)
                catalog = MonsterCatalogSO.Load();

            if (manager == null)
                return;

            IReadOnlyList<string> ids = manager.PartyMonsterUniqueIds;
            if (clearAllButton != null)
                clearAllButton.interactable = ids.Count > 0;

            if (partyCountText != null)
                partyCountText.text =
                    "パーティ " + ids.Count + "/" +
                    manager.MaxPartySize;

            for (int i = 0; i < 3; i++)
            {
                OwnedMonsterRecord record =
                    i < ids.Count
                        ? manager.FindOwnedMonster(ids[i])
                        : null;

                MonsterSO monster = record != null && catalog != null
                    ? catalog.GetMonster(record.monsterId)
                    : null;

                Sprite sprite = monster != null
                    ? (monster.icon != null
                        ? monster.icon
                        : monster.sprite)
                    : null;

                if (slotIcons != null && i < slotIcons.Length &&
                    slotIcons[i] != null)
                {
                    slotIcons[i].sprite = sprite;
                    slotIcons[i].enabled = sprite != null;
                }

                if (slotNames != null && i < slotNames.Length &&
                    slotNames[i] != null)
                {
                    string displayName = monster != null
                        ? (!string.IsNullOrWhiteSpace(monster.displayName)
                            ? monster.displayName
                            : record.monsterId)
                        : (record != null ? record.monsterId : "空き枠");

                    TitleSO title = record != null && catalog != null
                        ? catalog.GetTitle(record.titleId)
                        : null;

                    // Keep the compact pinned card readable. Full title
                    // remains accessible from the member detail on tap.
                    if (title != null && !pinned)
                    {
                        string titleName = !string.IsNullOrWhiteSpace(
                            title.displayName) ? title.displayName : title.titleId;

                        displayName = "《" + titleName + "》" + displayName;
                    }

                    slotNames[i].richText = true;
                    slotNames[i].text = (i + 1) + ". " + MonsterNameBadge.Append(displayName, record) +
                        (record != null ? " Lv." + record.level : "");
                }

                if (slotButtons != null && i < slotButtons.Length &&
                    slotButtons[i] != null)
                {
                    Button button = slotButtons[i];
                    button.interactable = record != null;

                    // Same colors as party drop/damage text (red/blue/green).
                    Color slotColor = i < emptySlotColors.Length
                        ? emptySlotColors[i] : Color.white;
                    if (record != null)
                    {
                        MaterialDropSourceType source = i == 0
                            ? MaterialDropSourceType.Party1
                            : i == 1
                                ? MaterialDropSourceType.Party2
                                : MaterialDropSourceType.Party3;
                        slotColor = MaterialDropLogUI.GetSourceColor(source);
                    }

                    if (button.targetGraphic is Image background)
                        background.color = slotColor;
                }
            }
            listUI?.RequestPartyChromeLayout();
        }

        internal float LayoutPinned(RectTransform host, float left, float top, float width)
        {
            if (host == null) return 0f;
            RectTransform bar = (RectTransform)transform;
            if (bar.parent != host) bar.SetParent(host, false);
            if (!pinned)
            {
                pinned = true;
                // Refresh once after adopting the compact title format.
                if (initialized) Refresh();
            }
            EnsureClearAllButton();
            const float gap = 8f;
            float clearWidth = Mathf.Min(250f, width * .42f);
            if (partyCountText != null && partyCountText.transform.parent != bar)
                partyCountText.transform.SetParent(bar, false);
            if (clearAllButton != null && clearAllButton.transform.parent != bar)
                clearAllButton.transform.SetParent(bar, false);
            float countH = MonsterInventoryLayout.Text(partyCountText, 8f, 0f, width - clearWidth - 24f, 36f);
            float clearH = MonsterInventoryLayout.Button(clearAllButton, width - clearWidth, 0f, clearWidth);
            float y = Mathf.Max(countH, clearH) + gap;
            float col = Mathf.Max(1f, (width - gap * 2f) / 3f);
            float cardH = 122f;
            for (int i = 0; i < slotButtons.Length; i++)
            {
                Button button = slotButtons[i];
                if (button == null) continue;
                if (button.transform.parent != bar) button.transform.SetParent(bar, false);
                TMP_Text name = i < slotNames.Length ? slotNames[i] : null;
                Image icon = i < slotIcons.Length ? slotIcons[i] : null;
                float portrait = Mathf.Min(78f, col * .30f);
                float textWidth = Mathf.Max(20f, col - portrait - 24f);
                if (name != null)
                {
                    if (name.transform.parent != button.transform)
                        name.transform.SetParent(button.transform, false);
                    MonsterInventoryLayout.Style(name, 30f, TextAlignmentOptions.MidlineLeft);
                    cardH = Mathf.Max(cardH, MonsterInventoryLayout.Measure(name, textWidth, 60f) + 16f);
                }
                if (icon != null)
                {
                    if (icon.transform.parent != button.transform)
                        icon.transform.SetParent(button.transform, false);
                    MonsterInventoryLayout.Place(icon.rectTransform, 8f, 12f, portrait, portrait);
                    icon.preserveAspect = true;
                    icon.raycastTarget = false;
                }
            }
            for (int i = 0; i < slotButtons.Length; i++)
            {
                Button button = slotButtons[i];
                if (button == null) continue;
                MonsterInventoryLayout.Place((RectTransform)button.transform, i * (col + gap), y, col, cardH);
                TMP_Text name = i < slotNames.Length ? slotNames[i] : null;
                if (name != null)
                {
                    float portrait = Mathf.Min(78f, col * .30f);
                    MonsterInventoryLayout.Place(name.rectTransform, portrait + 16f, 8f,
                        Mathf.Max(20f, col - portrait - 24f), cardH - 16f);
                    name.raycastTarget = false;
                }
            }
            float height = y + cardH + 4f;
            MonsterInventoryLayout.Place(bar, left, top, width, height);
            return height;
        }

        private void OpenMemberAt(int index)
        {
            if (manager == null || index < 0 ||
                index >= manager.PartyMonsterUniqueIds.Count)
                return;

            OwnedMonsterRecord record =
                manager.FindOwnedMonster(
                    manager.PartyMonsterUniqueIds[index]);

            if (record == null)
                return;

            if (listUI == null)
                listUI = GetComponentInParent<OwnedMonsterListUI>();

            if (listUI != null)
                listUI.OpenDetail(record);
        }
    }
}
