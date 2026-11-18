using System;
using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using UnityEngine;

namespace DemonIncursion.AI
{
    /// <summary>
    /// Sounds the AI can hear. Call <see cref="Emit"/> for anything noisy (explosions, doors, footsteps).
    /// Gunshots are emitted automatically for every GC2 Shooter weapon (see AI Weapons).
    /// </summary>
    public static class AINoise
    {
        /// <summary>How far a gunshot carries, in metres.</summary>
        public static float GunshotRadius = 20f;

        /// <summary>A noise happened: (position, radius in metres, who made it — can be null).</summary>
        public static event Action<Vector3, float, GameObject> Emitted;

        public static void Emit(Vector3 position, float radius, GameObject instigator = null)
        {
            if (radius <= 0f)
                return;

            Emitted?.Invoke(position, radius, instigator);
        }

        // ---------- Automatic gunshot noise ----------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Emitted = null;
            GunshotRadius = 20f;
        }

        // After Character clears its own events (SubsystemRegistration), before the scene's characters enable
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Subscribe()
        {
            AICharacters.Registered -= Hook;
            AICharacters.Registered += Hook;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void HookExisting()
        {
            AICharacters.Registered -= Hook;
            AICharacters.Registered += Hook;
            for (int i = 0; i < AICharacters.All.Count; i++)
                Hook(AICharacters.All[i]);
        }

        private static void Hook(Character character)
        {
            if (character == null)
                return;

            AIWeapons weapons = AIWeapons.Of(character);
            if (weapons == null)
                return;

            // Re-subscribing is safe: remove first so a character is never counted twice
            weapons.WeaponFired -= OnWeaponFired;
            weapons.WeaponFired += OnWeaponFired;
        }

        private static void OnWeaponFired(AIWeapon weapon)
        {
            if (weapon == null)
                return;

            GameObject instigator = weapon.Owner != null ? weapon.Owner.gameObject : null;
            Emit(weapon.MuzzlePosition, GunshotRadius, instigator);
        }
    }
}
