using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using UnityEngine;

namespace DemonIncursion.AI
{
    /// <summary>
    /// Which side a character is on. Characters on different teams are hostile; the "Neutral" team is
    /// hostile to nobody. Without this component, players are on "Players" and AI on "Enemies".
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Demon Incursion/AI/Team")]
    public class Team : MonoBehaviour
    {
        public const string Players = "Players";
        public const string Enemies = "Enemies";
        public const string Neutral = "Neutral";

        [Tooltip("Characters with the same team name are friends. \"Neutral\" is friends with everyone.")]
        [SerializeField] private string _teamName = Enemies;

        public string TeamName
        {
            get => _teamName;
            set
            {
                if (_teamName == value)
                    return;
                _teamName = value;
                Version++;
            }
        }

        /// <summary>Goes up whenever any team changes (clears the AI team cache).</summary>
        public static int Version { get; private set; }

        private void OnEnable() => Version++;
        private void OnDisable() => Version++;
        private void OnValidate() => Version++;

        /// <summary>The team of a character or object (falls back to Players / Enemies). Cached.</summary>
        public static string Of(Component component)
        {
            if (component == null)
                return Neutral;

            return AICache.GetTeam(component);
        }

        internal static string ResolveUncached(Component component)
        {
            if (component == null)
                return Neutral;

            Team team = component.GetComponentInParent<Team>();
            if (team != null)
                return string.IsNullOrEmpty(team._teamName) ? Neutral : team._teamName;

            Character character = component.GetComponentInParent<Character>();
            if (character != null)
                return character.IsPlayer ? Players : Enemies;

            return Neutral;
        }

        public static string Of(GameObject gameObject) => gameObject != null ? Of(gameObject.transform) : Neutral;

        public static bool AreHostile(Component a, Component b)
        {
            if (a == null || b == null)
                return false;

            string teamA = Of(a);
            string teamB = Of(b);
            return teamA != Neutral && teamB != Neutral && teamA != teamB;
        }
    }
}
