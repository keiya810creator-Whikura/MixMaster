using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed class SpawnManager : MonoBehaviour
    {
        // Preserve the original automatic timing calculation in both field
        // spawners and the altar's preview of the selected setting.
        internal static float ApplyRespawnBonuses(float interval, bool inField, bool strong)
        {
            interval /= (float)(1d + SkillProgressionManager.PartyBonus(SkillPassiveType.RespawnSpeed) / 100d);
            if (!inField || strong) return interval;
            float adjustment = RegionDeliveryManager.PercentFraction(DeliveryBonus.FieldRespawn);
            return adjustment == 0f ? interval : interval * (1f + adjustment);
        }

        /// <summary>
        /// Returns respawn delay after altar efficiency is applied.
        /// At max level the delay becomes zero, allowing immediate respawn.
        /// </summary>
        public float GetRespawnDelay(
            float baseDelaySeconds,
            int efficiencyLevel,
            int maxEfficiencyLevel)
        {
            if (baseDelaySeconds <= 0f)
                return 0f;

            if (maxEfficiencyLevel <= 0)
                return baseDelaySeconds;

            efficiencyLevel =
                Mathf.Clamp(
                    efficiencyLevel,
                    0,
                    maxEfficiencyLevel);

            if (efficiencyLevel >= maxEfficiencyLevel)
                return 0f;

            float t =
                (float)efficiencyLevel /
                maxEfficiencyLevel;

            return Mathf.Max(
                0f,
                baseDelaySeconds * (1f - t));
        }

        /// <summary>
        /// Post-max altar control.
        /// Returns false when respawning is manually disabled.
        /// delayScale: 0 = immediate, 1 = EnemySO base interval.
        /// </summary>
        public bool TryGetRespawnDelay(
            float baseDelaySeconds,
            int efficiencyLevel,
            int maxEfficiencyLevel,
            bool postMaxRespawnEnabled,
            float postMaxDelayScale,
            out float delaySeconds)
        {
            bool isMax =
                maxEfficiencyLevel > 0 &&
                efficiencyLevel >= maxEfficiencyLevel;

            if (!isMax)
            {
                delaySeconds =
                    GetRespawnDelay(
                        baseDelaySeconds,
                        efficiencyLevel,
                        maxEfficiencyLevel);

                return true;
            }

            if (!postMaxRespawnEnabled)
            {
                delaySeconds = 0f;
                return false;
            }

            delaySeconds =
                Mathf.Max(
                    0f,
                    baseDelaySeconds *
                    Mathf.Clamp01(postMaxDelayScale));

            return true;
        }
    }
}
