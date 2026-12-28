using System;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace MixMaster.Core
{
    // A small number of phase markers. Unity's allocator counters are not
    // the OS process footprint; use the device's Jetsam/crash log for that.
    internal static class RuntimeMemoryDiagnostics
    {
        private static AsyncOperation reclaim;
        private static double lastReclaimAt = -100d;
        private const double ReclaimIntervalSeconds = 15d;
        private const long MiB = 1024L * 1024L;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            Application.lowMemory -= OnLowMemory;
            Application.lowMemory += OnLowMemory;
            reclaim = null;
            lastReclaimAt = -100d;
        }

        public static void Mark(string phase)
        {
#if UNITY_IOS || UNITY_ANDROID || DEVELOPMENT_BUILD || UNITY_EDITOR
            Debug.Log($"[MixMasterMemory] {phase} t={Time.realtimeSinceStartup:F1}s " +
                $"unityAllocated={Profiler.GetTotalAllocatedMemoryLong() / MiB}MiB " +
                $"unityReserved={Profiler.GetTotalReservedMemoryLong() / MiB}MiB " +
                $"managed={GC.GetTotalMemory(false) / MiB}MiB");
#endif
        }

        private static void OnLowMemory()
        {
            Debug.LogWarning("[MixMasterMemory] OS low-memory warning");
            Mark("low-memory");
            // Do not compete with the title's asset loads or interrupt a save restore.
            if (GameManagersBootstrap.IsTitleScene(SceneManager.GetActiveScene()) ||
                GameManager.Instance?.GetComponent<SaveManager>()?.IsInitialized != true ||
                (reclaim != null && !reclaim.isDone) ||
                Time.realtimeSinceStartupAsDouble - lastReclaimAt < ReclaimIntervalSeconds) return;
            lastReclaimAt = Time.realtimeSinceStartupAsDouble;
            // Only assets no longer referenced by live objects; never unload a live catalog.
            reclaim = Resources.UnloadUnusedAssets();
        }
    }
}
