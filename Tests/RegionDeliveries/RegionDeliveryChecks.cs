using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using MixMaster.Core;
using MixMaster.Monsters;
using MixMaster.World;
using UnityEngine;

internal static class RegionDeliveryChecks
{
    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { IncludeFields = true };
    private static MapCatalogSO catalog;
    private const long Target = RegionDeliveryRules.Target;

    public static int Main()
    {
        catalog = new MapCatalogSO();
        Resources.Asset = catalog;
        Action[] tests =
        {
            CatalogAndBonusIds, RegionalMaterials, MixedDonation, InvalidRequests,
            InventoryCapAndInstallments, ExactThresholdAndRepeat, DraftEntryAllAndClear, SaveFailureAndRetry,
            OldSaveRoundTrip, DuplicateAndInvalidSaveEntries, ReentrantSave, RefreshEffectiveStats,
            FlatMaterialBonuses, DamageRolesAndStacking, UpgradePricing, RelativeEquipmentDropChance, EquipmentCriticalChance,
            GiantFieldChecks.Run,
            AltarChances, FieldRespawnSkipsStrongEnemies, DeathPenalty, ChildBreedingBonuses,
            FarmXpRemainder, FarmExperienceBonus, FarmUpgradeRequiresThousandLv10Wins, RaidCounterResumes,
            OfflinePreviewMatchesClaim, OfflineCapAcrossSessions, OfflineMinimumAway, OfflineReminderLifecycle, OfflineChestAtomic, LongOverflow, EquipmentCollectionTransfers
        };
        foreach (Action test in tests)
        {
            test();
            Console.WriteLine("PASS " + test.Method.Name);
        }
        Console.WriteLine(tests.Length + " tests passed.");
        return 0;
    }

    private static void EquipmentCriticalChance()
    {
        void Near(float expected, float actual) => True(Math.Abs(expected - actual) < 1e-5f);
        var basis = new CharacterStats { criticalRate = 0.05f, criticalMultiplier = 1.5f,
            moveSpeed = 2f, attackRange = 2.5f };
        var iv = new MonsterIndividualValues();
        var title = new StatPercentageModifiers { criticalRate = 0.2f };
        var item = new StatPercentageModifiers { criticalRate = 0.0795f,
            criticalMultiplier = 0.3f, moveSpeed = 0.15f, attackRange = 0.2f,
            resistanceBonus = new ElementResistanceSet { fire = 0.28f } };
        Near(0.05f, StatCalculator.CalculateStats(basis, 1, iv).criticalRate);
        Near(0.06f, StatCalculator.CalculateStats(basis, 1, iv, title).criticalRate);
        var stats = StatCalculator.CalculateStats(basis, 1, iv, null, new[] { item });
        Near(0.1295f, stats.criticalRate);
        Near(1.95f, stats.criticalMultiplier);
        Near(4.6f, stats.moveSpeed);
        Near(3f, stats.attackRange);
        Near(0.28f, stats.resistances.fire);
        iv.criticalRate = 100;
        Near(0.1695f, StatCalculator.CalculateStats(basis, 9999, iv, title, new[] { item }).criticalRate);
        iv.criticalRate = 50;
        var triple = StatCalculator.CalculateStats(basis, 1, iv, null, new[] { item, item, item });
        Near(0.2885f, triple.criticalRate);
        Near(0.8f, triple.resistances.fire);
        basis.criticalRate = 0.98f;
        Near(1f, StatCalculator.CalculateStats(basis, 1, iv, null, new[] { item }).criticalRate);
        basis.criticalRate = 0.05f;
        Near(0f, StatCalculator.CalculateStats(basis, 1, iv, null, new[] {
            new StatPercentageModifiers { criticalRate = -0.1f } }).criticalRate);
    }

    private static void RelativeEquipmentDropChance()
    {
        const double basis = 0.0005d;
        void Near(double expected, double bonus) =>
            True(Math.Abs(expected - DungeonUpgradeBalance.NormalEquipmentChance(basis, bonus)) < 1e-12);

        Near(basis, 0d);
        Near(0.000503d, 0.6d);
        Near(0.000601d, 20.2d);
        Near(0.000904d, 20.2d * 4d);
        Near(0.001d, 100d);
        Near(0d, -100d);
        Near(0d, -1000d);
        Near(basis, double.NaN);
        Near(1d, double.MaxValue);
        Near(1d, double.PositiveInfinity);
        Equal(0d, DungeonUpgradeBalance.NormalEquipmentChance(0d, double.PositiveInfinity));
        Equal(0d, DungeonUpgradeBalance.NormalEquipmentChance(double.NaN, 50d));
        Equal(1d, DungeonUpgradeBalance.NormalEquipmentChance(1d, 10d));
    }

    private static void EquipmentCollectionTransfers()
    {
        using var fixture = new Fixture();
        MapSO first = RegionDeliveryManager.GetRegion(1);
        first.dungeonEquipment.Add(new EquipmentSO { equipmentId = "sword" });
        first.dungeonEquipment.Add(new EquipmentSO { equipmentId = "sword" });
        first.dungeonEquipment.Add(new EquipmentSO { equipmentId = "armor" });
        first.dungeonEquipment.Add(new EquipmentSO { equipmentId = "ring" });
        first.dungeonEquipment.Add(new EquipmentSO { equipmentId = "extra" });
        Equal("sword,armor,ring", string.Join(",", RegionDeliveryManager.GetEligibleEquipment(first)
            .Select(item => item.equipmentId)));
        EquipmentRecord God(string id, string itemId) => new EquipmentRecord
        {
            uniqueId = id, equipmentId = itemId, level = 150,
            originalLevel = 100, enhancementCount = 50, reforgeDropRatePercent = 42
        };
        var one = God("a", "sword");
        var two = God("b", "sword");
        var three = God("c", "armor");
        var underleveled = new EquipmentRecord { uniqueId = "d", equipmentId = "sword", level = 100 };
        var inventory = fixture.Equipment;
        inventory.Inventory.AddRange(new[] { one, two, three, underleveled });
        True(!fixture.Manager.TrySubmitEquipment(2, "sword", "a", out _));
        True(!fixture.Manager.TrySubmitEquipment(1, "armor", "a", out _));
        True(!fixture.Manager.TrySubmitEquipment(1, "sword", "d", out _));
        one.isLocked = true;
        True(!fixture.Manager.TrySubmitEquipment(1, "sword", "a", out _));
        one.isLocked = false;
        one.isFavorite = true;
        True(!fixture.Manager.TrySubmitEquipment(1, "sword", "a", out _));
        one.isFavorite = false;
        inventory.WornId = one.uniqueId;
        True(!fixture.Manager.TrySubmitEquipment(1, "sword", "a", out _));
        inventory.WornId = null;
        fixture.SaveSucceeds = false;
        True(!fixture.Manager.TrySubmitEquipment(1, "sword", "a", out _));
        Equal(one, inventory.Inventory[0]);
        Equal(0, fixture.Manager.EquipmentCollectionCount);
        fixture.SaveSucceeds = true;
        True(fixture.Manager.TrySubmitEquipment(1, "sword", "a", out _));
        True(!inventory.Inventory.Contains(one));
        Equal(0.1d, RegionDeliveryManager.EquipmentMaterialRateBonus);
        fixture.SaveSucceeds = false;
        True(!fixture.Manager.TrySubmitEquipment(1, "sword", "b", out _));
        True(inventory.Inventory.Contains(two) && !inventory.Inventory.Contains(one));
        Equal(one, fixture.Manager.GetDeliveredEquipment(1, "sword"));
        fixture.SaveSucceeds = true;
        True(fixture.Manager.TrySubmitEquipment(1, "sword", "b", out _));
        True(inventory.Inventory.Contains(one) && !inventory.Inventory.Contains(two));
        Equal(0.1d, RegionDeliveryManager.EquipmentMaterialRateBonus);
        True(fixture.Manager.TrySubmitEquipment(1, "armor", "c", out _));
        var saved = fixture.GetSaved();
        Equal(2, saved.equipmentDeliveries.Count);
        fixture.Manager.Restore(new GameSaveData());
        Equal(0, fixture.Manager.EquipmentCollectionCount);
        fixture.Manager.Restore(saved);
        Equal(0.2d, RegionDeliveryManager.EquipmentMaterialRateBonus);
        Equal("b", fixture.Manager.GetDeliveredEquipment(1, "sword").uniqueId);
        Equal(42, fixture.Manager.GetDeliveredEquipment(1, "sword").reforgeDropRatePercent);
        Equal(18.3d, EquipmentDeliveryRules.MaterialRateBonus(61 * 3));
    }

    private static void CatalogAndBonusIds()
    {
        using var fixture = new Fixture();
        var amounts = new decimal[]
        {
            10m, 1m, 5m, 5m, 0.5m, 0.25m, 40m, 10m, 10m, 50m,
            -5m, 50m, 10m, 10m, 5m, 5m, 5m, 5m, 5m, 5m,
            5m, 5m, 5m, 0.25m, 25m, 25m, -5m, 10m, 10m, 5m,
            5m, -5m, -5m, 10m, 10m, -0.5m, 30m, -10m, 10m, 10m,
            100m, 50m, 10m, 3m, -5m, 3m, -30m, -10m, -10m, 10m,
            -10m, -10m, 1m, -10m, 10m, 10m, 10m, 10m, 10m, 100m,
            10m,
        };
        Equal(amounts.Length, Enum.GetValues<DeliveryBonus>().Length);
        fixture.Restore(Enum.GetValues<DeliveryBonus>().Select(bonus => (bonus, Target)).ToArray());
        for (int id = 1; id <= 61; id++)
        {
            True(Enum.IsDefined(typeof(DeliveryBonus), id));
            Equal("MAP_" + id.ToString("D3"), RegionDeliveryRules.MapId(id));
            True(RegionDeliveryRules.Describe(id).Length > 0);
            Equal(amounts[id - 1], RegionDeliveryManager.Amount((DeliveryBonus)id));
        }
        Equal(7, (int)DeliveryBonus.ReturnGoldProtection);
        Equal(61, (int)DeliveryBonus.OfflineExperience);
        Equal("", RegionDeliveryRules.Describe(62));
        True(RegionDeliveryRules.Describe(5).EndsWith("＋0.5%", StringComparison.Ordinal));
        True(RegionDeliveryRules.Describe(7).Contains("50％から40％", StringComparison.Ordinal));
        True(RegionDeliveryRules.Describe(24).EndsWith("＋0.25倍", StringComparison.Ordinal));
        True(RegionDeliveryRules.Describe(36).EndsWith("−0.5秒", StringComparison.Ordinal));
        True(RegionDeliveryRules.Describe(49).EndsWith("−10％", StringComparison.Ordinal));
        True(RegionDeliveryRules.Describe(58).EndsWith("＋10個", StringComparison.Ordinal));
        True(RegionDeliveryRules.Describe(60).EndsWith("＋100個（素材の種類ごと）", StringComparison.Ordinal));
    }

    private static void RegionalMaterials()
    {
        using var fixture = new Fixture();
        MapSO map = RegionDeliveryManager.GetRegion(1);
        Equal("1.Test field", MapSO.FormatNumberedName(map.mapId, map.displayName));
        Equal("fang,hide,dungeon", string.Join(",", RegionDeliveryManager.GetEligibleMaterials(map)
            .Select(material => material.materialId)));
        True(RegionDeliveryManager.GetRegion(0) == null);
        True(RegionDeliveryManager.GetRegion(62) == null);

        fixture.Stock(("fang", 80), ("different", 80));
        True(!fixture.Manager.TrySubmit(1, Amounts(("different", 1)), out _));
        True(!fixture.Manager.TrySubmit(2, Amounts(("fang", 1)), out _));
        Equal(80L, fixture.Inventory.GetAmount("different"));
        Equal(0, fixture.Saves);
    }

    private static void MixedDonation()
    {
        using var fixture = new Fixture();
        fixture.Stock(("fang", 90), ("hide", 80), ("dungeon", 60));
        var events = new List<string>();
        fixture.Inventory.MaterialChanged += (id, delta, amount) =>
        {
            Equal(1, fixture.Saves);
            Equal(115L, fixture.Manager.GetDelivered(1));
            events.Add($"{id}/{delta}/{amount}");
        };
        True(fixture.Manager.TrySubmit(1, Amounts(("fang", 50), ("hide", 35), ("dungeon", 30)), out _));
        Equal(115L, fixture.GetSaved().regionDeliveries.Single().delivered);
        Equal(40L, fixture.GetSaved().materials.Single(row => row.materialId == "fang").amount);
        Equal("fang/-50/40,hide/-35/45,dungeon/-30/30", string.Join(",", events));
        Equal(0L, fixture.Manager.GetDelivered(2));
        True(!RegionDeliveryManager.Has(DeliveryBonus.DefeatGold));
    }

    private static void InvalidRequests()
    {
        using var fixture = new Fixture();
        fixture.Stock(("fang", 3), ("hide", 7));
        foreach (var amounts in new[]
        {
            null, Amounts(), Amounts(("fang", -1)), Amounts(("fang", 0)), Amounts(("fang", long.MaxValue)),
            Amounts(("fang", 1), ("hide", 8)), Amounts(("fang", 1), ("different", 1))
        })
            True(!fixture.Manager.TrySubmit(1, amounts, out _));
        True(!fixture.Manager.TrySubmit(-1, Amounts(("fang", 1)), out _));
        fixture.Save.IsInitialized = false;
        True(!fixture.Manager.TrySubmit(1, Amounts(("fang", 1)), out _));
        Equal(3L, fixture.Inventory.GetAmount("fang"));
        Equal(7L, fixture.Inventory.GetAmount("hide"));
        Equal(0L, fixture.Manager.GetDelivered(1));
        Equal(0, fixture.Saves);
    }

    private static void InventoryCapAndInstallments()
    {
        using var fixture = new Fixture();
        for (int i = 0; i < 10; i++)
        {
            fixture.Stock(("fang", long.MaxValue));
            Equal(999_999L, fixture.Inventory.GetAmount("fang"));
            True(fixture.Manager.TrySubmit(1, Amounts(("fang", 999_999L)), out _));
        }
        Equal(Target - 10, fixture.Manager.GetDelivered(1));
        fixture.Stock(("fang", 10));
        True(fixture.Manager.TrySubmit(1, Amounts(("fang", 10)), out _));
        True(RegionDeliveryManager.Has(DeliveryBonus.DefeatGold));
        Equal(11, fixture.Saves);
    }

    private static void ExactThresholdAndRepeat()
    {
        using var fixture = new Fixture();
        fixture.Restore((DeliveryBonus.DefeatGold, Target - 15));
        fixture.Stock(("fang", 100), ("hide", 100));
        True(!fixture.Manager.TrySubmit(1, Amounts(("fang", 10), ("hide", 10)), out _));
        Equal(100L, fixture.Inventory.GetAmount("fang"));
        long max = RegionDeliveryRules.ClampInput(100, 100, 15, 10);
        Equal(5L, max);
        Equal(0L, RegionDeliveryRules.ClampInput(-1, 100, 15, 10));
        Equal(3L, RegionDeliveryRules.ClampInput(100, 3, 15, 10));
        True(fixture.Manager.TrySubmit(1, Amounts(("fang", 10), ("hide", max)), out _));
        Equal(95L, fixture.Inventory.GetAmount("hide"));
        True(RegionDeliveryManager.Has(DeliveryBonus.DefeatGold));
        Equal(210L, RegionDeliveryManager.Add(200, DeliveryBonus.DefeatGold));
        True(!fixture.Manager.TrySubmit(1, Amounts(("fang", 1)), out _));
        Equal(1, fixture.Saves);
    }

    private static void DraftEntryAllAndClear()
    {
        using var fixture = new Fixture();
        fixture.Restore((DeliveryBonus.DefeatGold, Target - 15));
        fixture.Stock(("fang", 10), ("hide", 100));
        var draft = new RegionDeliveryDraft();
        draft.Set("fang", 4L, 10L, 15L);
        draft.Set("hide", 100L, 100L, 15L);
        Equal(11L, draft.Get("hide"));
        Equal(15L, draft.Total);
        draft.Set("fang", 0L, 10L, 15L);
        Equal(11L, draft.Total);
        draft.Set("hide", 100L, 100L, 15L);
        Equal(15L, draft.Total);
        Equal(100L, fixture.Inventory.GetAmount("hide"));
        True(fixture.Manager.TrySubmit(1, draft.Amounts, out _));
        Equal(85L, fixture.Inventory.GetAmount("hide"));
        Equal(10L, fixture.Inventory.GetAmount("fang"));
        draft.Clear();
        Equal(0L, draft.Total);
        Equal(0, draft.Amounts.Count);
    }

    private static void SaveFailureAndRetry()
    {
        using var fixture = new Fixture();
        fixture.Restore((DeliveryBonus.DefeatGold, Target - 15));
        fixture.Stock(("fang", 100), ("hide", 50));
        int notifications = 0;
        fixture.Inventory.MaterialChanged += (_, _, _) => notifications++;
        fixture.SaveSucceeds = false;
        True(!fixture.Manager.TrySubmit(1, Amounts(("fang", 10), ("hide", 5)), out string error));
        True(error.Contains("保存"));
        Equal(100L, fixture.Inventory.GetAmount("fang"));
        Equal(50L, fixture.Inventory.GetAmount("hide"));
        Equal(Target - 15, fixture.Manager.GetDelivered(1));
        True(!RegionDeliveryManager.Has(DeliveryBonus.DefeatGold));
        Equal(0, notifications);
        fixture.SaveSucceeds = true;
        True(fixture.Manager.TrySubmit(1, Amounts(("fang", 10), ("hide", 5)), out _));
        True(RegionDeliveryManager.Has(DeliveryBonus.DefeatGold));
        Equal(2, notifications);
    }

    private static void OldSaveRoundTrip()
    {
        using var fixture = new Fixture();
        var legacy = JsonSerializer.Deserialize<GameSaveData>(
            "{\"version\":27,\"gold\":80,\"materials\":[{\"materialId\":\"fang\",\"amount\":45}],"
            + "\"journal\":{\"history\":[{\"successPercent\":80}]}}", JsonOptions);
        fixture.Manager.Restore(legacy);
        fixture.Inventory.RestoreMaterials(legacy.materials);
        Equal(45L, fixture.Inventory.GetAmount("fang"));
        Equal(80f, legacy.journal.history.Single().successPercent);
        Equal(0L, fixture.Manager.GetDelivered(1));

        var everyRegion = Enum.GetValues<DeliveryBonus>();
        fixture.Restore(everyRegion.Select(bonus => (bonus, Target)).ToArray());
        var snapshot = new GameSaveData();
        fixture.Manager.Capture(snapshot);
        fixture.Manager.Restore(legacy);
        fixture.Manager.Restore(JsonSerializer.Deserialize<GameSaveData>(
            JsonSerializer.Serialize(snapshot, JsonOptions), JsonOptions));
        True(everyRegion.All(RegionDeliveryManager.Has));
    }

    private static void DuplicateAndInvalidSaveEntries()
    {
        using var fixture = new Fixture();
        fixture.Manager.Restore(new GameSaveData { regionDeliveries = null });
        Equal(0L, fixture.Manager.GetDelivered(1));
        var data = new GameSaveData { regionDeliveries = new List<RegionDeliveryRecord>
        {
            new RegionDeliveryRecord { region = 1, delivered = 50 },
            new RegionDeliveryRecord { region = 1, delivered = 45 },
            new RegionDeliveryRecord { region = 2, delivered = long.MaxValue },
            new RegionDeliveryRecord { region = 3, delivered = -40 },
            new RegionDeliveryRecord { region = 0, delivered = Target },
            new RegionDeliveryRecord { region = 62, delivered = Target },
            null
        }};
        fixture.Manager.Restore(data);
        Equal(50L, fixture.Manager.GetDelivered(1));
        Equal(Target, fixture.Manager.GetDelivered(2));
        Equal(0L, fixture.Manager.GetDelivered(3));
        Equal(0L, fixture.Manager.GetDelivered(62));
    }

    private static void ReentrantSave()
    {
        using var fixture = new Fixture();
        fixture.Stock(("fang", 100));
        fixture.Save.Persist = () =>
        {
            True(!fixture.Manager.TrySubmit(1, Amounts(("fang", 50)), out _));
            Equal(20L, fixture.Manager.GetDelivered(1));
            Equal(80L, fixture.Inventory.GetAmount("fang"));
            return true;
        };
        True(fixture.Manager.TrySubmit(1, Amounts(("fang", 20)), out _));
        Equal(80L, fixture.Inventory.GetAmount("fang"));
    }

    private static void RefreshEffectiveStats()
    {
        using var fixture = new Fixture();
        fixture.Restore((DeliveryBonus.PlayerHp, Target - 1), (DeliveryBonus.PartyHp, Target - 1),
            (DeliveryBonus.PartyMp, Target));
        foreach (int id in new[] { (int)DeliveryBonus.PlayerHp, (int)DeliveryBonus.PartyHp })
        {
            var map = BuildMap(id, "test");
            catalog.SetData(new List<MapSO> { map });
            fixture.Stock(("test", 1L));
            True(fixture.Manager.TrySubmit(id, Amounts(("test", 1)), out _));
        }
        Equal(1, fixture.Player.RefreshCount);
        Equal(1, fixture.Party.RefreshCount);
        var species = new MonsterSO { baseStats = new CharacterStats { maxHp = 10_000, maxMp = 5_000 } };
        var individual = new OwnedMonsterRecord();
        CharacterStats baseline = StatCalculator.CalculateOwnedMonsterStats(species, individual);
        CharacterStats boosted = StatCalculator.CalculateOwnedMonsterStats(species, individual, isFieldParty: true);
        Equal((long)Math.Round(baseline.maxHp * 1.1m, MidpointRounding.AwayFromZero), boosted.maxHp);
        Equal((long)Math.Round(baseline.maxMp * 1.1m, MidpointRounding.AwayFromZero), boosted.maxMp);
        Equal(baseline.attack, boosted.attack);
    }

    private static void FlatMaterialBonuses()
    {
        using var fixture = new Fixture();
        Equal(5L, RegionDeliveryManager.MaterialDropAmount(5L, DungeonEnemyRole.None, true));
        fixture.Restore((DeliveryBonus.FieldMaterial, Target), (DeliveryBonus.DungeonEnemyMaterial, Target),
            (DeliveryBonus.DungeonClearMaterial, Target), (DeliveryBonus.DangerClearMaterial, Target));
        Equal(0L, RegionDeliveryManager.MaterialDropAmount(0L, DungeonEnemyRole.None, true));
        Equal(0L, RegionDeliveryManager.MaterialDropAmount(0L, DungeonEnemyRole.Normal, false));
        Equal(6L, RegionDeliveryManager.MaterialDropAmount(5L, DungeonEnemyRole.None, true));
        Equal(5L, RegionDeliveryManager.MaterialDropAmount(5L, DungeonEnemyRole.None, false));
        Equal(15L, RegionDeliveryManager.MaterialDropAmount(5L, DungeonEnemyRole.Normal, false));
        Equal(5L, RegionDeliveryManager.MaterialDropAmount(5L, DungeonEnemyRole.MidBoss, false));
        Equal(5L, RegionDeliveryManager.MaterialDropAmount(5L, DungeonEnemyRole.Danger, false));
        Equal(510L, RegionDeliveryManager.Add(500, DeliveryBonus.DungeonClearMaterial));
        Equal(503L, RegionDeliveryManager.Add(500, DeliveryBonus.DangerClearMaterial));
        Equal(0L, RegionDeliveryManager.Add(0, DeliveryBonus.DangerClearMaterial));
    }

    private static void DamageRolesAndStacking()
    {
        using var fixture = new Fixture();
        fixture.Restore((DeliveryBonus.DungeonBossGuard, Target), (DeliveryBonus.DangerGuard, Target),
            (DeliveryBonus.DungeonBossDamage, Target), (DeliveryBonus.WeaknessDamage, Target),
            (DeliveryBonus.PlayerSkillDamage, Target));
        Equal(1_550L, RegionDeliveryManager.PlayerDamage(1_000L, DungeonEnemyRole.FinalBoss, true, true));
        Equal(1_250L, RegionDeliveryManager.PlayerDamage(1_000L, DungeonEnemyRole.MidBoss, false, false));
        Equal(1_000L, RegionDeliveryManager.PlayerDamage(1_000L, DungeonEnemyRole.Danger, false, false));
        Equal(950L, RegionDeliveryManager.Guard(1_000L, DungeonEnemyRole.MidBoss));
        Equal(950L, RegionDeliveryManager.Guard(1_000L, DungeonEnemyRole.Danger));
        Equal(1_000L, RegionDeliveryManager.Guard(1_000L, DungeonEnemyRole.Normal));
        Equal(1L, RegionDeliveryManager.Guard(1L, DungeonEnemyRole.FinalBoss));
        var strike = MaterialDropSourceInfo.Unknown();
        strike.dungeonRole = DungeonEnemyRole.Danger;
        Equal(DungeonEnemyRole.Danger, strike.Clone().dungeonRole);
    }

    private static void UpgradePricing()
    {
        using var fixture = new Fixture();
        MapSO map = BuildMap(61, "one", "two", "three", "four", "five", "six");
        map.bossMonster.monsterId = "MON_360";
        var item = new EquipmentRecord { enhancementCount = 24 };
        True(EquipmentEnhancement.TryBuildCost(item, map, out var baseline, out _));

        fixture.Restore((DeliveryBonus.EnhanceGold, Target), (DeliveryBonus.RecruitAltarCost, Target),
            (DeliveryBonus.DungeonUpgradeCost, Target));
        True(EquipmentEnhancement.TryBuildCost(item, map, out var goldOnly, out _));
        Equal(RegionDeliveryRules.Discount(baseline.gold, 30m), goldOnly.gold);
        Equal(baseline.amountPerMaterial, goldOnly.amountPerMaterial);
        Equal(1_000L, AltarBalance.GetUpgradeCost(99));
        Equal(900L, AltarBalance.GetRecruitmentUpgradeCost(99));
        Equal(900L, AltarBalance.GetMapTitleUpgradeCost(99));
        Equal(45_000L, DungeonUpgradeBalance.Cost(DungeonUpgradeType.ReforgeResearch, 0));

        fixture.Restore((DeliveryBonus.EnhanceMaterial, Target));
        True(EquipmentEnhancement.TryBuildCost(item, map, out var materialOnly, out _));
        Equal(baseline.gold, materialOnly.gold);
        Equal(RegionDeliveryRules.Discount(baseline.amountPerMaterial, 10m), materialOnly.amountPerMaterial);
    }

    private static void AltarChances()
    {
        using var fixture = new Fixture();
        fixture.Restore((DeliveryBonus.FieldRecruitChance, Target), (DeliveryBonus.RecruitTitleChance, Target));
        var species = new MonsterSO();
        GameManager.Instance = new GameManager { CurrentMode = GameMode.Exploration };
        try
        {
            True(Math.Abs(AltarBalance.GetMonsterBodyDropRate(species, null) - 0.01f) < 0.000001f);
            Equal(0f, AltarBalance.GetMonsterBodyDropRate(species, new AltarProgressRecord
            {
                dropRateLevel = AltarBalance.MonsterDropRateMaxLevel,
                postMaxMonsterDropRateScale = 0f
            }));
            GameManager.Instance.CurrentMode = GameMode.Dungeon;
            True(Math.Abs(AltarBalance.GetMonsterBodyDropRate(species, null) - 0.005f) < 0.000001f);
            True(Math.Abs(AltarBalance.GetMapTitleRate(0) - 0.0125f) < 0.000001f);
        }
        finally { GameManager.Instance = null; }
    }

    private static void FieldRespawnSkipsStrongEnemies()
    {
        using var fixture = new Fixture();
        var normal = new MonsterSO { baseRespawnInterval = 100f };
        var strong = new MonsterSO { baseRespawnInterval = 100f };
        var map = new MapSO { normalMonsterLevel = 20, strongMonsterLevel = 30, bossMonster = strong };
        var spawner = new EnemySpawnPoint { Parent = new TilemapMapRoot { MapDefinition = map } };
        FieldInfo spawnTime = typeof(EnemySpawnPoint).GetField("nextSpawnTime", BindingFlags.Instance | BindingFlags.NonPublic);

        float Schedule(MonsterSO monster)
        {
            spawner.SetMonster(monster);
            return (float)spawnTime.GetValue(spawner) - Time.time;
        }

        GameManager.Instance = new GameManager { CurrentMode = GameMode.Exploration };
        try
        {
            Equal(100f, Schedule(normal));
            fixture.Restore((DeliveryBonus.FieldRespawn, Target));
            Equal(95f, Schedule(normal));
            Equal(20, spawner.MonsterLevel);
            Equal(100f, Schedule(strong));
            Equal(30, spawner.MonsterLevel);

            // Some spawners get their monster definition from the prefab.
            var prefab = new GameObject();
            var runtime = prefab.AddComponent<MonsterRuntimeSetup>();
            spawner.SetEnemyPrefab(prefab);
            runtime.Initialize(strong, 1);
            Equal(5f, Schedule(null));
            Equal(30, spawner.MonsterLevel);
            runtime.Initialize(normal, 1);
            True(Math.Abs(Schedule(null) - 4.75f) < 0.00001f);

            GameManager.Instance.CurrentMode = GameMode.Dungeon;
            Equal(100f, Schedule(normal));
        }
        finally { GameManager.Instance = null; }
    }

    private static void DeathPenalty()
    {
        Equal(50L, RegionDeliveryRules.ReturnGoldLoss(101, false));
        Equal(40L, RegionDeliveryRules.ReturnGoldLoss(101, true));
        Equal(400L, RegionDeliveryRules.ReturnGoldLoss(1_000, true));
        Equal(0L, RegionDeliveryRules.ReturnGoldLoss(0, true));
        True(RegionDeliveryRules.ReturnGoldLoss(long.MaxValue, true) < long.MaxValue / 2);
    }

    private static void ChildBreedingBonuses()
    {
        using var fixture = new Fixture();
        fixture.Restore((DeliveryBonus.BreedingTitle, Target), (DeliveryBonus.BreedingSkillPoint, Target));
        var monsters = new MonsterManager();
        var a = monsters.ObtainMonster("MON_001");
        var b = monsters.ObtainMonster("MON_002");
        a.level = b.level = 10;
        a.skillPoints = 3;
        b.skillPoints = 7;
        var childSpecies = new MonsterSO
        {
            monsterId = "MON_003",
            titlePool = new List<TitleSO> { new TitleSO { titleId = "title" } }
        };
        // The minimum applies independently to both parents, including the final commit.
        a.level = 9;
        True(!monsters.TryCompleteBreedingAttempt(a.uniqueId, b.uniqueId, childSpecies,
            true, false, out _, preserveParentsOnSuccess: true));
        a.level = 10;
        b.level = 9;
        True(!monsters.TryCompleteBreedingAttempt(a.uniqueId, b.uniqueId, childSpecies,
            true, false, out _, preserveParentsOnSuccess: true));
        b.level = 10;

        float oldRoll = UnityEngine.Random.value;
        UnityEngine.Random.value = 0.15f;
        try
        {
            True(monsters.TryCompleteBreedingAttempt(a.uniqueId, b.uniqueId, childSpecies,
                true, false, out var child, preserveParentsOnSuccess: true));
            Equal(20, child.skillPoints);
            Equal("title", child.titleId);

            a.skillPoints = int.MaxValue - 10;
            True(monsters.TryCompleteBreedingAttempt(a.uniqueId, b.uniqueId, childSpecies,
                true, false, out child, preserveParentsOnSuccess: true));
            Equal(int.MaxValue, child.skillPoints);
        }
        finally { UnityEngine.Random.value = oldRoll; }
    }

    private static void FarmXpRemainder()
    {
        int hundredths = 50;
        int thousandths = 0;
        long total = 0L;
        for (int i = 0; i < 250; i++)
            total += RegionDeliveryRules.FarmShare(1, 502, ref hundredths, ref thousandths);
        Equal(126L, total);
        Equal(0, hundredths);
        Equal(0, thousandths);
        Equal(long.MaxValue, RegionDeliveryRules.FarmShare(long.MaxValue, 1000, ref hundredths, ref thousandths));
    }

    private static void FarmExperienceBonus()
    {
        using var fixture = new Fixture();
        var monsters = new MonsterManager();
        monsters.RestoreFarmProgress(new GameSaveData { farmLevel = 7 });
        var member = monsters.ObtainMonster("MON_001");
        True(monsters.SetFarmRegistration(member.uniqueId, true));
        Equal(50L, monsters.AwardFarmExperience(100L));
        fixture.Restore((DeliveryBonus.FarmExperience, Target));
        Equal(60f, monsters.EffectiveFarmExperienceRate);
        Equal(60L, monsters.AwardFarmExperience(100L));
    }

    private static void FarmUpgradeRequiresThousandLv10Wins()
    {
        using var fixture = new Fixture();
        var monsters = new MonsterManager();
        var reception = new RaidReception();
        int maxTier = MonsterManager.RaidTierCount - 1;
        int reward = reception.GetReward(maxTier);
        Equal(50, reward);
        Equal(7, FarmProgression.MaxLevel);
        Equal(50_000L, Enumerable.Range(1, 7).Sum(level => FarmProgression.UpgradeCost(level, reward)));

        var unlockedRaid = new GameSaveData { clearedRaidTiers = MonsterManager.RaidTierCount };
        monsters.RestoreFarmProgress(unlockedRaid);
        Equal(100L, monsters.FarmUpgradeCost);
        MonoBehaviour.SceneObject = reception;
        try
        {
            void Win(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    monsters.CompleteRaid(maxTier, reward);
                    monsters.TryUpgradeFarm();
                }
            }

            Win(999);
            Equal(6, monsters.FarmLevel);
            Equal(24_950L, monsters.RaidMaterials);
            True(!monsters.TryUpgradeFarm());
            Win(1);
            Equal(7, monsters.FarmLevel);
            Equal(0L, monsters.RaidMaterials);
            Equal(0L, monsters.FarmUpgradeCost);

            monsters.RestoreFarmProgress(unlockedRaid);
            fixture.Restore((DeliveryBonus.RaidMedal, Target));
            Win(990);
            Equal(6, monsters.FarmLevel);
            Win(1);
            Equal(7, monsters.FarmLevel);
            Equal(40L, monsters.RaidMaterials);

            typeof(RaidReception).GetField("materialsPerTier", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(reception, 7);
            monsters.RestoreFarmProgress(new GameSaveData { farmLevel = 4, raidMaterials = 9_100 });
            Equal(70, reception.GetReward(maxTier));
            Equal(9_100L, monsters.FarmUpgradeCost);
            True(monsters.TryUpgradeFarm());
            Equal(5, monsters.FarmLevel);
            Equal(0L, monsters.RaidMaterials);
        }
        finally { MonoBehaviour.SceneObject = null; }
    }

    private static void RaidCounterResumes()
    {
        using var fixture = new Fixture();
        Equal(3L, fixture.Manager.ApplyRaidVictoryBonus(3L));
        fixture.Restore((DeliveryBonus.RaidMedal, Target));
        for (int i = 0; i < 19; i++)
            Equal(3L, fixture.Manager.ApplyRaidVictoryBonus(3L));
        var snapshot = new GameSaveData();
        fixture.Manager.Capture(snapshot);
        Equal(19, snapshot.deliveryRaidWins);
        fixture.Manager.Restore(new GameSaveData());
        fixture.Manager.Restore(snapshot);
        Equal(13L, fixture.Manager.ApplyRaidVictoryBonus(3L));
        Equal(3L, fixture.Manager.ApplyRaidVictoryBonus(3L));
    }

    private static void OfflinePreviewMatchesClaim()
    {
        using var fixture = new Fixture();
        fixture.Restore((DeliveryBonus.OfflineGold, Target),
            (DeliveryBonus.OfflineMaterial, Target), (DeliveryBonus.OfflineExperience, Target));
        var offline = new OfflineRewardManager();
        var game = new GameManager();
        offline.Attach(game);
        offline.Attach(fixture.Save);
        offline.Attach(fixture.Player);
        offline.Attach(fixture.Inventory);
        var pending = new OfflineRewardReport { elapsedSeconds = 60d };
        OfflineRewardRules.AddGain(pending.gains, OfflineGainKind.Gold, null, 10_000L);
        OfflineRewardRules.AddGain(pending.gains, OfflineGainKind.Material, "fang", 60L);
        OfflineRewardRules.AddGain(pending.gains, OfflineGainKind.Material, "hide", 25L);
        OfflineRewardRules.AddGain(pending.gains, OfflineGainKind.Experience, null, 500L);
        offline.RestoreProgress(null, null, DateTime.UtcNow.AddMinutes(1).ToString("o"), unclaimed: pending);
        offline.InitializeAfterLoad();

        OfflineRewardReport firstPreview = offline.GetClaimPreview();
        OfflineRewardReport secondPreview = offline.GetClaimPreview();
        Equal("11000,160,125,550", string.Join(",", firstPreview.gains.Select(gain => gain.amount)));
        Equal("11000,160,125,550", string.Join(",", secondPreview.gains.Select(gain => gain.amount)));
        Equal("10000,60,25,500", string.Join(",", offline.ClaimableReward.gains.Select(gain => gain.amount)));
        True(!offline.TryClaimReward(firstPreview, false, out _));
        True(offline.TryClaimReward(offline.ClaimableReward, true, out OfflineRewardReport receipt));
        Equal("22000,320,250,1100", string.Join(",", receipt.gains.Select(gain => gain.amount)));
        Equal(22_000L, game.Gold);
        Equal(320L, fixture.Inventory.GetAmount("fang"));
        Equal(250L, fixture.Inventory.GetAmount("hide"));
        Equal(1_100L, fixture.Player.Experience);
        True(offline.GetClaimPreview() == null);
        True(!offline.TryClaimReward(pending, false, out _));
    }

    private static OfflineRecordProfile OfflineSample()
    {
        var profile = new OfflineRecordProfile { mapId = "MAP_001", recordDurationSeconds = 180f };
        OfflineRewardRules.AddGain(profile.gains, OfflineGainKind.Gold, null, 360L);
        OfflineRewardRules.AddGain(profile.gains, OfflineGainKind.Material, "fang", 360L);
        OfflineRewardRules.AddGain(profile.gains, OfflineGainKind.Experience, null, 360L);
        return profile;
    }

    private static OfflineRewardManager OfflineManager(Fixture fixture, GameManager game,
        OfflineRecordProfile profile = null, OfflineRewardReport pending = null)
    {
        var offline = new OfflineRewardManager();
        offline.Attach(game);
        offline.Attach(fixture.Save);
        offline.Attach(fixture.Player);
        offline.Attach(fixture.Inventory);
        offline.RestoreProgress(profile, null, DateTime.UtcNow.AddMinutes(1).ToString("o"), unclaimed: pending);
        offline.InitializeAfterLoad();
        return offline;
    }

    private static void OfflineCapAcrossSessions()
    {
        using var fixture = new Fixture();
        var profile = OfflineSample();
        var pending = new OfflineRewardReport { elapsedSeconds = 5.5d * 3600d };
        OfflineRewardRules.AddGain(pending.gains, OfflineGainKind.Gold, null, 19_800L);
        var offline = OfflineManager(fixture, new GameManager(), profile, pending);
        var now = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        void ReturnFromHours(double hours)
        {
            typeof(OfflineRewardManager).GetField("checkpointUtc", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(offline, now.AddHours(-hours));
            typeof(OfflineRewardManager).GetMethod("AccumulateOfflineRewards", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(offline, new object[] { now });
        }
        ReturnFromHours(9d);
        Equal(21_600d, offline.PendingReward.elapsedSeconds);
        Equal(21_600L, offline.PendingReward.gains.First(gain => gain.kind == OfflineGainKind.Gold).amount);
        ReturnFromHours(1d);
        Equal(21_600d, offline.PendingReward.elapsedSeconds);
        Equal(21_600L, offline.PendingReward.gains.First(gain => gain.kind == OfflineGainKind.Gold).amount);
        pending.elapsedSeconds = 36_000d;
        pending.gains[0].amount = 36_000L;
        offline.RestoreProgress(profile, null, now.ToString("o"), unclaimed: pending);
        offline.InitializeAfterLoad();
        ReturnFromHours(9d);
        Equal(36_000d, offline.PendingReward.elapsedSeconds);
        Equal(36_000L, offline.PendingReward.gains[0].amount);
    }

    private static void OfflineMinimumAway()
    {
        const double cap = OfflineRewardRules.MaxUnclaimedSeconds;
        Equal(0d, OfflineRewardRules.EligibleAwaySeconds(0d, 0d));
        Equal(0d, OfflineRewardRules.EligibleAwaySeconds(59.999d, 0d));
        Equal(60d, OfflineRewardRules.EligibleAwaySeconds(60d, 0d));
        Equal(61d, OfflineRewardRules.EligibleAwaySeconds(61d, 0d));
        Equal(0d, OfflineRewardRules.EligibleAwaySeconds(59d, cap - 15d));
        Equal(15d, OfflineRewardRules.EligibleAwaySeconds(60d, cap - 15d));
        Equal(0d, OfflineRewardRules.EligibleAwaySeconds(60d, cap));
        Equal(0d, OfflineRewardRules.EligibleAwaySeconds(-60d, 0d));
        Equal(0d, OfflineRewardRules.EligibleAwaySeconds(double.NaN, 0d));
        Equal(60d, OfflineRewardRules.ReminderDelay(cap - 15d));
        Equal(61d, OfflineRewardRules.ReminderDelay(cap - 61d));
        Equal(0d, OfflineRewardRules.ReminderDelay(cap));

        using var fixture = new Fixture();
        var offline = OfflineManager(fixture, new GameManager(), OfflineSample());
        var now = new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);
        void ReturnFromSeconds(double seconds)
        {
            typeof(OfflineRewardManager).GetField("checkpointUtc", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(offline, now.AddSeconds(-seconds));
            typeof(OfflineRewardManager).GetMethod("AccumulateOfflineRewards", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(offline, new object[] { now });
        }
        ReturnFromSeconds(59d);
        True(offline.PendingReward == null);
        ReturnFromSeconds(60d);
        Equal(60d, offline.PendingReward.elapsedSeconds);
        Equal(60L, offline.PendingReward.gains.First(gain => gain.kind == OfflineGainKind.Gold).amount);
        ReturnFromSeconds(59d);
        Equal(60d, offline.PendingReward.elapsedSeconds);
        Equal(60L, offline.PendingReward.gains.First(gain => gain.kind == OfflineGainKind.Gold).amount);
        ReturnFromSeconds(61d);
        Equal(121d, offline.PendingReward.elapsedSeconds);
    }

    private static void OfflineReminderLifecycle()
    {
        using var fixture = new Fixture();
        var pending = new OfflineRewardReport { elapsedSeconds = 5d * 3600d };
        OfflineRewardRules.AddGain(pending.gains, OfflineGainKind.Gold, null, 1L);
        var offline = OfflineManager(fixture, new GameManager(), OfflineSample(), pending);
        OfflineRewardNotification.Reset();

        // Focus-only lifecycle path schedules. Actual pause refreshes the ID.
        offline.SetApplicationFocused(false);
        Equal(1, OfflineRewardNotification.ScheduleCount);
        Equal(3600d, OfflineRewardNotification.Seconds);
        offline.SetApplicationPaused(true);
        Equal(2, OfflineRewardNotification.ScheduleCount);
        offline.SetApplicationPaused(true);
        Equal(2, OfflineRewardNotification.ScheduleCount);
        offline.PrepareForQuit();
        Equal(2, OfflineRewardNotification.ScheduleCount);
        offline.SetApplicationFocused(true);
        Equal(0, OfflineRewardNotification.CancelCount);
        offline.SetApplicationPaused(false);
        Equal(1, OfflineRewardNotification.CancelCount);

        // Pause-only path also works, and failed first reservation retries at quit.
        OfflineRewardNotification.Reset();
        OfflineRewardNotification.Allowed = false;
        offline.SetApplicationPaused(true);
        Equal(1, OfflineRewardNotification.ScheduleCount);
        OfflineRewardNotification.Allowed = true;
        offline.PrepareForQuit();
        Equal(2, OfflineRewardNotification.ScheduleCount);
        offline.PrepareForQuit();
        Equal(2, OfflineRewardNotification.ScheduleCount);
        offline.SetApplicationPaused(false);
        Equal(1, OfflineRewardNotification.CancelCount);
        OfflineRewardNotification.Reset();
        offline.PrepareForQuit();
        Equal(1, OfflineRewardNotification.ScheduleCount);

        // No false reminders when already full, without a record, or during ads.
        pending.elapsedSeconds = OfflineRewardRules.MaxUnclaimedSeconds;
        var full = OfflineManager(fixture, new GameManager(), OfflineSample(), pending);
        OfflineRewardNotification.Reset();
        full.SetApplicationPaused(true);
        full.PrepareForQuit();
        Equal(0, OfflineRewardNotification.ScheduleCount);
        var noRecord = OfflineManager(fixture, new GameManager());
        OfflineRewardNotification.Reset();
        noRecord.SetApplicationFocused(false);
        Equal(0, OfflineRewardNotification.ScheduleCount);
        var ad = OfflineManager(fixture, new GameManager(), OfflineSample());
        OfflineRewardNotification.Reset();
        RewardedAdManager.Instance = new RewardedAdManager { IsShowing = true };
        try
        {
            ad.SetApplicationFocused(false);
            ad.SetApplicationPaused(true);
            Equal(0, OfflineRewardNotification.ScheduleCount);
        }
        finally { RewardedAdManager.Instance = null; }
        OfflineRewardNotification.Reset();
    }

    private static void OfflineChestAtomic()
    {
        using var fixture = new Fixture();
        var game = new GameManager();
        var pending = new OfflineRewardReport { elapsedSeconds = 21_600d };
        OfflineRewardRules.AddGain(pending.gains, OfflineGainKind.Gold, null, 21_600L);
        var offline = OfflineManager(fixture, game, OfflineSample(), pending);
        game.AddGold(11L);
        fixture.Inventory.AddMaterial("fang", 27L);
        fixture.Player.AddExperience(81L);
        bool applied = false;
        Action apply = () => applied = true;
        Action rollback = () => applied = false;
        bool saveSucceeds = false;
        fixture.Save.Persist = () =>
        {
            True(applied);
            Equal(1_811L, game.Gold);
            Equal(1_827L, fixture.Inventory.GetAmount("fang"));
            Equal(1_881L, fixture.Player.Experience);
            Equal(21_600L, offline.PendingReward.gains[0].amount);
            return saveSucceeds;
        };
        True(!offline.TryClaimChestReward(apply, rollback, out _));
        True(!applied);
        Equal(11L, game.Gold);
        Equal(27L, fixture.Inventory.GetAmount("fang"));
        Equal(81L, fixture.Player.Experience);
        saveSucceeds = true;
        True(offline.TryClaimChestReward(apply, rollback, out _));
        True(applied);
        Equal(1_811L, game.Gold);
        Equal(1_827L, fixture.Inventory.GetAmount("fang"));
        Equal(1_881L, fixture.Player.Experience);
        Equal(21_600L, offline.PendingReward.gains[0].amount);
    }

    private static void LongOverflow()
    {
        Equal(long.MaxValue, RegionDeliveryRules.RoundPercent(long.MaxValue, 0.5m));
        Equal(long.MaxValue, RegionDeliveryRules.AddToPositive(long.MaxValue - 1, 3));
        Equal(49_750L, RegionDeliveryRules.Discount(50_000, 0.5m));
        Equal(50_000L, RegionDeliveryRules.RoundPercent(50_000, 0m));
        Equal(1L, RegionDeliveryRules.Discount(1, 0.5m));
    }

    private static MapSO BuildMap(int region, params string[] ids)
    {
        var map = new MapSO { mapId = RegionDeliveryRules.MapId(region), displayName = "Test field" };
        foreach (string id in ids)
            map.monsters.Add(new MonsterSO { uniqueMaterial = new MaterialSO { materialId = id } });
        map.bossMonster = map.monsters.Last();
        return map;
    }

    private static Dictionary<string, long> Amounts(params (string id, long amount)[] values) =>
        values.ToDictionary(value => value.id, value => value.amount, StringComparer.Ordinal);

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, received {actual}.");
    }

    private static void True(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new InvalidOperationException($"Check failed at line {line}.");
    }

    private sealed class Fixture : IDisposable
    {
        public readonly RegionDeliveryManager Manager = new RegionDeliveryManager();
        public readonly EquipmentManager Equipment = new EquipmentManager();
        public readonly MaterialInventoryManager Inventory = new MaterialInventoryManager();
        public readonly SaveManager Save = new SaveManager();
        public readonly PlayerManager Player = new PlayerManager();
        public readonly PartyFieldSpawner Party = new PartyFieldSpawner();
        public int Saves { get; private set; }
        public bool SaveSucceeds = true;
        private string saved;

        public Fixture()
        {
            Manager.Attach(Save);
            Manager.Attach(Inventory);
            Manager.Attach(Equipment);
            Manager.Attach(Player);
            Manager.Attach(Party);
            Manager.InvokeLifecycle("Awake");
            MapSO first = BuildMap(1, "fang", "hide");
            first.normalMonsters.Add(first.monsters[0]);
            first.dungeonMaterial = new MaterialSO { materialId = "dungeon" };
            catalog.SetData(new List<MapSO> { first, BuildMap(2, "different") });
            Save.Persist = () =>
            {
                Saves++;
                if (!SaveSucceeds) return false;
                var snapshot = new GameSaveData { materials = Inventory.Records.ToList() };
                Manager.Capture(snapshot);
                saved = JsonSerializer.Serialize(snapshot, JsonOptions);
                return true;
            };
        }

        public void Stock(params (string id, long amount)[] items) =>
            Inventory.RestoreMaterials(items.Select(item =>
                new MaterialInventoryRecord { materialId = item.id, amount = item.amount }).ToList());

        public GameSaveData GetSaved() => JsonSerializer.Deserialize<GameSaveData>(saved, JsonOptions);

        public void Restore(params (DeliveryBonus bonus, long delivered)[] entries) =>
            Manager.Restore(new GameSaveData
            {
                regionDeliveries = entries.Select(entry =>
                    new RegionDeliveryRecord { region = (int)entry.bonus, delivered = entry.delivered }).ToList()
            });

        public void Dispose() => Manager.InvokeLifecycle("OnDestroy");
    }
}
