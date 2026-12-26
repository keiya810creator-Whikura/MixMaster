using System;
using MixMaster.Core;
using MixMaster.Combat;
using MixMaster.Player;
using MixMaster.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>
    /// Six town-only facility shortcuts, using the actual rendered sprites and
    /// access components from the active village. No scene or asset duplicates.
    /// </summary>
    internal sealed class VillageFacilityShortcuts
    {
        private static readonly MapBuildingType[] Types =
        {
            MapBuildingType.ConsumableShop, MapBuildingType.BreedingShop,
            MapBuildingType.Blacksmith, MapBuildingType.MaterialDelivery,
            MapBuildingType.Reincarnation, MapBuildingType.TeleportCircle
        };
        private static readonly string[] Names =
        {
            "消耗品屋", "配合屋", "鍛冶屋", "納品屋", "転生の祭壇", "転移魔方陣"
        };
        private const float Size = 112f;
        private const float Gap = 8f;
        private const float CaptionHeight = 25f;
        private const float CaptionToButton = 3f;
        private const float RowHeight = CaptionHeight + CaptionToButton + Size;

        private readonly MapBuildingUIRouter router;
        private readonly MapBuildingAccess[] buildings = new MapBuildingAccess[Types.Length];
        private readonly Button[] buttons = new Button[Types.Length];
        private readonly Image[] icons = new Image[Types.Length];
        private readonly TMP_Text[] labels = new TMP_Text[Types.Length];
        private TilemapMapRoot village;
        private PlayerController player;
        private RectTransform root, host, minimapPanel, minimapToggle;
        private readonly Vector3[] corners = new Vector3[4];
        private float nextLookup;
        private string boundMapId;

        internal VillageFacilityShortcuts(MapBuildingUIRouter owner) => router = owner;

        private static bool IsTown => GameManager.Instance != null &&
            GameManager.Instance.CurrentMode == GameMode.Town;

        private static bool ValidVillage(TilemapMapRoot map)
        {
            if (!IsTown || map == null || !map.isActiveAndEnabled) return false;
            if (map.MapDefinition != null && !map.MapDefinition.isTown) return false;
            if (map.MapDefinition == null && map.name != "TilemapMap_村") return false;
            string id = map.MapDefinition != null ? map.MapDefinition.mapId : map.name;
            return string.Equals(GameManager.Instance.CurrentMapId, id, StringComparison.OrdinalIgnoreCase);
        }

        private static bool ValidPlayer(PlayerController traveler)
        {
            if (traveler == null || !traveler.isActiveAndEnabled || Time.timeScale <= 0f) return false;
            var actor = traveler.GetComponent<PlayerAutoAttack>();
            if (actor != null && !actor.IsAlive) return false;
            return GameManager.Instance?.GetComponent<PlayerManager>()?.CurrentHp != 0L;
        }

        internal static bool CanTravel(TilemapMapRoot map, PlayerController traveler, MapBuildingAccess building)
        {
            return ValidVillage(map) && ValidPlayer(traveler) &&
                building != null && building.isActiveAndEnabled &&
                Array.IndexOf(Types, building.BuildingType) >= 0 &&
                building.GetComponentInParent<TilemapMapRoot>() == map &&
                map.gameObject.scene == traveler.gameObject.scene;
        }

        internal void Tick()
        {
            if (!IsTown)
            {
                Hide();
                village = null;
                boundMapId = null;
                nextLookup = 0f;
                return;
            }
            if (router.IsOpen || MapBuildingAccess.AccessSuppressed || Time.timeScale <= 0f)
            { Hide(); return; }

            // Cache the scene references. Only search again on village
            // entry, missing references, or a bounded retry on older scenes.
            if (!ValidVillage(village) || !ValidPlayer(player) || root == null ||
                boundMapId != GameManager.Instance.CurrentMapId || MissingBuilding())
            {
                if (Time.unscaledTime < nextLookup)
                {
                    if (!ValidVillage(village) || !ValidPlayer(player) || root == null) Hide();
                    else ShowFitted();
                    return;
                }
                nextLookup = Time.unscaledTime + .65f;
                if (!ValidPlayer(player)) player = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
                if (!ValidVillage(village) || boundMapId != GameManager.Instance.CurrentMapId)
                {
                    village = null;
                    if (player != null)
                        foreach (var candidate in UnityEngine.Object.FindObjectsByType<TilemapMapRoot>(FindObjectsSortMode.None))
                            if (ValidVillage(candidate) && candidate.gameObject.scene == player.gameObject.scene)
                            { village = candidate; break; }
                    boundMapId = GameManager.Instance.CurrentMapId;
                }
                if (!ValidVillage(village) || !ValidPlayer(player)) { Hide(); return; }
                Build();
                if (root == null) return;
                BindBuildings();
            }

            ShowFitted();
        }

        private bool MissingBuilding()
        {
            foreach (var building in buildings)
                if (building == null || !building.isActiveAndEnabled) return true;
            return false;
        }

        private void Build()
        {
            if (root != null && host != null) return;

            var joystick = UnityEngine.Object.FindFirstObjectByType<FloatingJoystick>();
            var touch = joystick != null ? joystick.TouchArea : null;
            host = touch != null ? touch.parent as RectTransform : null;
            bool fieldHud = host != null && host.GetComponentInParent<Canvas>() != null;
            if (!fieldHud)
            {
                host = null;
                foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    if (!canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace) continue;
                    host = canvas.transform.Find("SafeAreaHUD") as RectTransform ??
                        SafeAreaLayout.ContentRoot(canvas.transform) as RectTransform;
                    if (host != null) break;
                }
            }
            if (host == null) return;
            if (EventSystem.current == null)
                new GameObject("MapBuildingEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var go = new GameObject("VillageFacilityShortcuts", typeof(RectTransform));
            go.layer = host.gameObject.layer;
            root = (RectTransform)go.transform;
            root.SetParent(host, false);
            // Joystick is underneath the icons so taps do not become movement;
            // all other screens retain their existing draw/raycast order above.
            if (fieldHud) root.SetSiblingIndex(touch.GetSiblingIndex() + 1);
            else
            {
                var footer = host.Find("Bottom");
                root.SetSiblingIndex(footer != null ? footer.GetSiblingIndex() + 1 : 0);
            }
            root.anchorMin = root.anchorMax = root.pivot = Vector2.zero;
            float footerHeight = !fieldHud && host.Find("Bottom") is RectTransform footerRect
                ? footerRect.rect.height : (!fieldHud ? 200f : 0f);
            root.anchoredPosition = new Vector2(14f, 12f + footerHeight);
            root.sizeDelta = new Vector2(Size, Types.Length * RowHeight + (Types.Length - 1) * Gap);
            var fontSource = host.GetComponentInChildren<TMP_Text>(true);
            var minimap = host.GetComponentInChildren<MinimapHUD>(true);
            if (minimap != null)
            {
                minimapPanel = minimap.transform.Find("MapPanel") as RectTransform;
                minimapToggle = minimap.transform.Find("Toggle") as RectTransform;
            }

            for (int i = 0; i < Types.Length; i++)
            {
                int slot = i;
                float top = -i * (RowHeight + Gap);
                // The caption is outside the square button; it never covers
                // the facility's sprite and does not intercept joystick taps.
                var captionObject = new GameObject(Types[i] + "Name", typeof(RectTransform), typeof(Image));
                captionObject.layer = root.gameObject.layer;
                captionObject.transform.SetParent(root, false);
                var captionRect = (RectTransform)captionObject.transform;
                InventoryUiFactory.TopLeft(captionRect, new Vector2(0f, top), new Vector2(Size, CaptionHeight));
                var captionBackground = captionObject.GetComponent<Image>();
                captionBackground.color = new Color(.08f, .14f, .20f, .85f);
                captionBackground.raycastTarget = false;
                var caption = InventoryUiFactory.Text(captionRect, "Label", Names[i], Vector2.zero,
                    new Vector2(Size, CaptionHeight), 21f);
                caption.gameObject.layer = captionObject.layer;
                InventoryUiFactory.Stretch(caption.rectTransform);
                caption.rectTransform.offsetMin = new Vector2(2f, 0f);
                caption.rectTransform.offsetMax = new Vector2(-2f, 0f);
                caption.alignment = TextAlignmentOptions.Center;
                caption.fontSizeMin = 16f;
                caption.fontSizeMax = 21f;
                caption.raycastTarget = false;
                if (fontSource != null && fontSource.font != null) caption.font = fontSource.font;

                var button = buttons[i] = InventoryUiFactory.Button(root, Types[i].ToString(), Names[i],
                    new Vector2(0f, top - CaptionHeight - CaptionToButton), new Vector2(Size, Size));
                button.gameObject.layer = root.gameObject.layer;
                var background = button.GetComponent<Image>();
                background.color = new Color(.17f, .25f, .36f, .96f);
                var label = labels[i] = button.GetComponentInChildren<TMP_Text>(true);
                label.gameObject.layer = button.gameObject.layer;
                label.fontSize = label.fontSizeMax = 20f;
                label.fontSizeMin = 14f;
                label.raycastTarget = false;
                if (fontSource != null && fontSource.font != null) label.font = fontSource.font;

                var iconObject = new GameObject("FacilitySprite", typeof(RectTransform), typeof(Image));
                iconObject.layer = button.gameObject.layer;
                iconObject.transform.SetParent(button.transform, false);
                var rect = (RectTransform)iconObject.transform;
                InventoryUiFactory.Stretch(rect);
                rect.offsetMin = new Vector2(6f, 6f);
                rect.offsetMax = new Vector2(-6f, -6f);
                var image = icons[i] = iconObject.GetComponent<Image>();
                image.preserveAspect = true;
                image.raycastTarget = false;
                button.onClick.AddListener(() => Click(slot));
            }
        }

        private void ShowFitted()
        {
            if (root == null || host == null) return;
            // Some shorter portrait screens leave less room below the open
            // minimap. Fit the whole column (including names and button gaps)
            // within the actual unobstructed area instead of covering the map.
            float left = host.rect.xMin + root.anchoredPosition.x;
            float right = left + Size;
            float bottom = host.rect.yMin + root.anchoredPosition.y;
            float top = host.rect.yMax;
            void Limit(RectTransform obstacle)
            {
                if (obstacle == null || !obstacle.gameObject.activeInHierarchy) return;
                obstacle.GetWorldCorners(corners);
                float x0 = float.PositiveInfinity, x1 = float.NegativeInfinity;
                float y0 = float.PositiveInfinity, y1 = float.NegativeInfinity;
                for (int i = 0; i < corners.Length; i++)
                {
                    Vector3 local = host.InverseTransformPoint(corners[i]);
                    x0 = Mathf.Min(x0, local.x); x1 = Mathf.Max(x1, local.x);
                    y0 = Mathf.Min(y0, local.y); y1 = Mathf.Max(y1, local.y);
                }
                if (x1 > left && x0 < right && y1 > bottom)
                    top = Mathf.Min(top, y0);
            }
            Limit(minimapPanel);
            Limit(minimapToggle);
            float available = top - bottom - Gap;
            if (available <= 0f) { Hide(); return; }
            float scale = Mathf.Min(1f, available / root.sizeDelta.y);
            var desired = new Vector3(scale, scale, 1f);
            if (root.localScale != desired) root.localScale = desired;
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        }

        private void BindBuildings()
        {
            Array.Clear(buildings, 0, buildings.Length);
            foreach (var access in village.GetComponentsInChildren<MapBuildingAccess>(false))
            {
                int index = Array.IndexOf(Types, access.BuildingType);
                if (index < 0 || buildings[index] != null || !access.isActiveAndEnabled) continue;
                buildings[index] = access;
            }
            for (int i = 0; i < Types.Length; i++)
            {
                var building = buildings[i];
                var renderer = FindRenderer(building, village);
                icons[i].sprite = renderer != null ? renderer.sprite : null;
                icons[i].gameObject.SetActive(icons[i].sprite != null);
                labels[i].gameObject.SetActive(icons[i].sprite == null);
                buttons[i].interactable = building != null;
            }
        }

        private void Click(int slot)
        {
            if (slot < 0 || slot >= buildings.Length || router == null ||
                !CanTravel(village, player, buildings[slot])) return;
            if (!router.OpenVillageShortcut(village, buildings[slot], player))
                Debug.LogWarning("[VillageFacilityShortcuts] 施設前に安全な移動先がないか、パネルを開けません: " + Names[slot]);
        }

        internal void Hide() { if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false); }
        internal void Dispose() { if (root != null) UnityEngine.Object.Destroy(root.gameObject); }

        private static SpriteRenderer FindRenderer(MapBuildingAccess access, TilemapMapRoot map)
        {
            if (access == null) return null;
            // The village shop triggers are children of the actual sprites.
            for (Transform node = access.transform; node != null && node != map.transform; node = node.parent)
            {
                var renderer = node.GetComponent<SpriteRenderer>();
                if (renderer != null && renderer.sprite != null) return renderer;
            }
            return access.GetComponentInChildren<SpriteRenderer>();
        }

        internal static bool TryArrival(TilemapMapRoot map, MapBuildingAccess building,
            PlayerController traveler, out Vector3 arrival)
        {
            arrival = traveler != null ? traveler.transform.position : Vector3.zero;
            if (!CanTravel(map, traveler, building) || map.Ground == null || map.Grid == null) return false;
            Physics2D.SyncTransforms();
            var trigger = building.GetComponent<Collider2D>();
            if (trigger == null || !trigger.isActiveAndEnabled) return false;
            var visual = FindRenderer(building, map);
            var solid = visual != null ? visual.GetComponent<Collider2D>() : null;
            Bounds facade = solid != null && !solid.isTrigger ? solid.bounds :
                visual != null ? visual.bounds : trigger.bounds;

            // Translate the player's actual solid collider footprint to each
            // candidate. Avoid blocked tiles, buildings, borders and exits.
            Vector3 from = traveler.transform.position;
            Bounds footprint = new Bounds(from, new Vector3(.24f, .24f, 0f));
            foreach (var col in traveler.GetComponentsInChildren<Collider2D>(false))
                if (col.isActiveAndEnabled && !col.isTrigger) footprint.Encapsulate(col.bounds);
            Vector2 offset = footprint.center - from;
            Vector2 half = (Vector2)footprint.extents + Vector2.one * .025f;
            Vector2 preferred = new Vector2(facade.center.x,
                facade.min.y - half.y - offset.y - .08f);

            bool Clear(Vector2 candidate)
            {
                Vector2 center = candidate + offset;
                foreach (var point in new[]
                {
                    center,
                    center + new Vector2(-half.x, -half.y), center + new Vector2(-half.x, half.y),
                    center + new Vector2(half.x, -half.y), center + new Vector2(half.x, half.y)
                })
                {
                    var cell = map.Grid.WorldToCell(new Vector3(point.x, point.y, map.Ground.transform.position.z));
                    if (!map.Ground.HasTile(cell) || (map.Collision != null && map.Collision.HasTile(cell))) return false;
                }
                foreach (var col in Physics2D.OverlapBoxAll(center, half * 2f, 0f))
                {
                    if (col == null || col.transform.IsChildOf(traveler.transform)) continue;
                    if (col.GetComponentInParent<MapExitTransition>() != null) return false;
                    if (!col.isTrigger) return false;
                }
                return true;
            }

            if (Clear(preferred))
            {
                arrival = new Vector3(preferred.x, preferred.y, from.z);
                return true;
            }

            // Search nearby cell centers, preferring the front rather than a
            // wall, the back of the building, or an unrelated location.
            Vector3Int origin = map.Grid.WorldToCell(new Vector3(preferred.x, preferred.y, map.Ground.transform.position.z));
            float best = float.PositiveInfinity;
            bool found = false;
            const int radius = 6;
            for (int dx = -radius; dx <= radius; dx++)
            for (int dy = -radius; dy <= radius; dy++)
            {
                Vector2 candidate = map.Grid.GetCellCenterWorld(origin + new Vector3Int(dx, dy, 0));
                float distance = (candidate - preferred).sqrMagnitude;
                if (distance > 9f || candidate.y > facade.center.y + .05f) continue;
                if (distance >= best || !Clear(candidate)) continue;
                best = distance;
                arrival = new Vector3(candidate.x, candidate.y, from.z);
                found = true;
            }
            return found;
        }
    }
}
