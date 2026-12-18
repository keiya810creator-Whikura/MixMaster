using System;
using System.Collections.Generic;
using MixMaster.Core;
using MixMaster.Player;
using MixMaster.UI;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace MixMaster.World
{
    /// <summary>One unopened chest at a time, with a save-backed shared cooldown.</summary>
    [DisallowMultipleComponent]
    public sealed class FieldTreasureManager : MonoBehaviour
    {
        [SerializeField] private Sprite chestSprite;

        private readonly System.Random random = new System.Random();
        private SaveManager save;
        private OfflineRewardManager offline;
        private MapManager maps;
        private GameManager game;
        private MapBuildingAccess activeChest;
        private TilemapMapRoot activeMap;
        private float nextSearchAt;
        private bool claiming;
        private long readyUtcTicks;

        internal long ReadyUtcTicks => readyUtcTicks;

        private void Awake()
        {
            save = GetComponent<SaveManager>();
            offline = GetComponent<OfflineRewardManager>();
            maps = GetComponent<MapManager>();
            game = GetComponent<GameManager>();
        }

        private void OnEnable()
        {
            if (maps != null) maps.MapChanged += HandleMapChanged;
            if (game != null) game.ModeChanged += HandleModeChanged;
        }

        private void OnDisable()
        {
            if (maps != null) maps.MapChanged -= HandleMapChanged;
            if (game != null) game.ModeChanged -= HandleModeChanged;
            ClearActiveChest();
        }

        internal void Restore(long savedTicks)
        {
            readyUtcTicks = FieldTreasureRules.NormalizeSavedDeadline(
                savedTicks, DateTime.UtcNow.Ticks);
            ClearActiveChest();
        }

        private void HandleMapChanged(string _) => ClearActiveChest();
        private void HandleModeChanged(GameMode _) => ClearActiveChest();

        private void ClearActiveChest()
        {
            if (activeChest != null)
            {
                activeChest.gameObject.SetActive(false);
                Destroy(activeChest.gameObject);
            }
            activeChest = null;
            activeMap = null;
            nextSearchAt = 0f;
        }

        private bool CanPlaceOrOpen =>
            save != null && save.IsInitialized && !save.IsWriteProtected &&
            game != null && game.CurrentMode == GameMode.Exploration;

        private void LateUpdate()
        {
            if (!CanPlaceOrOpen || claiming) return;
            if (activeChest != null)
            {
                if (activeChest.isActiveAndEnabled && IsMatchingField(activeMap)) return;
                ClearActiveChest();
            }
            if (!FieldTreasureRules.IsReady(readyUtcTicks, DateTime.UtcNow.Ticks) ||
                Time.unscaledTime < nextSearchAt)
                return;

            nextSearchAt = Time.unscaledTime + 1f;
            var player = FindFirstObjectByType<PlayerController>();
            if (player == null || GetComponent<PlayerManager>()?.CurrentHp == 0L) return;
            foreach (var map in FindObjectsByType<TilemapMapRoot>(FindObjectsSortMode.None))
            {
                if (!IsMatchingField(map) || map.gameObject.scene != player.gameObject.scene ||
                    !TryChooseSpawn(map, player.transform.position, out var position))
                    continue;

                SpawnChest(map, position);
                return;
            }
        }

        private bool IsMatchingField(TilemapMapRoot map)
        {
            if (map == null || !map.isActiveAndEnabled || map.MapDefinition == null ||
                map.MapDefinition.isTown || maps == null || string.IsNullOrWhiteSpace(maps.CurrentMapId))
                return false;
            string id = map.MapDefinition.mapId;
            return string.Equals(string.IsNullOrWhiteSpace(id) ? map.name : id,
                maps.CurrentMapId, StringComparison.OrdinalIgnoreCase);
        }

        private bool TryChooseSpawn(TilemapMapRoot map, Vector3 arrivalWorld, out Vector3 world)
        {
            world = default;
            Tilemap ground = map.Ground;
            Tilemap collision = map.Collision;
            if (ground == null) return false;
            Vector3Int arrival = ground.WorldToCell(arrivalWorld);

            // Static object colliders are sometimes authored independently of
            // collision tiles. Exclude them from the connected walkable area.
            var props = map.transform.Find("_MapObjects");
            var obstacles = new List<Collider2D>();
            if (props != null)
                foreach (var collider in props.GetComponentsInChildren<Collider2D>())
                    if (collider.isActiveAndEnabled && !collider.isTrigger && collider.attachedRigidbody == null)
                        obstacles.Add(collider);

            var avoid = new List<Transform>();
            foreach (var entrance in map.GetComponentsInChildren<MapExitTransition>())
                if (entrance.isActiveAndEnabled) avoid.Add(entrance.transform);
            foreach (var building in map.GetComponentsInChildren<MapBuildingAccess>())
                if (building.isActiveAndEnabled) avoid.Add(building.transform);

            float cellWidth = Vector3.Distance(ground.GetCellCenterWorld(arrival),
                ground.GetCellCenterWorld(arrival + Vector3Int.right));
            float cellHeight = Vector3.Distance(ground.GetCellCenterWorld(arrival),
                ground.GetCellCenterWorld(arrival + Vector3Int.up));
            float clearance = Mathf.Max(.05f, Mathf.Min(cellWidth, cellHeight) * .35f);
            float avoidDistance = Mathf.Max(cellWidth, cellHeight) * 1.4f;

            Vector3Int Cell(int x, int y) => new Vector3Int(x, y, arrival.z);
            bool Walkable(int x, int y)
            {
                Vector3Int cell = Cell(x, y);
                if (!ground.HasTile(cell)) return false;
                Vector3 point = ground.GetCellCenterWorld(cell);
                if (collision != null && collision.HasTile(collision.WorldToCell(point))) return false;
                foreach (var block in obstacles)
                    if (block.OverlapPoint(point)) return false;
                return true;
            }
            bool CanSetChest(int x, int y)
            {
                Vector2 point = ground.GetCellCenterWorld(Cell(x, y));
                foreach (var marker in avoid)
                    if (((Vector2)marker.position - point).sqrMagnitude < avoidDistance * avoidDistance)
                        return false;
                foreach (var block in obstacles)
                    if ((block.ClosestPoint(point) - point).sqrMagnitude < clearance * clearance)
                        return false;
                return true;
            }

            if (!FieldTreasureRules.TryPickCell((arrival.x, arrival.y), Walkable,
                    CanSetChest, random.Next, out var chosen))
                return false;
            world = ground.GetCellCenterWorld(Cell(chosen.x, chosen.y));
            return true;
        }

        private void SpawnChest(TilemapMapRoot map, Vector3 position)
        {
            var chest = new GameObject("FieldTreasureChest");
            chest.transform.SetParent(map.transform, false);
            chest.transform.position = position;
            var sprite = chest.AddComponent<SpriteRenderer>();
            sprite.sprite = chestSprite != null ? chestSprite : DungeonRewardChestPickup.CreateFallbackSprite();
            sprite.sortingOrder = 60;
            if (chestSprite == null) sprite.color = new Color(.6f, 1f, .85f, 1f);
            var trigger = chest.AddComponent<CircleCollider2D>();
            trigger.radius = .65f;
            trigger.isTrigger = true;
            activeMap = map;
            activeChest = chest.AddComponent<MapBuildingAccess>();
            activeChest.Configure(MapBuildingType.FieldTreasure);
        }

        internal void OpenChest(MapBuildingAccess offered)
        {
            if (claiming || offered == null || offered != activeChest || !offered.isActiveAndEnabled ||
                !CanPlaceOrOpen || !IsMatchingField(activeMap) || offline == null ||
                !FieldTreasureRules.IsReady(readyUtcTicks, DateTime.UtcNow.Ticks))
                return;

            claiming = true;
            try
            {
                long before = readyUtcTicks;
                long deadline = FieldTreasureRules.ReadyAfterClaim(DateTime.UtcNow.Ticks);
                if (!offline.TryClaimChestReward(() => readyUtcTicks = deadline,
                        () => readyUtcTicks = before, out string error))
                {
                    StageNameBannerUI.Show(error ?? "宝箱の報酬を受け取れませんでした。");
                    return;
                }

                ClearActiveChest();
                GameAudio.Play(SoundCue.Confirm);
                StageNameBannerUI.Show("宝箱を開けた！\nオフライン報酬 30分ぶん");
            }
            finally { claiming = false; }
        }
    }
}
