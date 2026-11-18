// DEMON INCURSION DEMO: puts the player here when the scene starts. Without it, coming back
// from a raid can leave the player where they stood in the raid (e.g. at the exit), which is
// outside the hub. Runs a few times in the first moments so it wins over anything that
// restores the player's old position on load.
using System.Collections;
using GameCreator.Runtime.Characters;
using UnityEngine;

namespace DemonIncursion.Demo
{
    [AddComponentMenu("Demon Incursion/Demo/Player Spawn Point")]
    public class DemoSpawnPoint : MonoBehaviour
    {
        [Tooltip("Keep moving the player here for this long after the scene starts")]
        [SerializeField] private float m_HoldTime = 0.3f;

        private IEnumerator Start()
        {
            Teleport();
            yield return null;
            Teleport();
            yield return null;
            Teleport();

            float until = Time.time + m_HoldTime;
            while (Time.time < until)
            {
                yield return null;
            }

            Teleport();
        }

        public void Teleport()
        {
            Character player = DemonIncursion.AI.AICharacters.FindPlayer();
            if (player == null) return;

            Vector3 position = transform.position;
            if ((player.transform.position - position).sqrMagnitude < 0.25f) return;

            if (player.Driver != null)
            {
                player.Driver.SetPosition(position, true);
                player.Driver.SetRotation(transform.rotation);
            }
            else
            {
                player.transform.SetPositionAndRotation(position, transform.rotation);
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, 0.5f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward);
        }
    }
}
