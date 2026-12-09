using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public class MonoBehaviour
    {
        private readonly Dictionary<Type, MonoBehaviour> components = new Dictionary<Type, MonoBehaviour>();
        public void Attach(MonoBehaviour component) => components.Add(component.GetType(), component);
        public T GetComponent<T>() where T : MonoBehaviour =>
            components.TryGetValue(typeof(T), out MonoBehaviour value) ? (T)value : null;

        public T GetComponentInChildren<T>(bool includeInactive) where T : MonoBehaviour => GetComponent<T>();

        public void InvokeLifecycle(string method) => GetType()
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(this, null);

        public static void Destroy(MonoBehaviour component) => component.InvokeLifecycle("OnDestroy");
    }
    public class ScriptableObject {}
    public class Sprite {}
    public class GameObject {}
    public class TextAsset {}
    public struct Vector3 { public float x, y, z; }
    public sealed class DisallowMultipleComponent : Attribute {}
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
    public static class Time { public static double realtimeSinceStartupAsDouble; }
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
        public event Action<long> ExperienceGained;
        public void RecalculateEquipmentStats() => RefreshCount++;
        public void AddExperience(long amount)
        {
            Experience = LongMath.SaturatingAdd(Experience, amount);
            ExperienceGained?.Invoke(amount);
        }
    }
    public sealed class MonsterManager : MonoBehaviour
    {
        public IReadOnlyList<string> PartyMonsterUniqueIds { get; } = Array.Empty<string>();
        public OwnedMonsterRecord FindOwnedMonster(string id) => null;
        public void AddExperience(string id, long amount) {}
        public long AwardFarmExperience(long amount) => 0L;
    }
    public sealed class TestModeManager : MonoBehaviour
    {
        public bool IsTestMode;
        public double OfflineRewardSeconds;
    }
    public sealed class RewardedAdManager
    {
        public static RewardedAdManager Instance { get; set; }
        public bool IsShowing;
    }
    public static class ExperienceProgression { public const int MaxLevel = 5000; }
    public sealed class SkillSO : ScriptableObject {}
    public sealed class EquipmentSO : ScriptableObject { public string equipmentId; }
    public sealed class TitleSO : ScriptableObject { public StatPercentageModifiers modifiers; }
    public sealed class EquipmentManager
    {
        public const int MinEquipmentLevel = 1;
        public const int MaxEquipmentLevel = 100;
    }
    public struct EquipmentDropOption {}
    public enum BreedingRecipeKind { Unspecified }
    public sealed class DisplaySettingsData {}
    public sealed class SkillSaveData {}
    public sealed class ConsumableSaveData {}
    public sealed class PurchaseSaveData {}
    public sealed class PartyPresetRecord {}
    public sealed class ReincarnationBookRecord {}
    public static class ReincarnationRules { public const string HumanBookId = "human"; }
    internal enum SoundCue { Material }
    internal static class GameAudio { internal static void Play(SoundCue cue) {} }
}

namespace MixMaster.Monsters
{
    public sealed class PartyFieldSpawner : UnityEngine.MonoBehaviour
    {
        public int RefreshCount { get; private set; }
        public void HandleEquipmentChanged() => RefreshCount++;
    }
}
