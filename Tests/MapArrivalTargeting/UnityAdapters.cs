namespace UnityEngine
{
    public class GameObject { public int scene; }
    public class Component { public readonly GameObject gameObject = new GameObject(); }
    public static class Time { public static double timeAsDouble; }

    internal enum RuntimeInitializeLoadType { SubsystemRegistration }

    [System.AttributeUsage(System.AttributeTargets.Method)]
    internal sealed class RuntimeInitializeOnLoadMethod : System.Attribute
    {
        public RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType value) { }
    }
}

namespace MixMaster.Player
{
    public sealed class PlayerController : UnityEngine.Component { }
}

namespace MixMaster.Core
{
    public sealed class ConsumableManager
    {
        public static ConsumableManager Instance;
        public UnityEngine.Component LureTarget;
    }
}
