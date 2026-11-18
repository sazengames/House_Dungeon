using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using UnityEngine;

namespace DemonIncursion.AI
{
    /// <summary>
    /// Per-character lookups the AI does constantly (Health, team), cached so a crowd of AI
    /// doesn't call GetComponent hundreds of times a frame. Entries are dropped when a character
    /// is disabled, and team entries refresh whenever any Team changes.
    /// </summary>
    public static class AICache
    {
        private static readonly Dictionary<Character, AIHealth> HealthByCharacter = new Dictionary<Character, AIHealth>();
        private static readonly Dictionary<Component, string> TeamByComponent = new Dictionary<Component, string>();
        private static int _teamVersion = -1;

        /// <summary>The character's Health (or null), cached.</summary>
        public static AIHealth GetHealth(Character character)
        {
            if (character == null)
                return null;

            if (!HealthByCharacter.TryGetValue(character, out AIHealth health) || (health == null && !ReferenceEquals(health, null)))
            {
                health = character.FindAIHealth();
                HealthByCharacter[character] = health;
            }

            return health;
        }

        /// <summary>True if the character is enabled, not Dead, and its Health (if any) isn't dead.</summary>
        public static bool IsAlive(Character character)
        {
            if (character == null || !character.isActiveAndEnabled || character.IsDead)
                return false;

            AIHealth health = GetHealth(character);
            return health == null || !health.IsDead;
        }

        /// <summary>Team name of a component's owner, cached (see <see cref="Team.Of(Component)"/>).</summary>
        internal static string GetTeam(Component component)
        {
            if (_teamVersion != Team.Version)
            {
                TeamByComponent.Clear();
                _teamVersion = Team.Version;
            }

            if (!TeamByComponent.TryGetValue(component, out string team))
            {
                team = Team.ResolveUncached(component);
                TeamByComponent[component] = team;
            }

            return team;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            HealthByCharacter.Clear();
            TeamByComponent.Clear();
            _teamVersion = -1;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Subscribe()
        {
            AICharacters.Unregistered -= Forget;
            AICharacters.Unregistered += Forget;
        }

        private static void Forget(Character character)
        {
            if (character == null)
                return;

            HealthByCharacter.Remove(character);
            TeamByComponent.Remove(character);
        }
    }
}
