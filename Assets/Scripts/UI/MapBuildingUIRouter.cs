using System;
using System.Collections.Generic;
using MixMaster.Combat;
using MixMaster.Core;
using TMPro;
using UnityEngine.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using MixMaster.Player;
using MixMaster.World;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class MapBuildingUIRouter : MonoBehaviour
    {
        public static MapBuildingUIRouter Instance { get; private set; }

        [Header("Panels")]
        [SerializeField] private GameObject altarPanel;
        [SerializeField] private GameObject dungeonEntrancePanel;
        [SerializeField] private GameObject breedingPanel;
        [SerializeField] private EquipmentInventoryUI blacksmithInventory;
        [SerializeField] private ReincarnationPanelUI reincarnationPanel;
        [SerializeField] private ConsumablePanelUI consumableShop;

        [SerializeField] private VillageTeleportPanelUI teleportPanel;
        [SerializeField] private RaidPanelUI raidPanel;
        private RegionDeliveryPanelUI deliveryPanel;

        [Header("Behavior")]
        [SerializeField] private bool lockPlayerMovementWhileOpen = true;
        [SerializeField] private bool disableJoystickWhileOpen = true;

        [Header("Access button")]
        [SerializeField, Min(0f)] private float accessButtonHeadGap = .25f;
        [SerializeField] private Vector2 accessButtonSize = new Vector2(190f, 66f);

        private sealed class AccessContact
        {
            public MapBuildingAccess building;
            public Collider2D collider;
            public Collider2D trigger;
            public PlayerController player;
        }

        private readonly List<AccessContact> accessContacts = new List<AccessContact>();
        private AccessContact offeredAccess;
        private EnemyHealth challengeGiant;
        private EnemyHealth offeredGiant;
        private PlayerController challengePlayer;
        private Canvas accessUiCanvas;
        private Canvas fallbackAccessCanvas;
        private RectTransform accessAnchor;
        private Button accessButton;
        private TMP_Text accessButtonLabel;
        private VillageFacilityShortcuts villageShortcuts;

        public bool IsOpen { get; private set; }
        public MapBuildingType? CurrentBuilding { get; private set; }

        public event Action<MapBuildingType> BuildingOpened;
        public event Action BuildingClosed;

        private PlayerController cachedPlayer;
        private FloatingJoystick cachedJoystick;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            // Resolve the editable scene prefab, including inactive panels.
            if (dungeonEntrancePanel == null ||
                dungeonEntrancePanel.GetComponent<DungeonEntrancePanelUI>() == null)
            {
                DungeonEntrancePanelUI existing =
                    FindFirstObjectByType<DungeonEntrancePanelUI>(
                        FindObjectsInactive.Include);
                dungeonEntrancePanel = existing != null ? existing.gameObject : null;
            }
            if (dungeonEntrancePanel == null)
            {
                Debug.LogWarning("[MapBuildingUIRouter] Assets/Prefab/UI/DungeonEntrancePanel.prefab をCanvas下に配置してください。", this);
            }

            // BreedingShopPanel is now authored as a Prefab and placed in
            // the scene by the user (usually inactive under the scene Canvas).
            // Never instantiate a duplicate at runtime.
            if (breedingPanel == null ||
                breedingPanel.GetComponent<BreedingPanelUI>() == null)
            {
                BreedingPanelUI scenePanel =
                    FindFirstObjectByType<BreedingPanelUI>(FindObjectsInactive.Include);
                breedingPanel = scenePanel != null
                    ? scenePanel.gameObject : null;
            }

            if (breedingPanel == null)
                Debug.LogWarning(
                    "[MapBuildingUIRouter] シーンに配合パネルPrefabがありません。" +
                    " Assets/Prefab/UI/BreedingShopPanel.prefab をCanvas下に配置し、" +
                    " RouterのBreeding Panelへ設定してください。", this);

            if (teleportPanel == null)
                teleportPanel = FindFirstObjectByType<VillageTeleportPanelUI>(FindObjectsInactive.Include);
            if (raidPanel == null)
                foreach (var candidate in FindObjectsByType<RaidPanelUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (!candidate.IsTrainingView) { raidPanel = candidate; break; }
            ResolveReincarnationPanel();
            ResolveConsumableShop();
            CloseAllInternal(false);
        }

        private void OnDisable()
        {
            HideAccessButton();
            villageShortcuts?.Hide();
        }

        private void OnDestroy()
        {
            villageShortcuts?.Dispose();
            if (fallbackAccessCanvas != null) Destroy(fallbackAccessCanvas.gameObject);
            else if (accessAnchor != null) Destroy(accessAnchor.gameObject);
            if (IsOpen) CloseAllInternal(false);
            if (blacksmithInventory != null)
                blacksmithInventory.Closed -= HandleBlacksmithInventoryClosed;
            if (reincarnationPanel != null)
                reincarnationPanel.Closed -= HandleReincarnationPanelClosed;
            if (consumableShop != null) consumableShop.Closed -= HandleConsumableShopClosed;
            if (Instance == this)
                Instance = null;
        }

        internal void EnterAccess(MapBuildingAccess building, Collider2D collider, PlayerController player)
        {
            foreach (AccessContact contact in accessContacts)
                if (contact.building == building && contact.collider == collider) return;

            accessContacts.Add(new AccessContact
            {
                building = building, collider = collider, player = player,
                trigger = building.GetComponent<Collider2D>()
            });
        }

        internal void ExitAccess(MapBuildingAccess building, Collider2D collider = null)
        {
            for (int i = accessContacts.Count - 1; i >= 0; i--)
            {
                AccessContact contact = accessContacts[i];
                if (contact.building != building || (collider != null && contact.collider != collider)) continue;
                if (offeredAccess == contact) HideAccessButton();
                accessContacts.RemoveAt(i);
            }
        }

        private AccessContact FindNearestAccess()
        {
            if (IsOpen || MapBuildingAccess.AccessSuppressed) return null;

            AccessContact nearest = null;
            float nearestDistance = float.PositiveInfinity;
            for (int i = accessContacts.Count - 1; i >= 0; i--)
            {
                AccessContact contact = accessContacts[i];
                if (!IsActiveContact(contact))
                {
                    accessContacts.RemoveAt(i);
                    continue;
                }

                PlayerAutoAttack actor = contact.player.GetComponent<PlayerAutoAttack>();
                if (actor != null && !actor.IsAlive) continue;

                float distance = ((Vector2)(contact.building.transform.position -
                    contact.player.transform.position)).sqrMagnitude;
                if (distance >= nearestDistance) continue;
                nearest = contact;
                nearestDistance = distance;
            }
            return nearest;
        }

        private static bool IsActiveContact(AccessContact contact)
        {
            return contact.building != null && contact.building.isActiveAndEnabled &&
                contact.collider != null && contact.collider.isActiveAndEnabled &&
                contact.trigger != null && contact.trigger.isActiveAndEnabled &&
                contact.player != null && contact.player.gameObject.activeInHierarchy;
        }

        internal static void RegisterGiantChallenge(EnemyHealth giant)
        {
            var router = Instance;
            if (router == null) router = FindFirstObjectByType<MapBuildingUIRouter>();
            if (router == null)
                router = new GameObject("MapBuildingUIRouter").AddComponent<MapBuildingUIRouter>();
            router.challengeGiant = giant;
        }

        // Reuse the same overhead HUD action as facilities. A distance check
        // avoids adding a collider that could enlarge the giant's combat hitbox.
        private PlayerController FindGiantChallengePlayer(EnemyHealth giant)
        {
            if (giant == null || !giant.isActiveAndEnabled || !giant.IsAlive ||
                !giant.IsFieldGiant || giant.CanBePartyTarget || IsOpen ||
                MapBuildingAccess.AccessSuppressed || Time.timeScale <= 0f ||
                GameManager.Instance?.CurrentMode != GameMode.Exploration)
                return null;

            if (challengePlayer == null || !challengePlayer.isActiveAndEnabled ||
                challengePlayer.gameObject.scene != giant.gameObject.scene)
                challengePlayer = FindFirstObjectByType<PlayerController>();
            if (challengePlayer == null || !challengePlayer.isActiveAndEnabled ||
                challengePlayer.gameObject.scene != giant.gameObject.scene ||
                !(challengePlayer.GetComponent<PlayerAutoAttack>()?.IsAlive ?? false))
                return null;

            float distance = ((Vector2)(challengePlayer.transform.position - giant.transform.position)).sqrMagnitude;
            return distance <= GiantFieldRules.ChallengeDistance * GiantFieldRules.ChallengeDistance
                ? challengePlayer : null;
        }

        private void LateUpdate()
        {
            villageShortcuts ??= new VillageFacilityShortcuts(this);
            villageShortcuts.Tick();
            AccessContact contact = FindNearestAccess();
            // Facilities and treasure keep their usual interaction precedence.
            EnemyHealth giant = contact == null ? challengeGiant : null;
            PlayerController playerController = contact?.player ?? FindGiantChallengePlayer(giant);
            Camera camera = playerController != null ? Camera.main : null;
            if (camera == null)
            {
                HideAccessButton();
                return;
            }

            Transform player = playerController.transform;
            SpriteRenderer sprite = playerController.AppearanceRenderer;
            Vector3 head = player.position;
            head.y = (sprite != null && sprite.sprite != null ? sprite.bounds.max.y : head.y + .8f)
                + accessButtonHeadGap;
            Vector3 screen = camera.WorldToScreenPoint(head);
            if (screen.z <= 0f || !camera.pixelRect.Contains((Vector2)screen))
            {
                HideAccessButton();
                return;
            }

            if (accessButton == null) CreateAccessButton();
            if (EventSystem.current == null)
                new GameObject("MapBuildingEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            if (accessUiCanvas == null || !accessUiCanvas.isActiveAndEnabled)
            {
                HideAccessButton();
                return;
            }

            var parent = (RectTransform)accessAnchor.parent;
            Camera uiCamera = accessUiCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : accessUiCanvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, screen, uiCamera, out Vector3 position))
            {
                HideAccessButton();
                return;
            }

            if ((offeredAccess != contact || offeredGiant != giant) && accessButtonLabel != null)
                accessButtonLabel.text = giant != null ? "挑む" :
                    contact.building.BuildingType == MapBuildingType.FieldTreasure ? "宝箱を開く" :
                    contact.building.BuildingType == MapBuildingType.FieldEgg ? "卵をかえす" : "開く";
            offeredAccess = contact;
            offeredGiant = giant;
            accessAnchor.position = position;
            accessAnchor.gameObject.SetActive(true);
        }

        private void CreateAccessButton()
        {
            if (cachedJoystick == null) cachedJoystick = FindFirstObjectByType<FloatingJoystick>();
            RectTransform touchArea = cachedJoystick != null ? cachedJoystick.TouchArea : null;
            var parent = touchArea != null ? touchArea.parent as RectTransform : null;
            bool followsTouchArea = parent != null && parent.GetComponentInParent<Canvas>() != null;
            if (!followsTouchArea)
            {
                parent = null;
                foreach (var raycaster in FindObjectsByType<GraphicRaycaster>(FindObjectsSortMode.None))
                {
                    var canvas = raycaster.GetComponent<Canvas>();
                    if (canvas == null || !canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace)
                        continue;
                    parent = (RectTransform)canvas.transform;
                    break;
                }
                if (parent == null)
                {
                    var root = new GameObject("MapBuildingAccessCanvas", typeof(RectTransform),
                        typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                    root.transform.SetParent(transform, false);
                    fallbackAccessCanvas = root.GetComponent<Canvas>();
                    fallbackAccessCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    var scaler = root.GetComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1080f, 1920f);
                    scaler.matchWidthOrHeight = .5f;
                    parent = (RectTransform)root.transform;
                }
            }

            accessUiCanvas = parent.GetComponentInParent<Canvas>().rootCanvas;
            var anchor = new GameObject("PlayerHead", typeof(RectTransform));
            anchor.transform.SetParent(parent, false);
            // Use the HUD's draw and raycast order. Insert directly above the
            // joystick so later windows can cover the prompt like any HUD control.
            anchor.transform.SetSiblingIndex(followsTouchArea ? touchArea.GetSiblingIndex() + 1 : 0);
            accessAnchor = (RectTransform)anchor.transform;
            accessAnchor.sizeDelta = Vector2.zero;
            Vector2 size = accessButtonSize * 1.25f;
            accessButton = InventoryUiFactory.Button(accessAnchor, "AccessButton", "開く",
                new Vector2(-size.x * .5f, size.y), size);
            TMP_Text label = accessButtonLabel = accessButton.GetComponentInChildren<TMP_Text>();
            label.fontSize = label.fontSizeMax = 37.5f;
            GameObject fontSource = altarPanel != null ? altarPanel : dungeonEntrancePanel;
            TMP_Text sceneLabel = fontSource != null ? fontSource.GetComponentInChildren<TMP_Text>(true) : null;
            if (sceneLabel != null && sceneLabel.font != null) label.font = sceneLabel.font;
            accessButton.onClick.AddListener(OpenOfferedAccess);
        }

        private void HideAccessButton()
        {
            offeredAccess = null;
            offeredGiant = null;
            if (accessAnchor != null) accessAnchor.gameObject.SetActive(false);
        }

        private void OpenOfferedAccess()
        {
            EnemyHealth giant = offeredGiant;
            if (giant != null)
            {
                HideAccessButton();
                if (giant == challengeGiant && FindNearestAccess() == null &&
                    FindGiantChallengePlayer(giant) != null)
                    giant.AcceptGiantChallenge();
                return;
            }

            AccessContact contact = offeredAccess;
            if (contact == null || IsOpen || MapBuildingAccess.AccessSuppressed || !IsActiveContact(contact))
                return;

            PlayerAutoAttack actor = contact.player.GetComponent<PlayerAutoAttack>();
            if (actor != null && !actor.IsAlive) return;

            OpenBuildingAccess(contact.building, contact.player);
        }

        private void OpenBuildingAccess(MapBuildingAccess building, PlayerController player)
        {
            HideAccessButton();
            cachedPlayer = player;
            if (building.BuildingType == MapBuildingType.TeleportCircle)
                OpenTeleport(player, building.GetComponentInParent<TilemapMapRoot>());
            else if (building.BuildingType == MapBuildingType.RaidReception)
                OpenRaid(building.GetComponent<RaidReception>());
            else if (building.BuildingType == MapBuildingType.FieldTreasure)
                FindFirstObjectByType<FieldTreasureManager>()?.OpenChest(building);
            else if (building.BuildingType == MapBuildingType.FieldEgg)
                FindFirstObjectByType<FieldTreasureManager>()?.OpenEgg(building);
            else
                Open(building.BuildingType);
        }

        internal bool OpenVillageShortcut(TilemapMapRoot village, MapBuildingAccess building, PlayerController player)
        {
            if (IsOpen || MapBuildingAccess.AccessSuppressed ||
                !VillageFacilityShortcuts.CanTravel(village, player, building) ||
                !VillageFacilityShortcuts.TryArrival(village, building, player, out Vector3 arrival))
                return false;

            // Use the normal facility route. Opening is synchronous; keep the
            // player in place if a scene's facility panel is missing/inactive.
            // The move and camera snap occur before the next rendered frame.
            OpenBuildingAccess(building, player);
            if (!IsOpen || CurrentBuilding != building.BuildingType) return false;

            MapBuildingAccess.SuppressOpenFor(.25f);
            HideAccessButton();
            villageShortcuts?.Hide();
            var body = player.GetComponent<Rigidbody2D>();
            if (body != null)
            {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
                body.position = arrival;
            }
            player.transform.position = arrival;
            player.FaceDirection((Vector2)(building.transform.position - arrival));
            var trail = player.GetComponent<PlayerTrailRecorder>();
            if (trail != null)
            {
                trail.ResetTrail();
                FindFirstObjectByType<MixMaster.Monsters.PartyFieldSpawner>()?.SnapPartyToTrail(trail);
            }
            Physics2D.SyncTransforms();
            FindFirstObjectByType<MixMaster.CameraSystem.CameraFollow2D>()?.SetTarget(player.transform, true);
            GameAudio.Play(SoundCue.Teleport);
            return true;
        }

        public void OpenTeleport(PlayerController player, TilemapMapRoot village)
        {
            if (village == null || (village.MapDefinition != null && !village.MapDefinition.isTown))
                return;
            if (teleportPanel == null)
                teleportPanel = VillageTeleportPanelUI.Create(transform);
            teleportPanel.Prepare(this, player, village);
            Open(MapBuildingType.TeleportCircle);
        }

        private void OpenRaid(RaidReception reception)
        {
            if (reception == null || IsOpen) return;
            if (raidPanel == null) raidPanel = RaidPanelUI.Create(transform);
            raidPanel.Prepare(this, reception);
            Open(MapBuildingType.RaidReception);
        }

        public void Open(MapBuildingType type)
        {
            if (IsOpen && CurrentBuilding == type) return;
            // UI itself comes from the scene. Keep standalone town scenes
            // usable when no global EventSystem has been provided.
            if ((type == MapBuildingType.BreedingShop || type == MapBuildingType.Blacksmith ||
                type == MapBuildingType.Reincarnation || type == MapBuildingType.ConsumableShop ||
                type == MapBuildingType.TeleportCircle || type == MapBuildingType.RaidReception ||
                type == MapBuildingType.MaterialDelivery) &&
                EventSystem.current == null)
            {
                new GameObject("MapBuildingEventSystem",
                    typeof(EventSystem), typeof(InputSystemUIInputModule));
            }

            if (type == MapBuildingType.Blacksmith)
                ResolveBlacksmithInventory();
            if (type == MapBuildingType.Reincarnation)
                ResolveReincarnationPanel();
            if (type == MapBuildingType.ConsumableShop) ResolveConsumableShop();
            if (type == MapBuildingType.MaterialDelivery)
            {
                if (deliveryPanel == null) deliveryPanel = RegionDeliveryPanelUI.Create(transform);
                deliveryPanel.Prepare(this);
            }

            GameObject targetPanel =
                type == MapBuildingType.MaterialDelivery && deliveryPanel != null ? deliveryPanel.gameObject :
                type == MapBuildingType.RaidReception && raidPanel != null ? raidPanel.gameObject :
                type == MapBuildingType.TeleportCircle && teleportPanel != null ? teleportPanel.gameObject :
                type == MapBuildingType.Altar ? altarPanel :
                type == MapBuildingType.DungeonEntrance ? dungeonEntrancePanel :
                type == MapBuildingType.BreedingShop ? breedingPanel :
                type == MapBuildingType.ConsumableShop && consumableShop != null ? consumableShop.gameObject :
                type == MapBuildingType.Reincarnation && reincarnationPanel != null ? reincarnationPanel.gameObject :
                type == MapBuildingType.Blacksmith && blacksmithInventory != null
                    ? blacksmithInventory.gameObject : null;

            if (targetPanel == null)
            {
                Debug.LogWarning(
                    "[MapBuildingUIRouter] " +
                    type +
                    " のPanelが未設定です。",
                    this);

                BuildingOpened?.Invoke(type);
                return;
            }

            // Clear the previous building BEFORE disabling its inventory;
            // its Closed callback must not close the newly requested panel.
            CloseAllInternal(false);

            if (type == MapBuildingType.Blacksmith)
            {
                blacksmithInventory.OpenForBlacksmith();
                if (!blacksmithInventory.isActiveAndEnabled)
                {
                    blacksmithInventory.Close();
                    Debug.LogWarning("[MapBuildingUIRouter] 装備インベントリの親Canvasを有効にしてください。", this);
                    return;
                }
            }
            else if (type == MapBuildingType.ConsumableShop)
            {
                ConsumablePanelUI inventory = ConsumablePanelUI.Find(false);
                if (inventory != null) inventory.Close();
                consumableShop.Show();
            }
            else
                SetPanelActive(targetPanel, true);

            if (!targetPanel.activeInHierarchy)
            {
                SetPanelActive(targetPanel, false);
                Debug.LogWarning("[MapBuildingUIRouter] Panelの親Canvasを有効にしてください。", this);
                return;
            }

            HideAccessButton();
            CurrentBuilding = type;
            IsOpen = true;

            SetPlayerMovementLocked(
                lockPlayerMovementWhileOpen);

            SetJoystickInteractionEnabled(false);

            BuildingOpened?.Invoke(type);

            MenuTutorialId? tutorial = type switch
            {
                MapBuildingType.Altar => MenuTutorialId.Altar,
                MapBuildingType.DungeonEntrance => MenuTutorialId.DungeonEntrance,
                MapBuildingType.BreedingShop => MenuTutorialId.Breeding,
                MapBuildingType.Reincarnation => MenuTutorialId.Reincarnation,
                MapBuildingType.TeleportCircle => MenuTutorialId.Teleport,
                MapBuildingType.RaidReception => MenuTutorialId.RaidReception,
                _ => null
            };
            if (tutorial.HasValue)
                MenuTutorialPanelUI.ShowOnce(tutorial.Value, targetPanel.transform);
        }

        public void CloseAll()
        {
            CloseAllInternal(true);
        }

        public void SetAltarPanel(GameObject panel)
        {
            altarPanel = panel;
        }

        public void SetDungeonEntrancePanel(GameObject panel)
        {
            dungeonEntrancePanel = panel;
        }

        public void SetBreedingPanel(GameObject panel)
        {
            breedingPanel = panel;
        }

        public void SetBlacksmithInventory(EquipmentInventoryUI inventory)
        {
            if (blacksmithInventory != null)
                blacksmithInventory.Closed -= HandleBlacksmithInventoryClosed;
            blacksmithInventory = inventory;
            if (blacksmithInventory != null)
                blacksmithInventory.Closed += HandleBlacksmithInventoryClosed;
        }

        private void ResolveBlacksmithInventory()
        {
            EquipmentInventoryUI inventory = blacksmithInventory != null
                ? blacksmithInventory
                : FindFirstObjectByType<EquipmentInventoryUI>(FindObjectsInactive.Include);
            SetBlacksmithInventory(inventory);
        }

        public void SetReincarnationPanel(ReincarnationPanelUI panel)
        {
            if (reincarnationPanel != null) reincarnationPanel.Closed -= HandleReincarnationPanelClosed;
            reincarnationPanel = panel;
            if (reincarnationPanel != null) reincarnationPanel.Closed += HandleReincarnationPanelClosed;
        }
        private void ResolveReincarnationPanel()
        {
            ReincarnationPanelUI panel = reincarnationPanel != null ? reincarnationPanel :
                FindFirstObjectByType<ReincarnationPanelUI>(FindObjectsInactive.Include);
            SetReincarnationPanel(panel);
        }
        private void HandleReincarnationPanelClosed()
        {
            if (IsOpen && CurrentBuilding == MapBuildingType.Reincarnation) CloseAll();
        }

        private void HandleBlacksmithInventoryClosed()
        {
            if (IsOpen && CurrentBuilding == MapBuildingType.Blacksmith)
                CloseAll();
        }

        public void SetConsumableShop(ConsumablePanelUI panel)
        {
            if (consumableShop != null) consumableShop.Closed -= HandleConsumableShopClosed;
            consumableShop = panel;
            if (consumableShop != null) consumableShop.Closed += HandleConsumableShopClosed;
        }
        private void ResolveConsumableShop() => SetConsumableShop(consumableShop != null ? consumableShop : ConsumablePanelUI.Find(true));
        private void HandleConsumableShopClosed()
        {
            if (IsOpen && CurrentBuilding == MapBuildingType.ConsumableShop) CloseAll();
        }

        private void CloseAllInternal(bool invokeEvent)
        {
            bool wasOpen = IsOpen;
            bool closeBlacksmith = CurrentBuilding == MapBuildingType.Blacksmith;
            IsOpen = false;
            CurrentBuilding = null;

            if (raidPanel != null) SetPanelActive(raidPanel.gameObject, false);
            if (deliveryPanel != null) SetPanelActive(deliveryPanel.gameObject, false);
            if (teleportPanel != null) SetPanelActive(teleportPanel.gameObject, false);
            SetPanelActive(altarPanel, false);
            SetPanelActive(dungeonEntrancePanel, false);
            SetPanelActive(breedingPanel, false);
            if (reincarnationPanel != null) SetPanelActive(reincarnationPanel.gameObject, false);
            if (consumableShop != null) SetPanelActive(consumableShop.gameObject, false);

            if (closeBlacksmith && blacksmithInventory != null)
                blacksmithInventory.Close();

            SetPlayerMovementLocked(false);
            SetJoystickInteractionEnabled(true);

            if (invokeEvent && wasOpen)
                BuildingClosed?.Invoke();
        }

        private void SetPlayerMovementLocked(bool locked)
        {
            if (!lockPlayerMovementWhileOpen && locked)
                return;

            if (cachedPlayer == null)
                cachedPlayer = FindFirstObjectByType<PlayerController>();

            cachedPlayer?.SetCombatMovementLocked(locked);
        }

        private void SetJoystickInteractionEnabled(
            bool enabled)
        {
            if (!disableJoystickWhileOpen)
                return;

            if (cachedJoystick == null)
            {
                cachedJoystick =
                    FindFirstObjectByType<FloatingJoystick>();
            }

            cachedJoystick?.SetInteractionEnabled(enabled);
        }

        private static void SetPanelActive(
            GameObject panel,
            bool active)
        {
            if (panel != null &&
                panel.activeSelf != active)
            {
                panel.SetActive(active);
            }
        }
    }
}
