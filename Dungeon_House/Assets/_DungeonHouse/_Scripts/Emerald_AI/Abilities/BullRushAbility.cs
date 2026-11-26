// DEMON INCURSION: Bull Rush (Emerald AI ability).
// Lowers its head, then charges in a straight line at high speed, hitting and shoving aside
// everything hostile in the way. Running into a wall stops it (and can stun it).
// Create: Assets > Create > Emerald AI > Ability > Demon > Bull Rush
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Bull Rush Ability", menuName = "Emerald AI/Ability/Demon/Bull Rush")]
    public class BullRushAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public BullRushData RushSettings = new BullRushData();
        public DemonEffectData EffectSettings = new DemonEffectData();
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.StunnedData StunnedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MonoBehaviour runner = DemonHit.Runner(Owner);
            if (runner != null) runner.StartCoroutine(this.Rush(Owner));
        }

        private IEnumerator Rush(GameObject owner)
        {
            BullRushData data = RushSettings;
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);

            Vector3 direction = owner.transform.forward;
            if (target != null)
            {
                Vector3 to = target.position - owner.transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f) direction = to.normalized;
            }

            owner.transform.rotation = Quaternion.LookRotation(direction);
            DemonHit.Hold(emerald, true);
            DemonFx.Sound(data.WindUpSound, owner.transform.position);
            yield return new WaitForSeconds(data.WindUp);

            NavMeshAgent agent = emerald != null ? emerald.m_NavMeshAgent : null;
            DemonFx.Spawn(data.RushEffect, owner.transform.position, owner.transform.rotation, data.MaxDistance / data.Speed + 0.5f, owner.transform);
            DemonFx.Sound(data.RushSound, owner.transform.position);

            HashSet<Transform> hit = new HashSet<Transform>();
            DemonHitModules modules = new DemonHitModules(KnockbackSettings, StunnedSettings, null, DamageSettings);
            float travelled = 0f;
            bool crashed = false;

            while (travelled < data.MaxDistance && owner != null)
            {
                if (emerald != null && EmeraldBridge.IsDead(emerald)) break;

                float step = data.Speed * Time.deltaTime;
                Vector3 chest = owner.transform.position + Vector3.up;

                if (BullRushUtil.HitsWall(owner.transform, chest, direction, step + 0.4f, data.WallLayers, out RaycastHit wall))
                {
                    crashed = true;
                    DemonFx.Spawn(data.CrashEffect, wall.point, Quaternion.LookRotation(wall.normal), 2f);
                    break;
                }

                if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Move(direction * step);
                else owner.transform.position += direction * step;

                foreach (Transform root in DemonHit.InRadius(owner, owner.transform.position + direction * 0.8f, data.HitRadius, true))
                {
                    if (!hit.Add(root)) continue;

                    // shove to the side of the charge
                    Vector3 side = Vector3.Cross(Vector3.up, direction);
                    if (Vector3.Dot(root.position - owner.transform.position, side) < 0f) side = -side;
                    if (DemonHit.Apply(this, owner, root.gameObject, (side + direction).normalized, modules, null, 1f, null, false))
                    {
                        EffectSettings.ApplyTo(root.gameObject, owner);
                    }
                }

                travelled += step;
                yield return null;
            }

            DemonHit.Hold(emerald, false);

            if (crashed && owner != null && data.StunSelfOnCrash > 0f)
            {
                ICombat self = owner.GetComponent<ICombat>();
                if (self != null) self.TriggerStun(data.StunSelfOnCrash);
            }
        }
    }

    [Serializable]
    public class BullRushData
    {
        [Tooltip("Seconds it lowers its head before charging (the tell)")]
        public float WindUp = 0.6f;
        public float Speed = 16f;
        public float MaxDistance = 14f;
        [Tooltip("Hostiles this close to the charging AI are hit")]
        public float HitRadius = 1.2f;
        [Tooltip("What stops the charge")]
        public LayerMask WallLayers = 1;
        [Tooltip("Seconds stunned after hitting a wall. 0 = not")]
        public float StunSelfOnCrash = 1.5f;
        public GameObject RushEffect;
        public GameObject CrashEffect;
        public AudioClip WindUpSound;
        public AudioClip RushSound;
    }

    internal static class BullRushUtil
    {
        /// <summary>First solid, non-character thing ahead (ignores the AI's own colliders).</summary>
        public static bool HitsWall(Transform self, Vector3 from, Vector3 direction, float distance, LayerMask layers, out RaycastHit wall)
        {
            wall = default;
            float best = float.MaxValue;
            bool found = false;

            foreach (RaycastHit hit in Physics.SphereCastAll(from, 0.4f, direction, distance, layers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(self)) continue;
                if (hit.collider.GetComponentInParent<IDamageable>() != null) continue;
                if (hit.collider is CharacterController) continue;
                if (hit.distance >= best) continue;

                best = hit.distance;
                wall = hit;
                found = true;
            }

            return found;
        }
    }
}
