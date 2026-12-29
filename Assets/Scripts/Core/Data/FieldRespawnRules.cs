using System;

namespace MixMaster.Core
{
    /// <summary>
    /// Field-only rate control; the setting is a dial position, not a multiplier.
    /// 0 stops future spawns, 50 uses the original interval, 100 leaves all earned
    /// upgrades and bonuses in effect. Intermediate positions adjust the interval.
    /// </summary>
    internal static class FieldRespawnRules
    {
        internal const int Stopped = 0;
        internal const int Initial = 50;
        internal const int Automatic = 100;

        internal static int Clamp(int value) =>
            Math.Max(Stopped, Math.Min(Automatic, value));

        internal static int Setting(AltarProgressRecord record) =>
            record != null && record.fieldRespawnSettingConfigured
                ? Clamp(record.fieldRespawnSetting) : Automatic;

        internal static float Delay(float originalDelay, float automaticDelay, int setting)
        {
            setting = Clamp(setting);
            if (setting == Stopped) return float.PositiveInfinity;
            if (setting == Automatic) return automaticDelay;
            if (float.IsNaN(originalDelay) || float.IsInfinity(originalDelay)) originalDelay = 0f;
            originalDelay = Math.Max(0f, originalDelay);
            if (setting <= Initial) return originalDelay * Initial / setting;

            // A legacy post-MAX stop remains effective in automatic mode.
            // In manual mode, the purchased upgrade is available again.
            if (float.IsInfinity(automaticDelay) || float.IsNaN(automaticDelay))
                automaticDelay = 0f;
            automaticDelay = Math.Max(0f, automaticDelay);
            double t = (double)(setting - Initial) / (Automatic - Initial);
            return (float)(originalDelay * (1d - t) + automaticDelay * t);
        }
    }
}
