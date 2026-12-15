using System;
using System.Collections.Generic;
using System.Globalization;

namespace MixMaster.Core
{
    [Serializable]
    public sealed class EquipmentDeliveryRecord
    {
        public int region;
        public EquipmentRecord item;
    }

    internal static class EquipmentDeliveryRules
    {
        internal const int SlotsPerDungeon = 3;
        internal const int BonusPercentagePointsPerSlot = 10;

        internal static double MaterialRateBonus(int count) =>
            Math.Max(0, count) * BonusPercentagePointsPerSlot / 100d;

        // Both lists change before saving, and both roll back together on failure.
        internal static bool TryTransfer(List<EquipmentRecord> inventory, EquipmentRecord current,
            EquipmentRecord replacement, Func<bool> save)
        {
            int index = inventory.IndexOf(current);
            if (index < 0 || (replacement != null && inventory.Exists(item =>
                    item != null && item.uniqueId == replacement.uniqueId)))
                return false;

            if (replacement == null) inventory.RemoveAt(index);
            else inventory[index] = replacement;

            bool saved = false;
            try
            {
                saved = save();
                return saved;
            }
            finally
            {
                if (!saved)
                {
                    if (replacement == null) inventory.Insert(index, current);
                    else inventory[index] = current;
                }
            }
        }
    }

    // Values are the permanent region IDs. Do not reorder or reuse them.
    internal enum DeliveryBonus
    {
        DefeatGold = 1,
        FieldMaterial = 2,
        PlayerExperience = 3,
        PartyExperience = 4,
        FieldRecruitChance = 5,
        RecruitTitleChance = 6,
        ReturnGoldProtection = 7,
        EquipmentSale = 8,
        MonsterSale = 9,
        StrongEnemyGold = 10,
        FieldRespawn = 11,
        StrongEnemyExperience = 12,
        PlayerHp = 13,
        PlayerMp = 14,
        PlayerAttack = 15,
        PlayerMagic = 16,
        PlayerDefense = 17,
        PlayerMagicDefense = 18,
        FieldMovement = 19,
        NormalAttackSpeed = 20,
        MeleeRange = 21,
        MagicRange = 22,
        NormalCriticalRate = 23,
        NormalCriticalMultiplier = 24,
        WeaknessDamage = 25,
        DungeonBossDamage = 26,
        DungeonBossGuard = 27,
        PartyHp = 28,
        PartyMp = 29,
        PlayerSkillDamage = 30,
        PlayerSkillHealing = 31,
        PlayerSkillMp = 32,
        PlayerSkillCooldown = 33,
        HpPotion = 34,
        MpPotion = 35,
        RecoveryCooldown = 36,
        LureDuration = 37,
        RecoveryPrice = 38,
        PartySkillHealingReceived = 39,
        DungeonEnemyMaterial = 40,
        MidBossGold = 41,
        FinalBossExperience = 42,
        DungeonClearMaterial = 43,
        DangerClearMaterial = 44,
        DangerGuard = 45,
        DungeonEquipmentMinimum = 46,
        EnhanceGold = 47,
        EnhanceMaterial = 48,
        ReforgeMaterial = 49,
        ReforgeMinimum = 50,
        RecruitAltarCost = 51,
        DungeonUpgradeCost = 52,
        BreedingChance = 53,
        BreedingMaterial = 54,
        BreedingSkillPoint = 55,
        BreedingTitle = 56,
        FarmExperience = 57,
        RaidMedal = 58,
        OfflineGold = 59,
        OfflineMaterial = 60,
        OfflineExperience = 61,
    }

    [Serializable]
    public sealed class RegionDeliveryRecord
    {
        public int region;
        public long delivered;
    }

    internal sealed class RegionDeliveryDraft
    {
        private readonly Dictionary<string, long> amounts = new Dictionary<string, long>(StringComparer.Ordinal);
        internal IReadOnlyDictionary<string, long> Amounts => amounts;
        internal long Total { get; private set; }

        internal long Get(string materialId) => amounts.TryGetValue(materialId, out long amount) ? amount : 0L;

        internal void Set(string materialId, long requested, long owned, long goalRemaining)
        {
            long otherMaterials = Total - Get(materialId);
            long amount = RegionDeliveryRules.ClampInput(requested, owned, goalRemaining, otherMaterials);
            if (amount > 0L) amounts[materialId] = amount;
            else amounts.Remove(materialId);
            Total = otherMaterials + amount;
        }

        internal void Clear()
        {
            amounts.Clear();
            Total = 0L;
        }
    }

    internal static class RegionDeliveryRules
    {
        internal const int RegionCount = 61;
        internal const long Target = 10_000_000L;

        internal const int RaidWinsPerBonus = 20;
        private const int DefaultReturnGoldLossPercent = 50;
        private const string SignedValue = "{0:＋0.##;−0.##;0}";

        // Index by the permanent region ID minus one. Values are shared by
        // gameplay and the donation screen in the units shown by each entry.
        private static readonly (decimal Amount, string Description)[] Bonuses =
        {
            (10m, "敵の討伐ゴールド " + SignedValue + "G"),
            (1m, "フィールドで素材がドロップしたとき " + SignedValue + "個"),
            (5m, "主人公の討伐経験値 " + SignedValue + "％"),
            (5m, "編成中の仲間の討伐経験値 " + SignedValue + "％"),
            (0.5m, "フィールドのモンスター獲得率 " + SignedValue + "ポイント"),
            (0.25m, "獲得する仲間の称号付与率 " + SignedValue + "ポイント"),
            (40m, "死亡時の通常帰還で失うゴールドを所持金の" + DefaultReturnGoldLossPercent + "％から{0:0.##}％に軽減"),
            (10m, "装備の売却額 " + SignedValue + "G"),
            (10m, "モンスターの売却額 " + SignedValue + "G"),
            (50m, "フィールドの強敵の討伐ゴールド " + SignedValue + "G"),
            (-5m, "フィールドの通常敵の再出現間隔 " + SignedValue + "％"),
            (50m, "フィールドの強敵の討伐経験値 " + SignedValue + "％"),
            (10m, "主人公の最大HP " + SignedValue + "％"),
            (10m, "主人公の最大MP " + SignedValue + "％"),
            (5m, "主人公の攻撃力 " + SignedValue + "％"),
            (5m, "主人公の魔力 " + SignedValue + "％"),
            (5m, "主人公の防御力 " + SignedValue + "％"),
            (5m, "主人公の魔法防御力 " + SignedValue + "％"),
            (5m, "主人公のフィールド移動速度 " + SignedValue + "％"),
            (5m, "主人公の通常攻撃速度 " + SignedValue + "％"),
            (5m, "主人公の通常近接攻撃の範囲 " + SignedValue + "％"),
            (5m, "主人公の通常魔弾の射程 " + SignedValue + "％"),
            (5m, "主人公の通常攻撃のクリティカル率 " + SignedValue + "ポイント"),
            (0.25m, "主人公の通常攻撃のクリティカル倍率 " + SignedValue + "倍"),
            (25m, "主人公が弱点を突いたときのダメージ " + SignedValue + "％"),
            (25m, "主人公からダンジョンボスへのダメージ " + SignedValue + "％"),
            (-5m, "主人公がダンジョンボスから受けるダメージ " + SignedValue + "％"),
            (10m, "編成中の仲間の最大HP " + SignedValue + "％"),
            (10m, "編成中の仲間の最大MP " + SignedValue + "％"),
            (5m, "主人公の攻撃スキルのダメージ " + SignedValue + "％"),
            (5m, "主人公のHP回復スキルの回復量 " + SignedValue + "％"),
            (-5m, "主人公のスキル消費MP " + SignedValue + "％"),
            (-5m, "主人公のスキル再使用時間 " + SignedValue + "％"),
            (10m, "HP回復薬の回復量 " + SignedValue + "％"),
            (10m, "MP回復薬の回復量 " + SignedValue + "％"),
            (-0.5m, "回復薬の共通再使用待ち時間 " + SignedValue + "秒"),
            (30m, "魔寄せの鈴の効果時間 " + SignedValue + "秒"),
            (-10m, "HP・MP回復薬の購入価格 " + SignedValue + "％"),
            (10m, "編成中の仲間が回復スキルから受けるHP回復量 " + SignedValue + "％"),
            (10m, "ダンジョンの雑魚が素材をドロップしたとき " + SignedValue + "個"),
            (100m, "ダンジョン中ボスの討伐ゴールド " + SignedValue + "G"),
            (50m, "ダンジョン最終ボスの討伐経験値 " + SignedValue + "％"),
            (10m, "ダンジョンクリア時の固有素材 " + SignedValue + "個"),
            (3m, "危険ルートの素材報酬が出たとき " + SignedValue + "個"),
            (-5m, "主人公が危険ルートの敵から受けるダメージ " + SignedValue + "％"),
            (3m, "ダンジョンの装備報酬の最低Lv " + SignedValue),
            (-30m, "通常の装備強化のゴールド費用 " + SignedValue + "％"),
            (-10m, "通常の装備強化の素材費用 " + SignedValue + "％"),
            (-10m, "再錬成の素材費用 " + SignedValue + "％"),
            (10m, "再錬成のドロップ率補正の最低値 " + SignedValue + "ポイント"),
            (-10m, "活性化祭壇で獲得率を強化する素材費用 " + SignedValue + "％"),
            (-10m, "ダンジョン強化の固有素材費用 " + SignedValue + "％"),
            (1m, "配合の最終成功率 " + SignedValue + "ポイント"),
            (-10m, "配合の成功率を上げる投入素材の必要数 " + SignedValue + "％"),
            (10m, "配合で生まれる子の未使用SP " + SignedValue),
            (10m, "称号を継承しなかった配合の子の称号付与率 " + SignedValue + "ポイント"),
            (10m, "ファームの経験値配分率 " + SignedValue + "ポイント"),
            (10m, "解放後のファームレイド" + RaidWinsPerBonus + "勝ごとにレイド勲晶 " + SignedValue + "個"),
            (10m, "オフライン報酬のゴールド " + SignedValue + "％"),
            (100m, "オフライン報酬の素材 " + SignedValue + "個（素材の種類ごと）"),
            (10m, "オフライン報酬の経験値 " + SignedValue + "％"),
        };

        internal static bool IsRegion(int region) => region >= 1 && region <= RegionCount;

        internal static string MapId(int region) =>
            "MAP_" + region.ToString("D3", CultureInfo.InvariantCulture);

        internal static decimal Amount(DeliveryBonus bonus) => Bonuses[(int)bonus - 1].Amount;

        internal static string Describe(int region)
        {
            if (!IsRegion(region)) return string.Empty;
            var bonus = Bonuses[region - 1];
            return string.Format(CultureInfo.InvariantCulture, bonus.Description, bonus.Amount);
        }

        internal static long NormalizeDelivered(long delivered) =>
            Math.Max(0L, Math.Min(Target, delivered));

        internal static long ClampInput(long requested, long owned, long remaining, long otherMaterials) =>
            Math.Max(0L, Math.Min(requested, Math.Min(owned, remaining - otherMaterials)));

        internal static bool TryValidate(IReadOnlyDictionary<string, long> amounts,
            ISet<string> eligible, long remaining, out long total)
        {
            total = 0L;
            if (amounts == null || amounts.Count == 0 || remaining <= 0L) return false;
            foreach (var pair in amounts)
            {
                if (pair.Value <= 0L || pair.Value > remaining - total || !eligible.Contains(pair.Key))
                {
                    total = 0L;
                    return false;
                }
                total += pair.Value;
            }
            return true;
        }

        internal static long RoundPercent(long amount, decimal percent)
        {
            if (amount <= 0L || percent == 0m) return amount;
            decimal total = Math.Round(amount * (1m + percent / 100m), MidpointRounding.AwayFromZero);
            return (long)Math.Max(0m, Math.Min(long.MaxValue, total));
        }

        internal static long Discount(long cost, decimal percent)
        {
            if (cost <= 0L) return cost;
            return (long)Math.Max(1m, Math.Round(cost * (1m - percent / 100m), MidpointRounding.AwayFromZero));
        }

        internal static long AddToPositive(long value, long bonus) =>
            value <= 0L ? value : value > long.MaxValue - bonus ? long.MaxValue : value + bonus;

        // The old save stores hundredths of EXP. Keep it and carry
        // thousandths separately so fractional distribution rates stay exact.
        internal static long FarmShare(long amount, int tenthsOfPercent,
            ref int hundredths, ref int thousandths)
        {
            const int denominator = 1000;
            int partial = (int)(amount % denominator) * tenthsOfPercent + hundredths * 10 + thousandths;
            long share = (amount / denominator) * tenthsOfPercent + partial / denominator;
            hundredths = partial % denominator / 10;
            thousandths = partial % 10;
            return share;
        }

        internal static decimal ReturnGoldLossPercent(bool compensated) =>
            compensated ? Amount(DeliveryBonus.ReturnGoldProtection) : DefaultReturnGoldLossPercent;

        internal static long ReturnGoldLoss(long gold, bool compensated) =>
            gold <= 0L ? 0L : (long)Math.Floor(gold * ReturnGoldLossPercent(compensated) / 100m);
    }
}
