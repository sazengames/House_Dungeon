// DEMON INCURSION AI: registry of every Game Creator 2 Character in the loaded scenes.
// GC2 keeps no global list, so this scans for Characters a few times a second (only while
// something asks for the list) and raises Registered / Unregistered when they appear or go.
using System;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using UnityEngine;

namespace DemonIncursion.AI
{
    public static class AICharacters
    {
        /// <summary>Seconds between scans for new or removed characters.</summary>
        public static float RefreshInterval = 0.25f;

        private static readonly List<Character> List = new List<Character>();
        private static readonly HashSet<Character> Set = new HashSet<Character>();
        private static readonly List<Character> Removed = new List<Character>();
        private static float _nextRefresh = -1f;

        /// <summary>A character was found (enabled or spawned).</summary>
        public static event Action<Character> Registered;

        /// <summary>A character was disabled or destroyed.</summary>
        public static event Action<Character> Unregistered;

        /// <summary>Every enabled Character. Entries can be destroyed between scans: check for null.</summary>
        public static IReadOnlyList<Character> All
        {
            get
            {
                Refresh(false);
                return List;
            }
        }

        /// <summary>The first living player character, or null.</summary>
        public static Character FindPlayer()
        {
            IReadOnlyList<Character> all = All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].IsPlayer && !all[i].IsDead)
                    return all[i];
            }

            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].IsPlayer)
                    return all[i];
            }

            return null;
        }

        /// <summary>Same as <see cref="FindPlayer()"/>; GC2 has a single player, so the id is ignored.</summary>
        public static Character FindPlayer(string playerId) => FindPlayer();

        /// <summary>Rescans now (or when the interval is up).</summary>
        public static void Refresh(bool force)
        {
            float now = Time.unscaledTime;
            if (!force && now < _nextRefresh)
                return;
            _nextRefresh = now + Mathf.Max(0.02f, RefreshInterval);

            Character[] found = UnityEngine.Object.FindObjectsByType<Character>(FindObjectsSortMode.None);

            Removed.Clear();
            foreach (Character character in Set)
            {
                if (character == null || !character.isActiveAndEnabled)
                    Removed.Add(character);
            }

            for (int i = 0; i < Removed.Count; i++)
            {
                Set.Remove(Removed[i]);
                List.Remove(Removed[i]);
            }

            for (int i = List.Count - 1; i >= 0; i--)
            {
                if (List[i] == null)
                    List.RemoveAt(i);
            }

            for (int i = 0; i < Removed.Count; i++)
            {
                if (!ReferenceEquals(Removed[i], null))
                    Unregistered?.Invoke(Removed[i]);
            }

            for (int i = 0; i < found.Length; i++)
            {
                Character character = found[i];
                if (character == null || !character.isActiveAndEnabled || !Set.Add(character))
                    continue;

                List.Add(character);
                Registered?.Invoke(character);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            List.Clear();
            Set.Clear();
            Removed.Clear();
            Registered = null;
            Unregistered = null;
            _nextRefresh = -1f;
        }
    }
}
