using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace MixMaster.Core
{
    [CreateAssetMenu(
        fileName = "Map_",
        menuName = "MixMaster/Data/Map")]
    public sealed class MapSO : ScriptableObject
    {
        [Header("Identity")]
        public string mapId;
        public string displayName;
        [TextArea(2, 5)] public string description;
        public Sprite thumbnail;

        internal static string FormatNumberedName(string id, string name)
        {
            id = id ?? string.Empty;
            string label = string.IsNullOrWhiteSpace(name) ? id : name;
            if (id.StartsWith("MAP_", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(id.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture,
                    out int number) && number > 0)
                return number.ToString(CultureInfo.InvariantCulture) + "." + label;

            return label;
        }

        [Header("Map Type")]
        [Tooltip("Treat this map as a town, including HP/MP recovery on entry.")]
        public bool isTown;

        [Header("Scene (Legacy / shared scene)")]
        public string explorationSceneName;
        public string dungeonSceneName;

        [Header("Map Layout")]
        public string layoutJsonName;
        public TextAsset layoutJson;
        public string thumbnailKey;

        [Header("Map Connections")]
        [Tooltip("CSV direction(s) for entering this map, e.g. 上, 左 or N,W.")]
        public string entranceDirections;
        [Tooltip("CSV direction(s) for leaving this map, e.g. 下, 右 or S,E.")]
        public string exitDirections;

        [Header("CSV Map Destinations")]
        [Tooltip("When enabled, these four destinations control exits instead of JSON flags.")]
        public bool useExplicitDestinations;
        public MapSO destinationUp;
        public MapSO destinationDown;
        public MapSO destinationLeft;
        public MapSO destinationRight;

        [Min(1)] public int recommendedLevel = 1;

        [Header("Monsters")]
        // Maintained for compatibility with existing title pool and other systems.
        public List<MonsterSO> monsters = new List<MonsterSO>();

        [Tooltip("CSV normal monster slots 01-05, in exact spawn order.")]
        public List<MonsterSO> normalMonsters = new List<MonsterSO>();
        public MonsterSO bossMonster;
        [Min(1)] public int normalMonsterLevel = 1;
        [Tooltip("フィールドの強敵の基準出現レベル。")]
        [Min(1)] public int strongMonsterLevel = 5;

        [Header("Dungeon")]
        public MaterialSO dungeonMaterial;

        [Tooltip("Equipment rewarded by this map's dungeon. " +
            "Also used for the very rare normal-monster equipment roll.")]
        public List<EquipmentSO> dungeonEquipment =
            new List<EquipmentSO>();

        /// <summary>
        /// Creates the map-wide title pool from every monster on this map.
        /// Duplicate TitleSO references are returned only once.
        /// </summary>
        public List<TitleSO> BuildTitlePool()
        {
            List<TitleSO> result = new List<TitleSO>();
            HashSet<TitleSO> unique = new HashSet<TitleSO>();

            for (int i = 0; i < monsters.Count; i++)
            {
                MonsterSO monster = monsters[i];

                if (monster == null || monster.titlePool == null)
                    continue;

                for (int j = 0; j < monster.titlePool.Count; j++)
                {
                    TitleSO title = monster.titlePool[j];

                    if (title != null && unique.Add(title))
                        result.Add(title);
                }
            }

            return result;
        }
    }
}

