using System;
using System.Linq;
using System.Reflection;
using MixMaster.Combat;
using MixMaster.Core;
using MixMaster.Monsters;
using MixMaster.World;
using UnityEngine;

static class DungeonRoomSpawningChecks
{
    static int passed;
    static void Assert(bool pass, string what)
    {
        if (!pass) throw new Exception(what);
        passed++;
    }

    static void Main()
    {
        var settings = new DungeonGenerationSettings
            { seed = 82, roomCount = 8, branchCount = 2, sideBossCount = 1, includeDangerRoute = true };
        foreach (int side in new[] { 6, 7, 10, 11, 23, 24 })
            foreach (bool linear in new[] { false, true })
            {
                settings.forceLinearPath = linear;
                var layout = DungeonLayoutBuilder.Generate(settings, side, 6, 3);
                Assert(layout.DangerRoom != null && layout.DangerRoom != layout.BossRoom,
                    "Danger and final rooms remain separate in either layout");
                foreach (DungeonRoom room in layout.Rooms)
                {
                    int half = side / 2;
                    for (int y = -half; y < side - half; y++)
                        for (int x = -half; x < side - half; x++)
                        {
                            var cell = room.CenterCell + new Vector2Int(x, y);
                            Assert(layout.FloorCells.Contains(cell) && layout.RoomAtCell(cell, side) == room,
                                "Every painted room tile, including odd and negative bounds, triggers its own room");
                        }
                }
                Assert(layout.FloorCells.Any(cell => layout.RoomAtCell(cell, side) == null),
                    "Connected corridor tiles outside rooms do not trigger entry");
            }

        settings.forceLinearPath = false;
        var manager = new GameObject();
        var dungeon = manager.AddComponent<DungeonManager>();
        dungeon.CurrentSettings = settings;
        dungeon.IsDungeonActive = true;
        var generator = manager.AddComponent<DungeonMapGenerator>();
        var spawner = manager.AddComponent<DungeonEnemySpawner>();
        var prefab = new GameObject();
        prefab.AddComponent<EnemyHealth>();
        prefab.AddComponent<EnemyCombatAI>();
        var normalMonster = new MonsterSO { monsterId = "normal", enemyPrefab = prefab };
        var bossMonster = new MonsterSO { monsterId = "boss", enemyPrefab = prefab };
        generator.SourceMap = new MapSO { bossMonster = bossMonster };
        generator.SourceMap.normalMonsters.Add(normalMonster);
        typeof(DungeonEnemySpawner).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(spawner, null);
        var stage = DungeonLayoutBuilder.Generate(settings);
        var dangerStarted = 0;
        var dangerCleared = 0;
        var normalDefeats = 0;
        spawner.DangerRoomSpawned += () => dangerStarted++;
        spawner.DangerRoomCleared += () => dangerCleared++;
        spawner.NormalEnemyDefeated += (_, _) => normalDefeats++;
        generator.Ready(stage);
        Assert(MonoBehaviour.Spawned.Count == 0 && spawner.RemainingEnemies == 0,
            "Planning never instantiates any enemies");
        generator.EnterCell(stage.EntranceRoom.CenterCell);
        generator.EnterCell(stage.FloorCells.First(cell => stage.RoomAtCell(cell, generator.RoomSize) == null));
        Assert(MonoBehaviour.Spawned.Count == 0, "Entrance and corridor stay safe");

        var normal = stage.Rooms.First(r => r != stage.EntranceRoom && r != stage.DangerRoom &&
            !generator.TintedBossRooms.ContainsKey(r));
        generator.EnterCell(normal.CenterCell);
        int initial = MonoBehaviour.Spawned.Count;
        Assert(initial == 5 && MonoBehaviour.Spawned.All(
            o => o.GetComponent<EnemyHealth>().DungeonRole == DungeonEnemyRole.Normal),
            "Entering an unupgraded normal room spawns exactly five normal enemies");
        foreach (var obj in MonoBehaviour.Spawned.ToArray()) obj.GetComponent<EnemyHealth>().Defeat();
        generator.EnterCell(stage.EntranceRoom.CenterCell);
        generator.EnterCell(normal.CenterCell);
        Assert(MonoBehaviour.Spawned.Count == initial && normalDefeats == initial && spawner.RemainingEnemies == 0,
            "Reentering a cleared room does not spawn or award again");

        generator.EnterCell(stage.DangerRoom.CenterCell);
        var danger = MonoBehaviour.Spawned.Skip(initial).Select(o => o.GetComponent<EnemyHealth>()).ToArray();
        Assert(danger.Length == 10 && danger.All(
            h => h.DungeonRole == DungeonEnemyRole.Danger) && dangerStarted == 1,
            "Danger room still spawns double count and emits its event only on entry");
        foreach (var h in danger) h.Defeat();
        generator.EnterCell(stage.DangerRoom.CenterCell);
        Assert(dangerCleared == 1 && dangerStarted == 1 &&
            MonoBehaviour.Spawned.Count == initial + danger.Length, "Danger rewards cannot repeat");

        var mid = generator.TintedBossRooms.Keys.Single(r => r != stage.BossRoom);
        foreach (var (room, role, hp) in new[] {
            (mid, DungeonEnemyRole.MidBoss, 500L), (stage.BossRoom, DungeonEnemyRole.FinalBoss, 1000L) })
        {
            int before = MonoBehaviour.Spawned.Count;
            generator.EnterCell(room.CenterCell);
            var enemy = MonoBehaviour.Spawned.Last();
            var health = enemy.GetComponent<EnemyHealth>();
            Assert(MonoBehaviour.Spawned.Count == before + 1 && health.DungeonRole == role &&
                health.MaxHp == hp && health.IsBoss && enemy.GetComponent<EnemyCombatAI>().IgnoreMonsterLure,
                "Boss must spawn exactly once on entry with the existing role, HP and bell immunity");
            health.Defeat();
        }
        Assert(dungeon.MidDefeats == 1 && dungeon.FinalDefeats == 1 && spawner.FinalBossDefeated,
            "Boss reward and completion callbacks still fire");
        dungeon.End();
        int total = MonoBehaviour.Spawned.Count;
        var unvisited = stage.Rooms.First(r => r != stage.EntranceRoom && r != normal &&
            r != stage.DangerRoom && !generator.TintedBossRooms.ContainsKey(r));
        generator.EnterCell(unvisited.CenterCell);
        Assert(MonoBehaviour.Spawned.Count == total && spawner.RemainingEnemies == 0 && !spawner.FinalBossDefeated,
            "End clears planned and live enemies and resets the defeat flag");
        dungeon.IsDungeonActive = true;
        generator.Ready(stage);
        Assert(MonoBehaviour.Spawned.Count == total, "Retry also starts without spawned enemies");
        generator.EnterCell(normal.CenterCell);
        Assert(MonoBehaviour.Spawned.Count == total + initial, "A fresh run can spawn the same seeded room");
        dungeon.End();
        dungeon.IsDungeonActive = true;
        dungeon.NormalEnemyCountLevel = 10; // +100%
        generator.Ready(stage);
        int boostedStart = MonoBehaviour.Spawned.Count;
        generator.EnterCell(normal.CenterCell);
        Assert(MonoBehaviour.Spawned.Count == boostedStart + 10,
            "The existing +10% per upgrade level now scales a base of five");
        generator.EnterCell(stage.DangerRoom.CenterCell);
        Assert(MonoBehaviour.Spawned.Count == boostedStart + 30,
            "The danger-room multiplier still doubles the upgraded count");
        Console.WriteLine($"Dungeon room spawning checks passed: {passed}");
    }
}
