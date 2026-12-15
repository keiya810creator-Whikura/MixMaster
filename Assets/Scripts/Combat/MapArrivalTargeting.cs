using MixMaster.Core;
using MixMaster.Player;
using UnityEngine;

namespace MixMaster.Combat
{
    /// <summary>Temporarily hides the field party from hostile target acquisition, not from damage.</summary>
    internal static class MapArrivalTargeting
    {
        private const double GraceSeconds = 3d;
        private static PlayerController arrivedPlayer;
        private static double expiresAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            arrivedPlayer = null;
            expiresAt = 0d;
        }

        internal static void Begin(PlayerController player)
        {
            if (player == null) return;
            arrivedPlayer = player;
            // Combat is paused with the game, so open menus should not consume the grace.
            expiresAt = Time.timeAsDouble + GraceSeconds;
        }

        internal static bool BlocksHostileTargeting(Component observer)
        {
            if (Time.timeAsDouble >= expiresAt || arrivedPlayer == null || observer == null ||
                observer.gameObject.scene != arrivedPlayer.gameObject.scene)
                return false;

            // Read the live bell every time: it may be switched on, expire, or be switched off.
            // Raid/training scenes and their normal lure rules are separate from the field party.
            var lure = ConsumableManager.Instance?.LureTarget;
            return lure == null || lure.gameObject.scene != arrivedPlayer.gameObject.scene;
        }
    }
}
