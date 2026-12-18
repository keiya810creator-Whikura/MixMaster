#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;

namespace MixMaster.Core
{
    internal static class IosTrackingAuthorization
    {
        [DllImport("__Internal")]
        private static extern void MixMaster_BeginTrackingAuthorization();

        [DllImport("__Internal")]
        private static extern int MixMaster_TrackingAuthorizationReady();

        internal static bool IsReady => MixMaster_TrackingAuthorizationReady() != 0;

        // The ad manager calls this after any required UMP form is closed.
        internal static void BeginAuthorization() => MixMaster_BeginTrackingAuthorization();
    }
}
#endif
