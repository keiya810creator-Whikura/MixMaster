using System;
using System.Globalization;
using MixMaster.Core;
using UnityEngine;

namespace MixMaster.World
{
    internal static class MapExitDangerSign
    {
        private const string PrefabPath = "Prefabs/MapExitDangerSign";
        private const float SignHeightInCells = 1.7f;

        internal static bool IsDangerous(MapSO source, MapSO destination)
        {
            // A normal next stage can also have a substantial level jump.
            // Mark only forward shortcuts that at least double enemy levels.
            return TryGetStage(source, out int from) &&
                TryGetStage(destination, out int to) &&
                (long)to > (long)from + 1L &&
                destination.normalMonsterLevel >= 2L * Mathf.Max(1, source.normalMonsterLevel);
        }

        private static bool TryGetStage(MapSO map, out int stage)
        {
            stage = 0;
            string id = map != null && !map.isTown ? map.mapId : null;
            return id != null && id.StartsWith("MAP_", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(id.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture,
                    out stage) && stage > 0;
        }

        internal static void Refresh(ref GameObject sign, Transform marker, TilemapMapRoot map,
            TilemapMapRoot destination, Vector3Int inward)
        {
            if (map == null || destination == null || map == destination ||
                map.gameObject.scene != destination.gameObject.scene ||
                !IsDangerous(map.MapDefinition, destination.MapDefinition))
            {
                if (sign != null)
                    sign.SetActive(false);
                return;
            }

            Grid grid = map.GetComponent<Grid>();
            if (grid == null)
                return;

            if (sign == null)
            {
                GameObject prefab = Resources.Load<GameObject>(PrefabPath);
                if (prefab == null)
                    return;
                sign = UnityEngine.Object.Instantiate(prefab, marker, false);
                sign.name = "DangerSign";
            }

            Vector3Int edge = grid.WorldToCell(marker.position);
            Vector3Int side = new Vector3Int(inward.y, -inward.x, 0);
            Vector3Int signCell = edge + 2 * inward + side;
            bool found = false;
            for (int inset = 2; inset <= 4 && !found; inset++)
            {
                Vector3Int center = edge + inset * inward;
                found = TryUseCell(map, center + side, ref signCell) ||
                    TryUseCell(map, center - side, ref signCell);
            }
            if (!found)
            {
                // A narrow passage still needs a warning. Leave it alongside
                // the route as decoration, with no collider or trigger.
                signCell = edge + inward + side;
            }

            Vector3 world = grid.GetCellCenterWorld(signCell);
            Vector3 step = grid.GetCellCenterWorld(signCell + Vector3Int.up) - world;
            Transform signTransform = sign.transform;
            signTransform.SetPositionAndRotation(world + step * 0.22f, Quaternion.identity);
            signTransform.localScale = Vector3.one;
            SpriteRenderer renderer = sign.GetComponent<SpriteRenderer>();
            float height = renderer != null && renderer.sprite != null
                ? renderer.sprite.bounds.size.y * Mathf.Abs(signTransform.lossyScale.y)
                : 0f;
            if (height > 0f)
                signTransform.localScale = Vector3.one *
                    (SignHeightInCells * step.magnitude / height);
            sign.SetActive(true);
        }

        private static bool TryUseCell(TilemapMapRoot map, Vector3Int cell, ref Vector3Int result)
        {
            if (map.Ground == null || !map.Ground.HasTile(cell) ||
                (map.Collision != null && map.Collision.HasTile(cell)) ||
                (map.Above != null && map.Above.HasTile(cell)))
                return false;
            result = cell;
            return true;
        }
    }
}
