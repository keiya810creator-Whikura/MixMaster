using System;
using MixMaster.Combat;
using MixMaster.Core;
using MixMaster.Player;
using UnityEngine;

internal static class MapArrivalTargetingChecks
{
    private static int passed;

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        passed++;
    }

    private static void Main()
    {
        var player = new PlayerController();
        var enemy = new Component();
        var raidEnemy = new Component();
        var foreignLure = new PlayerController();
        player.gameObject.scene = enemy.gameObject.scene = 1;
        raidEnemy.gameObject.scene = foreignLure.gameObject.scene = 2;
        Time.timeAsDouble = 100d;
        Check(!MapArrivalTargeting.BlocksHostileTargeting(enemy), "No protection before arrival");
        MapArrivalTargeting.Begin(player);
        Check(MapArrivalTargeting.BlocksHostileTargeting(enemy), "Protected immediately");
        Check(!MapArrivalTargeting.BlocksHostileTargeting(raidEnemy), "Local raid scene unaffected");
        Check(!MapArrivalTargeting.BlocksHostileTargeting(null), "Missing observer unaffected");
        Time.timeAsDouble = 102.999d;
        Check(MapArrivalTargeting.BlocksHostileTargeting(enemy), "Protected just before expiry");
        Time.timeAsDouble = 103d;
        Check(!MapArrivalTargeting.BlocksHostileTargeting(enemy), "Expires at three seconds");

        ConsumableManager.Instance = new ConsumableManager { LureTarget = player };
        MapArrivalTargeting.Begin(player);
        Check(!MapArrivalTargeting.BlocksHostileTargeting(enemy), "Active bell bypasses the grace on arrival");
        Time.timeAsDouble = 104d;
        ConsumableManager.Instance.LureTarget = null;
        Check(MapArrivalTargeting.BlocksHostileTargeting(enemy), "Bell expiry returns to remaining grace");
        ConsumableManager.Instance.LureTarget = player;
        Check(!MapArrivalTargeting.BlocksHostileTargeting(enemy), "Starting bell mid-grace bypasses immediately");
        ConsumableManager.Instance.LureTarget = foreignLure;
        Check(MapArrivalTargeting.BlocksHostileTargeting(enemy), "Other-scene bell does not bypass");
        Time.timeAsDouble = 106d;
        Check(!MapArrivalTargeting.BlocksHostileTargeting(enemy), "Bell toggling does not extend grace");
        Time.timeAsDouble = 106.1d;
        MapArrivalTargeting.Begin(null);
        Check(!MapArrivalTargeting.BlocksHostileTargeting(enemy), "Invalid arrival never starts a grace");
        MapArrivalTargeting.Begin(player);
        Time.timeAsDouble = 107d;
        MapArrivalTargeting.Begin(player);
        Time.timeAsDouble = 109.5d;
        Check(MapArrivalTargeting.BlocksHostileTargeting(enemy), "A successful later arrival resets expiry");
        Time.timeAsDouble = 110d;
        Check(!MapArrivalTargeting.BlocksHostileTargeting(enemy), "Reset window still expires exactly");
        Console.WriteLine($"Map arrival targeting checks passed: {passed}");
    }
}
