using UnityEngine;

namespace MixMaster.Core
{
    /// <summary>
    /// Appearance data is deliberately separate from the real species used
    /// for attack type, innate skills, breeding, stats and drop calculations.
    /// </summary>
    public static class MonsterAppearance
    {
        public static MonsterSO Resolve(OwnedMonsterRecord record, MonsterCatalogSO catalog)
        {
            if (record == null || catalog == null) return null;
            var skin = catalog.GetMonster(record.skinMonsterId);
            return HasWorldSprite(skin) ? skin : catalog.GetMonster(record.monsterId);
        }

        public static bool HasWorldSprite(MonsterSO species)
            => species != null && species.sprite != null;

        public static Sprite WorldSprite(OwnedMonsterRecord record, MonsterCatalogSO catalog)
        {
            var species = Resolve(record, catalog);
            return species != null ? (species.sprite != null ? species.sprite : species.icon) : null;
        }

        public static Sprite Portrait(OwnedMonsterRecord record, MonsterCatalogSO catalog)
        {
            var species = Resolve(record, catalog);
            return species != null ? (species.icon != null ? species.icon : species.sprite) : null;
        }
    }
}
