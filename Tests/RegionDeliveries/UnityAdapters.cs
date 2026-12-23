using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public class MonoBehaviour
    {
        private readonly Dictionary<Type, MonoBehaviour> components = new Dictionary<Type, MonoBehaviour>();
        public static MonoBehaviour SceneObject { get; set; }
        public GameObject gameObject { get; } = new GameObject();
        public Transform transform => gameObject.transform;
        public MonoBehaviour Parent { get; set; }
        public void Attach(MonoBehaviour component) => components.Add(component.GetType(), component);
        public T GetComponent<T>() where T : MonoBehaviour =>
            components.TryGetValue(typeof(T), out MonoBehaviour value) ? (T)value : null;

        public T GetComponentInChildren<T>(bool includeInactive) where T : MonoBehaviour => GetComponent<T>();
        public T GetComponentInParent<T>(bool includeInactive) where T : MonoBehaviour => Parent as T;
        public static T FindFirstObjectByType<T>() where T : MonoBehaviour => SceneObject as T;
        public static T FindFirstObjectByType<T>(FindObjectsInactive inactive) where T : MonoBehaviour =>
            FindFirstObjectByType<T>();

        public void InvokeLifecycle(string method) => GetType()
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(this, null);

        public static void Destroy(MonoBehaviour component) => component.InvokeLifecycle("OnDestroy");
        public static void Destroy(GameObject target) => target.SetActive(false);
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation) =>
            throw new NotSupportedException("Enemy instantiation requires Unity.");
    }
    public class ScriptableObject {}
    public class Sprite {}
    public class Collider2D : MonoBehaviour {}
    public enum FindObjectsInactive { Include }
    public class GameObject
    {
        private readonly Dictionary<Type, MonoBehaviour> components = new Dictionary<Type, MonoBehaviour>();
        public SceneManagement.Scene scene;
        public Transform transform { get; } = new Transform();
        public void SetActive(bool active) {}
        public T GetComponent<T>() where T : MonoBehaviour =>
            components.TryGetValue(typeof(T), out var value) ? (T)value : null;
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var component = new T();
            components.Add(typeof(T), component);
            return component;
        }
    }
    public class TextAsset {}
    public class Transform { public Vector3 position; }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 operator +(Vector3 a, Vector3 b) =>
            new Vector3 { x = a.x + b.x, y = a.y + b.y, z = a.z + b.z };
    }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero => default;
        public static Vector2 operator *(Vector2 vector, float scale) =>
            new Vector2 { x = vector.x * scale, y = vector.y * scale };
        public static explicit operator Vector3(Vector2 vector) => new Vector3 { x = vector.x, y = vector.y };
    }
    public struct Quaternion { public static Quaternion identity => default; }
    public static class Random
    {
        public static Vector2 insideUnitCircle => default;
        public static float value { get; set; }
        public static int Range(int min, int max) => min;
    }
    public static class Application { public static bool isPlaying => true; }
    public static class Gizmos { public static void DrawWireSphere(Vector3 center, float radius) {} }
    public sealed class DisallowMultipleComponent : Attribute {}
    public sealed class RequireComponent : Attribute { public RequireComponent(Type first, Type second) {} }
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) {}
    }
    public sealed class SerializeField : Attribute {}
    public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string label) {} }
    public sealed class TextAreaAttribute : Attribute { public TextAreaAttribute(int min, int max) {} }
    public sealed class MinAttribute : Attribute { public MinAttribute(float min) {} }
    public sealed class RangeAttribute : Attribute { public RangeAttribute(float min, float max) {} }
    public sealed class TooltipAttribute : Attribute { public TooltipAttribute(string message) {} }
    public sealed class CreateAssetMenuAttribute : Attribute { public string fileName, menuName; }
    public static class Resources
    {
        public static object Asset;
        public static T Load<T>(string path) where T : class => Asset as T;
    }
    public static class Time
    {
        public static double realtimeSinceStartupAsDouble;
        public static float time => 0f;
        public static float unscaledTime => time;
    }
    public static class Debug
    {
        public static void LogWarning(string message, MonoBehaviour context) => Console.Error.WriteLine(message);
        public static void LogException(Exception exception, MonoBehaviour context) =>
            Console.Error.WriteLine(exception.Message);
    }
    public static class Mathf
    {
        public static int Max(int a, int b) => Math.Max(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max);
        public static float Clamp(float value, float min, float max) => Math.Clamp(value, min, max);
        public static float Clamp01(float value) => Clamp(value, 0f, 1f);
        public static float Lerp(float a, float b, float fraction) => a + (b - a) * Clamp01(fraction);
    }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public string name;
        public override bool Equals(object obj) => obj is Scene scene && scene.name == name;
        public override int GetHashCode() => name?.GetHashCode() ?? 0;
        public static bool operator ==(Scene left, Scene right) => left.Equals(right);
        public static bool operator !=(Scene left, Scene right) => !left.Equals(right);
    }
    public static class SceneManager
    {
        public static Scene GetActiveScene() => default;
        public static void MoveGameObjectToScene(GameObject target, Scene scene) => target.scene = scene;
    }
}
namespace UnityEngine.Serialization
{
    public sealed class FormerlySerializedAsAttribute : Attribute
    {
        public FormerlySerializedAsAttribute(string oldName) {}
    }
}

namespace MixMaster.Core
{
    using UnityEngine;

    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; set; }
        public GameMode CurrentMode { get; set; }
        public long Gold { get; private set; }
        public event Action<long> GoldChanged;
        public void RestoreGold(long value)
        {
            Gold = value;
            GoldChanged?.Invoke(Gold);
        }
        public void AddGold(long amount)
        {
            Gold = LongMath.SaturatingAdd(Gold, amount);
            GoldChanged?.Invoke(Gold);
        }
    }
    public sealed class SaveManager : MonoBehaviour
    {
        public bool IsInitialized = true;
        public Func<bool> Persist;
        public bool SaveGame() => Persist();
    }
    public sealed class PlayerManager : MonoBehaviour
    {
        public int RefreshCount { get; private set; }
        public int Level { get; set; } = 1;
        public long Experience { get; private set; }
        public CharacterStats BaseStats = new CharacterStats();
        public long CurrentHp = 1, CurrentMp = 0;
        public int SkillPoints, SpentSkillPoints, ReincarnationCount;
        public string ReincarnationBookId = "human";
        public bool AutoAttackEnabled = true;
        public void RestoreReincarnationProgress(string book, int available, int spent, int count) =>
            (ReincarnationBookId, SkillPoints, SpentSkillPoints, ReincarnationCount) = (book, available, spent, count);
        public void RestorePlayerState(CharacterStats stats, long hp, long mp, int level, long experience, bool autoAttack) =>
            (BaseStats, CurrentHp, CurrentMp, Level, Experience, AutoAttackEnabled) = (stats, hp, mp, level, experience, autoAttack);
        public event Action<long> ExperienceGained;
        public void RecalculateEquipmentStats() => RefreshCount++;
        public void AddExperience(long amount)
        {
            Experience = LongMath.SaturatingAdd(Experience, amount);
            ExperienceGained?.Invoke(amount);
        }
    }
    public sealed class TestModeManager : MonoBehaviour
    {
        public bool IsTestMode;
        public double OfflineRewardSeconds;
    }
    internal static class OfflineRewardNotification
    {
        internal static bool Allowed = true;
        internal static int ScheduleCount;
        internal static int CancelCount;
        internal static double Seconds;
        internal static bool Schedule(double seconds)
        {
            ScheduleCount++;
            Seconds = seconds;
            return Allowed;
        }
        internal static void Cancel() => CancelCount++;
        internal static void Reset()
        {
            Allowed = true;
            ScheduleCount = CancelCount = 0;
            Seconds = 0;
        }
    }
    public sealed class RewardedAdManager
    {
        public static RewardedAdManager Instance { get; set; }
        public bool IsShowing;
    }
    public sealed class AltarManager : MonoBehaviour
    {
        public event Action<AltarProgressRecord> AltarProgressChanged { add {} remove {} }
        public AltarProgressRecord GetOrCreateMonster(string mapId, string monsterId) =>
            throw new NotSupportedException("Altar persistence is not part of the spawner test.");
    }
    public sealed class MapManager : MonoBehaviour { public string CurrentMapId; }
    public enum SkillPassiveType { RespawnSpeed, FarmExperience }
    public sealed class SkillProgressionManager : MonoBehaviour
    {
        public static SkillProgressionManager Instance { get; set; }
        public static double PartyBonus(SkillPassiveType type) => 0d;
        public List<string> InheritanceCandidates(string a, string b) => null;
        public void Inherit(OwnedMonsterRecord child, List<string> skills) {}
        public void AssignInnateSkillCandidates(OwnedMonsterRecord monster) {}
        public static List<string> CopyInheritedSkills(IReadOnlyList<string> source) =>
            source == null ? new List<string>() : new List<string>(source);
    }
    public static class BreedingManager
    {
        public const int MinimumParentLevel = 20;
        public const int FirstRaidBossId = 30_000;
        public const int FirstRaidBabyId = 30_010;
        public static bool IsRaidBoss(string id) => id.StartsWith("MON_3000", StringComparison.Ordinal);
        public static bool HasRaidLineage(OwnedMonsterRecord a, OwnedMonsterRecord b, out string bossId)
        {
            bossId = null;
            return false;
        }
    }
    public sealed class EncyclopediaManager
    {
        public static EncyclopediaManager Instance { get; set; }
        public float TitleRateBonus { get; set; }
    }
    public static class GameJournalManager
    {
        public static JournalMonster Snapshot(OwnedMonsterRecord monster, MonsterCatalogSO catalog) => new JournalMonster();
    }
    public sealed class SkillSO : ScriptableObject {}
    public sealed class EquipmentSO : ScriptableObject { public string equipmentId; }
    public sealed class EquipmentManager : MonoBehaviour
    {
        public const int MinEquipmentLevel = 1;
        public const int MaxEquipmentLevel = 100;
        public const int MaxEnhancedEquipmentLevel = MaxEquipmentLevel + EquipmentEnhancement.MaxEnhancements;
        public readonly List<EquipmentRecord> Inventory = new List<EquipmentRecord>();
        public string WornId;
        public EquipmentRecord FindEquipment(string id) => Inventory.Find(item => item.uniqueId == id);
        internal bool CanDeliverEquipment(EquipmentRecord item) =>
            item != null && !item.isLocked && !item.isFavorite && item.uniqueId != WornId &&
            EquipmentEnhancement.Level(item) >= MaxEnhancedEquipmentLevel;
        internal bool TryTransferEquipmentDelivery(EquipmentRecord item, EquipmentRecord previous, Func<bool> save) =>
            CanDeliverEquipment(item) && EquipmentDeliveryRules.TryTransfer(Inventory, item, previous, save);
        public void UnequipAllFromMonster(OwnedMonsterRecord monster) {}
    }
    public struct EquipmentDropOption {}
    public enum BreedingRecipeKind { Unspecified }
    public sealed class DisplaySettingsData {}
    public sealed class SkillSaveData {}
    public sealed class ConsumableSaveData {}
    public sealed class PurchaseSaveData {}
    public sealed class PartyPresetActor
    {
        public string ownerId;
        public MonsterCombatBehavior combatBehavior;
    }
    public sealed class PartyPresetRecord
    {
        public List<PartyPresetActor> members = new List<PartyPresetActor>();
        public PartyCombatOrder combatOrder;
    }
    public sealed class ReincarnationBookRecord {}
    public static class ReincarnationRules
    {
        public static CharacterStats CopyStats(CharacterStats stats) => new CharacterStats();
        public const string HumanBookId = "human";
        public static int TotalSkillPoints(params int[] points)
        {
            long total = 0L;
            foreach (int point in points) total += Math.Max(0, point);
            return (int)Math.Min(int.MaxValue, total);
        }
    }
    internal enum SoundCue { Material, RareReward, LevelUp }
    internal static class GameAudio { internal static void Play(SoundCue cue) {} }
}

namespace MixMaster.Monsters
{
    using MixMaster.Core;
    using UnityEngine;

    public sealed class MonsterRuntimeSetup : MonoBehaviour
    {
        public MonsterSO Definition { get; private set; }
        public int Level { get; private set; }
        public void Initialize(MonsterSO definition, int level)
        {
            Definition = definition;
            Level = level;
        }
        internal static int RollNonDungeonLevel(int level) => level;
        internal void InitializeFieldGiant(MonsterSO definition, int ordinaryLevel) =>
            Initialize(definition, GiantFieldRules.Level(ordinaryLevel));
    }
    public sealed class EnemyWanderAI : MonoBehaviour { public void SetHome(Vector3 home) {} }

    public sealed class PartyFieldSpawner : UnityEngine.MonoBehaviour
    {
        public int RefreshCount { get; private set; }
        public void HandleEquipmentChanged() => RefreshCount++;
        public PartyMemberCombat GetActiveMember(string id) => null;
    }

    public sealed class PartyMemberCombat { public long CurrentHp { get; set; } }
}

namespace MixMaster.Combat
{
    public sealed class EnemyHealth : UnityEngine.MonoBehaviour
    {
        public bool IsAlive => true;
        public static System.Collections.Generic.IReadOnlyList<EnemyHealth> ActiveEnemies { get; } =
            System.Array.Empty<EnemyHealth>();
        internal bool IsFieldGiant { get; set; }
        internal bool IsBoss { get; set; }
        public event Action<EnemyHealth> Died { add {} remove {} }
    }
}

namespace MixMaster.World
{
    public enum MapBuildingType { RaidReception }
    public sealed class MapBuildingAccess : UnityEngine.MonoBehaviour
    {
        public void Configure(MapBuildingType type) {}
    }

    public sealed class TilemapMapRoot : UnityEngine.MonoBehaviour
    {
        public MixMaster.Core.MapSO MapDefinition { get; set; }
    }
}
