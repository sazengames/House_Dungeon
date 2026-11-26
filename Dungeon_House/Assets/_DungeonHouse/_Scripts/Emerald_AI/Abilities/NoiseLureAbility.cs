// DEMON INCURSION: Noise Lure (Emerald AI ability).
// Throws something noisy (a skull, a bell) in an arc. Where it lands it makes a racket and
// every idle ally in range walks over to investigate. Good for herding demons toward the
// player, or toward a trap.
// Create: Assets > Create > Emerald AI > Ability > Demon > Noise Lure
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Noise Lure Ability", menuName = "Emerald AI/Ability/Demon/Noise Lure")]
    public class NoiseLureAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public NoiseLureData LureSettings = new NoiseLureData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            NoiseLureData data = LureSettings;
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);

            Vector3 aim = target != null ? target.position : Owner.transform.position + Owner.transform.forward * data.ThrowDistance;
            Vector2 offset = UnityEngine.Random.insideUnitCircle * data.Scatter;
            Vector3 point = aim + new Vector3(offset.x, 0f, offset.y);
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, 3f, NavMesh.AllAreas)) point = hit.position;

            GameObject host = new GameObject("Noise Lure");
            host.AddComponent<DemonCoroutineHost>().StartCoroutine(this.Throw(host, Owner, DemonHit.Muzzle(Owner, AttackTransform), point));
        }

        private IEnumerator Throw(GameObject host, GameObject owner, Vector3 from, Vector3 to)
        {
            NoiseLureData data = LureSettings;
            GameObject thrown = data.LurePrefab != null ? UnityEngine.Object.Instantiate(data.LurePrefab, from, Quaternion.identity) : null;

            float t = 0f;
            while (t < data.FlightTime)
            {
                float k = t / data.FlightTime;
                if (thrown != null) thrown.transform.position = Vector3.Lerp(from, to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * data.ArcHeight;
                t += Time.deltaTime;
                yield return null;
            }

            if (thrown != null) thrown.transform.position = to;

            // the racket
            float noise = 0f;
            float nextClang = 0f;
            int lured = 0;

            foreach (EmeraldSystem ai in UnityEngine.Object.FindObjectsByType<EmeraldSystem>(FindObjectsSortMode.None))
            {
                if (data.MaxLured > 0 && lured >= data.MaxLured) break;
                if (ai == null || ai.gameObject == owner || EmeraldBridge.IsDead(ai) || ai.CombatComponent.CombatState) continue;
                if ((ai.transform.position - to).sqrMagnitude > data.HearRadius * data.HearRadius) continue;
                if (owner != null && !DemonHit.IsFriendly(owner, ai.transform)) continue;

                // walk over and keep wandering around the spot
                EmeraldAPI.Movement.SetDynamicWanderPosition(ai, to);
                if (ai.m_NavMeshAgent != null && ai.m_NavMeshAgent.isOnNavMesh) ai.m_NavMeshAgent.SetDestination(to);
                lured++;
            }

            while (noise < data.NoiseDuration)
            {
                if (noise >= nextClang)
                {
                    DemonFx.Sound(data.NoiseSounds, to);
                    nextClang += Mathf.Max(0.2f, data.NoiseInterval);
                }

                noise += Time.deltaTime;
                yield return null;
            }

            if (thrown != null) UnityEngine.Object.Destroy(thrown, data.KeepObjectSeconds);
            UnityEngine.Object.Destroy(host);
        }
    }

    [Serializable]
    public class NoiseLureData
    {
        [Tooltip("Thrown this far forward when it has no target")]
        public float ThrowDistance = 10f;
        [Tooltip("Random spread of the landing spot, in metres")]
        public float Scatter = 3f;
        public float FlightTime = 0.8f;
        public float ArcHeight = 3f;
        [Tooltip("Idle allies within this many metres of the noise come to look")]
        public float HearRadius = 25f;
        [Tooltip("Most allies lured. 0 = all")]
        public int MaxLured = 0;
        public float NoiseDuration = 4f;
        public float NoiseInterval = 0.7f;
        [Tooltip("The thrown object (no script needed). Empty = invisible")]
        public GameObject LurePrefab;
        public float KeepObjectSeconds = 10f;
        public List<AudioClip> NoiseSounds = new List<AudioClip>();
    }
}
