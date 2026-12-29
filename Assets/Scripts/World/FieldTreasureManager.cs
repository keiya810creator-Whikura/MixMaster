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
        private MonsterManager monsters;
        private OfflineRewardManager offline;
        private MapManager maps;
        private GameManager game;
        private MapBuildingAccess activeChest;
        private TilemapMapRoot activeMap;
        private MapBuildingAccess activeEgg;
        private TilemapMapRoot eggMap;
        private bool searchForEgg;
        private long eggReadyUtcTicks;
        private float nextSearchAt;
        private bool claiming;
        private long readyUtcTicks;

        // Bound the number of Unity tile/collider queries per frame and use
        // a soft time limit too, because static prop counts vary by map/device.
        internal const int SearchCellsPerFrame = 128;
        private const int SearchChunkCells = 8;
        private const double SearchSecondsPerFrame = .0015d;
        private FieldTreasureRules.CellSearch search;
        private PlayerController searchPlayer;
        private Vector3 searchArrivalWorld;
        private TilemapMapRoot[] searchCandidates;
        private int nextSearchCandidate;
        private TilemapMapRoot searchMap;
        private Tilemap searchGround;
        private int searchZ;

        internal long ReadyUtcTicks => readyUtcTicks;
        internal long EggReadyUtcTicks => eggReadyUtcTicks;

        // The minimap already knows the displayed field. Expose only this
        // manager's live instances for that exact root; no scene scan or
        // separate collectible registration is needed.
        internal void GetMinimapCollectibles(TilemapMapRoot displayedField,
            out MapBuildingAccess chest, out MapBuildingAccess egg)
        {
            chest = null;
            egg = null;
            if (!CanPlaceOrOpen || !IsMatchingField(displayedField)) return;
            if (activeMap == displayedField && activeChest != null && activeChest.isActiveAndEnabled)
                chest = activeChest;
            if (eggMap == displayedField && activeEgg != null && activeEgg.isActiveAndEnabled)
                egg = activeEgg;
        }

        private void Awake()
        {
            save = GetComponent<SaveManager>();
            monsters = GetComponent<MonsterManager>();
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
            ClearCollectibles();
        }

        internal void Restore(long savedTicks, long savedEggTicks = 0L)
        {
            readyUtcTicks = FieldTreasureRules.NormalizeSavedDeadline(
                savedTicks, DateTime.UtcNow.Ticks);
            eggReadyUtcTicks = FieldEggRules.NormalizeSavedDeadline(savedEggTicks, DateTime.UtcNow.Ticks);
            ClearCollectibles();
        }

        private void HandleMapChanged(string _) => ClearCollectibles();
        private void HandleModeChanged(GameMode _) => ClearCollectibles();

        private void ClearCollectibles()
        {
            ClearActiveChest();
            ClearActiveEgg();
        }

        private void ClearActiveEgg()
        {
            if (activeEgg != null)
            {
                activeEgg.gameObject.SetActive(false);
                Destroy(activeEgg.gameObject);
            }
            activeEgg = null;
            eggMap = null;
            CancelSearch();
            nextSearchAt = 0f;
        }

        private void ClearActiveChest()
        {
            if (activeChest != null)
            {
                activeChest.gameObject.SetActive(false);
                Destroy(activeChest.gameObject);
            }
            activeChest = null;
            activeMap = null;
            CancelSearch();
            nextSearchAt = 0f;
        }

        private bool CanPlaceOrOpen =>
            save != null && save.IsInitialized && !save.IsWriteProtected &&
            game != null && game.CurrentMode == GameMode.Exploration;

        private void CancelSearch()
        {
            searchPlayer = null;
            searchCandidates = null;
            nextSearchCandidate = 0;
            ClearCandidate();
        }

        private void ClearCandidate()
        {
            search = null;
            searchMap = null;
            searchGround = null;
        }

        private void FinishSearch()
        {
            CancelSearch();
            nextSearchAt = Time.unscaledTime + 1f;
        }

        private void LateUpdate()
        {
            if (!CanPlaceOrOpen || claiming)
            {
                CancelSearch();
                return;
            }
            if (activeChest != null && (!activeChest.isActiveAndEnabled || !IsMatchingField(activeMap)))
                ClearActiveChest();
            if (activeEgg != null && (!activeEgg.isActiveAndEnabled || !IsMatchingField(eggMap)))
                ClearActiveEgg();

            long now = DateTime.UtcNow.Ticks;
            bool needChest = activeChest == null && FieldTreasureRules.IsReady(readyUtcTicks, now);
            bool needEgg = activeEgg == null && monsters != null && now >= eggReadyUtcTicks;
            if (!needChest && !needEgg)
            {
                CancelSearch();
                return;
            }
            // A single shared incremental traversal: a ready chest gets priority,
            // then a ready egg. Never double the per-frame tile/collider budget.
            if (searchCandidates != null && (searchForEgg ? !needEgg : !needChest)) CancelSearch();

            if (searchCandidates == null)
            {
                if (Time.unscaledTime < nextSearchAt) return;
                nextSearchAt = Time.unscaledTime + 1f;
                var player = FindFirstObjectByType<PlayerController>();
                if (player == null || GetComponent<PlayerManager>()?.CurrentHp == 0L) return;

                searchForEgg = !needChest;
                searchPlayer = player;
                // Keep the original start tile even if the player moves while
                // the traversal runs. Do not restart every frame.
                searchArrivalWorld = player.transform.position;
                searchCandidates = FindObjectsByType<TilemapMapRoot>(FindObjectsSortMode.None);
                nextSearchCandidate = 0;
            }
            ContinueSearch();
        }

        private void ContinueSearch()
        {
            if (searchPlayer == null || !searchPlayer.isActiveAndEnabled ||
                GetComponent<PlayerManager>()?.CurrentHp == 0L)
            {
                FinishSearch();
                return;
            }

            // A map can also be disabled without raising a change event.
            if (search != null && (!IsMatchingField(searchMap) || searchGround == null ||
                searchMap.gameObject.scene != searchPlayer.gameObject.scene))
                ClearCandidate();

            double deadline = Time.realtimeSinceStartupAsDouble + SearchSecondsPerFrame;
            if (search == null)
            {
                while (nextSearchCandidate < searchCandidates.Length)
                {
                    var candidate = searchCandidates[nextSearchCandidate++];
                    if (IsMatchingField(candidate) &&
                        candidate.gameObject.scene == searchPlayer.gameObject.scene &&
                        TryBeginMapSearch(candidate, searchArrivalWorld))
                        break;
                }
                if (search == null)
                {
                    FinishSearch();
                    return;
                }
            }

            // Check elapsed real time in small chunks, and never exceed the
            // fixed cell budget. Completing a full traversal preserves the
            // uniform random selection over all legal reachable cells.
            int remaining = SearchCellsPerFrame;
            while (!search.IsComplete && remaining > 0)
            {
                remaining -= search.Advance(Math.Min(SearchChunkCells, remaining));
                if (Time.realtimeSinceStartupAsDouble >= deadline) break;
            }
            if (!search.IsComplete) return;

            if (search.TryGetResult(out var chosen))
            {
                TilemapMapRoot map = searchMap;
                Vector3 position = searchGround.GetCellCenterWorld(new Vector3Int(chosen.x, chosen.y, searchZ));
                bool isEgg = searchForEgg;
                FinishSearch();
                if (isEgg) SpawnEgg(map, position);
                else SpawnChest(map, position);
                return;
            }

            // Retry another matching root on a later frame, never begin a
            // second traversal within this frame. If none remain, wait a
            // full retry interval rather than repeating a failed BFS at once.
            ClearCandidate();
            if (nextSearchCandidate >= searchCandidates.Length) FinishSearch();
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

        private bool TryBeginMapSearch(TilemapMapRoot map, Vector3 arrivalWorld)
        {
            if (searchForEgg && !FieldEggRules.TryGetStage(map.MapDefinition.mapId, out _)) return false;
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
                    if (block != null && block.isActiveAndEnabled && block.OverlapPoint(point)) return false;
                return true;
            }
            bool CanSetChest(int x, int y)
            {
                Vector2 point = ground.GetCellCenterWorld(Cell(x, y));
                foreach (var marker in avoid)
                    if (marker != null && marker.gameObject.activeInHierarchy &&
                        ((Vector2)marker.position - point).sqrMagnitude < avoidDistance * avoidDistance)
                        return false;
                foreach (var block in obstacles)
                    if (block != null && block.isActiveAndEnabled &&
                        (block.ClosestPoint(point) - point).sqrMagnitude < clearance * clearance)
                        return false;
                return true;
            }

            searchMap = map;
            searchGround = ground;
            searchZ = arrival.z;
            search = new FieldTreasureRules.CellSearch((arrival.x, arrival.y), Walkable,
                CanSetChest, random.Next);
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

        private void SpawnEgg(TilemapMapRoot map, Vector3 position)
        {
            var egg = new GameObject("FieldMonsterEgg");
            egg.transform.SetParent(map.transform, false);
            egg.transform.position = position;
            var renderer = egg.AddComponent<SpriteRenderer>();
            renderer.sprite = FieldEggVisual.GetSprite();
            renderer.sortingOrder = 60;
            var trigger = egg.AddComponent<CircleCollider2D>();
            trigger.radius = .65f;
            trigger.isTrigger = true;
            eggMap = map;
            activeEgg = egg.AddComponent<MapBuildingAccess>();
            activeEgg.Configure(MapBuildingType.FieldEgg);
        }

        internal void OpenEgg(MapBuildingAccess offered)
        {
            if (claiming || offered == null || offered != activeEgg || !offered.isActiveAndEnabled ||
                !CanPlaceOrOpen || !IsMatchingField(eggMap) || monsters == null ||
                DateTime.UtcNow.Ticks < eggReadyUtcTicks ||
                !FieldEggRules.TryGetStage(eggMap.MapDefinition.mapId, out int stage)) return;

            claiming = true;
            try
            {
                var species = FieldEggRules.PickMonster(MonsterCatalogSO.Load()?.Monsters, stage, random);
                if (species == null)
                {
                    StageNameBannerUI.Show("このフィールドでは卵がかえりませんでした。");
                    return;
                }

                // Commit the cooldown in memory BEFORE awarding the monster, so
                // even a UI callback that saves sees both values. The existing
                // automatic save will retry a failed write with both still set.
                // If the app closes without a successful write, neither persists.
                var iv = MonsterDropRoller.RollIndividualValues();
                long previousDeadline = eggReadyUtcTicks;
                int previousCount = monsters.OwnedMonsters.Count;
                eggReadyUtcTicks = FieldEggRules.ReadyAfterClaim(DateTime.UtcNow.Ticks);
                OwnedMonsterRecord obtained = null;
                try
                {
                    obtained = monsters.ObtainMonster(species.monsterId, iv, bypassAutoSell: true);
                }
                catch (Exception error)
                {
                    // Event listeners run after the monster has been added.
                    // Preserve its cooldown if a listener throws, rather than
                    // duplicating the already granted reward on another press.
                    Debug.LogException(error, this);
                    if (monsters.OwnedMonsters.Count > previousCount)
                        obtained = monsters.OwnedMonsters[monsters.OwnedMonsters.Count - 1];
                }
                if (obtained == null)
                {
                    eggReadyUtcTicks = previousDeadline;
                    StageNameBannerUI.Show("卵の報酬を受け取れませんでした。");
                    return;
                }
                ClearActiveEgg();
                bool saved = save.SaveGame();
                string name = string.IsNullOrWhiteSpace(species.displayName) ? species.monsterId : species.displayName;
                if (obtained != null)
                    StageNameBannerUI.Show("卵がかえった！\n" + name + " が仲間になった！" +
                        (saved ? string.Empty : "\nセーブは再試行されます。"));
            }
            finally { claiming = false; }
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
