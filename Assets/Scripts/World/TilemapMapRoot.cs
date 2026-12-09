using UnityEngine;
using UnityEngine.Tilemaps;
using MixMaster.Core;

namespace MixMaster.World
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Grid))]
    public sealed class TilemapMapRoot : MonoBehaviour
    {
        [Header("Map Data")]
        [SerializeField] private MapSO mapDefinition;

        [Header("Tilemap Layers")]
        [SerializeField] private Tilemap ground;
        [SerializeField] private Tilemap decoration;
        [SerializeField] private Tilemap collision;
        [SerializeField] private Tilemap above;

        public Grid Grid { get; private set; }
        public MapSO MapDefinition => mapDefinition;
        public Tilemap Ground => ground;
        public Tilemap Decoration => decoration;
        public Tilemap Collision => collision;
        public Tilemap Above => above;

        private void Awake()
        {
            Grid = GetComponent<Grid>();

            if (mapDefinition != null && !mapDefinition.isTown) return;
            Transform circle = transform.Find("_MapObjects/転移魔方陣");
            if (circle != null && circle.GetComponent<MapBuildingAccess>() == null)
            {
                if (circle.GetComponent<Collider2D>() == null) circle.gameObject.AddComponent<BoxCollider2D>();
                circle.gameObject.AddComponent<MapBuildingAccess>().Configure(MapBuildingType.TeleportCircle);
            }

            ConfigureDeliveryShop(transform.Find("_MapObjects/納品屋") ?? transform.Find("納品屋"));
        }

        private static void ConfigureDeliveryShop(Transform shop)
        {
            if (shop == null || shop.GetComponentInChildren<MapBuildingAccess>(true) != null) return;

            Collider2D existing = shop.GetComponent<Collider2D>();
            if (existing != null && existing.isTrigger)
            {
                shop.gameObject.AddComponent<MapBuildingAccess>().Configure(MapBuildingType.MaterialDelivery);
                return;
            }

            // Keep the building's collision and place the interaction trigger around it.
            var triggerObject = new GameObject("RegionDeliveryAccess");
            triggerObject.transform.SetParent(shop, false);
            var trigger = triggerObject.AddComponent<BoxCollider2D>();
            var renderer = shop.GetComponent<SpriteRenderer>();
            if (existing is BoxCollider2D box)
            {
                trigger.offset = box.offset;
                trigger.size = box.size;
            }
            else if (renderer != null && renderer.sprite != null)
            {
                trigger.offset = renderer.sprite.bounds.center;
                trigger.size = renderer.sprite.bounds.size;
            }
            trigger.size += Vector2.one * 0.4f;
            triggerObject.AddComponent<MapBuildingAccess>().Configure(MapBuildingType.MaterialDelivery);
        }

        public void SetMapDefinition(MapSO map)
        {
            mapDefinition = map;
        }

        public void SetLayers(
            Tilemap groundLayer,
            Tilemap decorationLayer,
            Tilemap collisionLayer,
            Tilemap aboveLayer)
        {
            ground = groundLayer;
            decoration = decorationLayer;
            collision = collisionLayer;
            above = aboveLayer;

            if (Grid == null)
                Grid = GetComponent<Grid>();
        }

        public void ClearAllTiles()
        {
            ground?.ClearAllTiles();
            decoration?.ClearAllTiles();
            collision?.ClearAllTiles();
            above?.ClearAllTiles();
        }

        public BoundsInt GetUsedCellBounds()
        {
            bool hasBounds = false;
            BoundsInt result = default;

            ExpandBounds(ground, ref result, ref hasBounds);
            ExpandBounds(decoration, ref result, ref hasBounds);
            ExpandBounds(collision, ref result, ref hasBounds);
            ExpandBounds(above, ref result, ref hasBounds);

            return hasBounds
                ? result
                : new BoundsInt(Vector3Int.zero, Vector3Int.zero);
        }

        private static void ExpandBounds(
            Tilemap tilemap,
            ref BoundsInt result,
            ref bool hasBounds)
        {
            if (tilemap == null || tilemap.cellBounds.size == Vector3Int.zero)
                return;

            BoundsInt bounds = tilemap.cellBounds;

            if (!hasBounds)
            {
                result = bounds;
                hasBounds = true;
                return;
            }

            Vector3Int min = Vector3Int.Min(result.min, bounds.min);
            Vector3Int max = Vector3Int.Max(result.max, bounds.max);

            result = new BoundsInt(
                min,
                max - min);
        }
    }
}
