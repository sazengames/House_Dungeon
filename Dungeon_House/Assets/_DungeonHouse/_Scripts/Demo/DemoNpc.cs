// DEMON INCURSION DEMO: a hub character the player can talk to (E / Interact). A Deployer
// also offers the raid levels from Demo Game.
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using UnityEngine;

namespace DemonIncursion.Demo
{
    [AddComponentMenu("Demon Incursion/Demo/Demo NPC")]
    public class DemoNpc : MonoBehaviour
    {
        public enum Roles { Talk, Deployer }

        private static readonly List<DemoNpc> ALL = new List<DemoNpc>();

        [SerializeField] private string m_DisplayName = "Survivor";
        [SerializeField] private Roles m_Role = Roles.Talk;
        [SerializeField] private float m_TalkRadius = 2.5f;
        [SerializeField] [TextArea(2, 4)] private string[] m_Lines = { "Stay sharp out there." };

        public static IReadOnlyList<DemoNpc> All => ALL;

        public string DisplayName => m_DisplayName;
        public Roles Role => m_Role;
        public float TalkRadius => m_TalkRadius;
        public IReadOnlyList<string> Lines => m_Lines;

        private void OnEnable() => ALL.Add(this);
        private void OnDisable() => ALL.Remove(this);

        /// <summary>Turns to face someone (through GC2 if it's a character).</summary>
        public void Face(Transform target)
        {
            if (target == null) return;
            Vector3 direction = target.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f) return;

            Quaternion rotation = Quaternion.LookRotation(direction);
            Character character = GetComponent<Character>();
            if (character != null && character.Driver != null) character.Driver.SetRotation(rotation);
            else transform.rotation = rotation;
        }

        public static DemoNpc Nearest(Vector3 position)
        {
            DemoNpc best = null;
            float bestDistance = float.MaxValue;
            foreach (DemoNpc npc in ALL)
            {
                if (npc == null) continue;
                Vector3 offset = npc.transform.position - position;
                offset.y = 0f;
                float distance = offset.magnitude;
                if (distance > npc.m_TalkRadius || distance >= bestDistance) continue;
                best = npc;
                bestDistance = distance;
            }

            return best;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, m_TalkRadius);
        }
    }
}
