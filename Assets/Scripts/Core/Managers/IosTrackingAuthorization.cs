#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
using UnityEngine;

namespace MixMaster.Core
{
    internal static class IosTrackingAuthorization
    {
        [DllImport("__Internal")]
        private static extern void MixMaster_BeginTrackingAuthorization();

        [DllImport("__Internal")]
        private static extern int MixMaster_TrackingAuthorizationReady();

        internal static bool IsReady => MixMaster_TrackingAuthorizationReady() != 0;

        // The title scene can be displayed before any of the gameplay managers exist.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BeginAuthorization() => MixMaster_BeginTrackingAuthorization();
    }
}
#endif
