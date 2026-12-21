using System;
using System.Collections.Generic;
using UnityEngine;
using MixMaster.Combat;
using MixMaster.Core;
using MixMaster.Monsters;

namespace UnityEngine
{
    public sealed class DisallowMultipleComponentAttribute : Attribute { }
    public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string _) { } }
    public sealed class MinAttribute : Attribute { public MinAttribute(float _) { } }
    public sealed class SerializeFieldAttribute : Attribute { }
    public static class Mathf
    {
        public static int Clamp(int n, int low, int high) => Math.Clamp(n, low, high);
        public static int Min(int a, int b) => Math.Min(a, b);
        public static int Max(int a, int b) => Math.Max(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
    }

    public readonly record struct Vector2Int(int x, int y)
    {
        public static Vector2Int up => new(0, 1);
        public static Vector2Int right => new(1, 0);
        public static Vector2Int down => new(0, -1);
        public static Vector2Int left => new(-1, 0);
        public static Vector2Int zero => new(0, 0);
        public static Vector2Int operator +(Vector2Int a, Vector2Int b) => new(a.x + b.x, a.y + b.y);
        public static Vector2Int operator *(Vector2Int a, int b) => new(a.x * b, a.y * b);
    }
    public readonly record struct Vector3(float x, float y, float z)
    {
        public static Vector3 operator *(Vector3 a, float b) => new(a.x * b, a.y * b, a.z * b);
    }
    public struct Quaternion { public static Quaternion identity => default; }
    public sealed class Transform
    {
        public Vector3 position;
        public Vector3 localScale = new(1, 1, 1);
        public void SetParent(Transform parent, bool preserveWorld) { }
    }
    public sealed class GameObject
    {
        private readonly Dictionary<Type, object> components = new();
        public readonly Transform transform = new();
        public string name;
        public T GetComponent<T>() where T : class =>
            components.TryGetValue(typeof(T), out object value) ? (T)value : null;
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var result = new T { gameObject = this };
            components.Add(typeof(T), result);
            return result;
        }
    }
    public class MonoBehaviour
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public T GetComponent<T>() where T : class => gameObject.GetComponent<T>();
        protected static T FindFirstObjectByType<T>() where T : class => null;
        public static readonly List<GameObject> Spawned = new();
        protected static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            var enemy = new GameObject();
            enemy.transform.position = position;
            if (prefab.GetComponent<EnemyHealth>() != null) enemy.AddComponent<EnemyHealth>();
            if (prefab.GetComponent<EnemyCombatAI>() != null) enemy.AddComponent<EnemyCombatAI>();
            if (prefab.GetComponent<EnemyWanderAI>() != null) enemy.AddComponent<EnemyWanderAI>();
            Spawned.Add(enemy);
            return enemy;
        }
        protected static void Destroy(GameObject enemy) => Spawned.Remove(enemy);
    }
    public static class Debug
    {
        public static void Log(string s, object context) { }
        public static void LogWarning(string s, object context) { }
        public static void LogError(string s, object context) => throw new Exception(s);
    }
}

namespace MixMaster.Core
{
    public enum DungeonEnemyRole { Normal, Danger, MidBoss, FinalBoss }
    public enum DungeonUpgradeType { NormalEnemyCount }
    public sealed class DungeonGenerationSettings
    {
        public int roomCount = 8, branchCount = 2, sideBossCount = 1, seed = 1;
        public bool forceLinearPath, includeDangerRoute;
    }
    public sealed class MapSO
    {
        public string mapId = "TEST";
        public int normalMonsterLevel = 100;
        public List<MonsterSO> normalMonsters = new();
        public List<MonsterSO> monsters = new();
        public MonsterSO bossMonster;
    }
    public sealed class DungeonManager : MonoBehaviour
    {
        public DungeonGenerationSettings CurrentSettings = new();
        public bool IsDungeonActive;
        public int MidDefeats, FinalDefeats;
        public event Action DungeonEnded;
        public int NormalEnemyCountLevel;
        public int GetAppliedDungeonUpgradeLevel(DungeonUpgradeType type) =>
            type == DungeonUpgradeType.NormalEnemyCount ? NormalEnemyCountLevel : 0;
        public void RegisterSideBossDefeated() => MidDefeats++;
        public void NotifyFinalBossDefeated(Vector3 _) => FinalDefeats++;
        public void End()
        {
            IsDungeonActive = false;
            DungeonEnded?.Invoke();
        }
    }
    public static class LongMath
    {
        public static long SaturatingMultiply(long a, long b) => Math.Min(long.MaxValue, a * b);
    }
}

namespace MixMaster.Monsters
{
    public sealed class MonsterSO
    {
        public string monsterId;
        public GameObject enemyPrefab;
    }
    public sealed class MonsterRuntimeSetup : MonoBehaviour
    {
        public MonsterSO Definition { get; private set; }
        public void Initialize(MonsterSO definition, int level) => Definition = definition;
    }
}

namespace MixMaster.Combat
{
    public sealed class EnemyHealth : MonoBehaviour
    {
        public DungeonEnemyRole DungeonRole;
        public bool IsBoss;
        public long MaxHp = 100, MaxMp = 20, Defense = 5, MagicDefense = 3;
        public event Action<EnemyHealth> Died;
        public void RefreshOriginalScale() { }
        public void SetStats(long hp, long mp, long defense, long magicDefense, bool reset) => MaxHp = hp;
        public void Defeat() => Died?.Invoke(this);
    }
    public sealed class EnemyWanderAI : MonoBehaviour { public void SetHome(Vector3 p) { } }
    public sealed class EnemyCombatAI : MonoBehaviour { public bool IgnoreMonsterLure; }
}

namespace MixMaster.World
{
    public sealed class DungeonMapGenerator : MonoBehaviour
    {
        public event Action<DungeonLayout> DungeonMapReady;
        public event Action<DungeonRoom> RoomEntered;
        public DungeonLayout CurrentLayout;
        public int RoomSize = 10;
        public MapSO SourceMap;
        public Transform RuntimeRoot => transform;
        public readonly Dictionary<DungeonRoom, bool> TintedBossRooms = new();

        public Vector3 GetRoomCellWorldPosition(DungeonRoom room, Vector2Int cell) =>
            new(room.CenterCell.x + cell.x, room.CenterCell.y + cell.y, 0);

        public void TintBossRoom(DungeonRoom room, bool final) => TintedBossRooms.Add(room, final);
        public void Ready(DungeonLayout layout)
        {
            TintedBossRooms.Clear();
            CurrentLayout = layout;
            DungeonMapReady?.Invoke(layout);
        }
        public void EnterCell(Vector2Int cell)
        {
            DungeonRoom room = CurrentLayout.RoomAtCell(cell, RoomSize);
            if (room != null) RoomEntered?.Invoke(room);
        }
    }
}
