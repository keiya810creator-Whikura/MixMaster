using System;
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed class TestModeManager : MonoBehaviour
    {
        [SerializeField] private bool testMode;
        [SerializeField, Min(1)] private int offlineRewardMinutes = 60;

        internal bool IsTestMode => isActiveAndEnabled && testMode;
        internal double OfflineRewardSeconds => Math.Max(1, offlineRewardMinutes) * 60d;
    }
}
