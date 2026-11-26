// DEMON INCURSION: Grab and Throw (Emerald AI ability).
// Grabs the target in front of it, holds it up for a moment (stunned), then hurls it. Slamming
// into a wall hurts more, and other demons hit by the flying body get knocked around too.
// Create: Assets > Create > Emerald AI > Ability > Demon > Grab and Throw
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Grab and Throw Ability", menuName = "Emerald AI/Ability/Demon/Grab and Throw")]
    public class GrabAndThrowAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public GrabThrowData GrabSettings = new GrabThrowData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Grabbed", Duration = 1.5f };
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            List<Transform> inFront = DemonMelee.InFront(Owner, GrabSettings.GrabRange, GrabSettings.GrabAngle);
            if (inFront.Count == 0) return;

            Transform victim = inFront[0];
            MonoBehaviour runner = DemonHit.Runner(Owner);
            if (runner != null) runner.StartCoroutine(this.GrabThrow(Owner, AttackTransform, victim));
        }

        private IEnumerator GrabThrow(GameObject owner, Transform attackTransform, Transform victim)
        {
            GrabThrowData data = GrabSettings;
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            ICombat combat = victim.GetComponentInParent<ICombat>();
            if (combat != null && combat.IsDodging()) yield break;

            DemonFx.Sound(data.GrabSound, victim.position);
            EffectSettings.ApplyTo(victim.gameObject, owner);
            if (combat != null && data.StunWhileHeld) combat.TriggerStun(data.HoldTime + data.ThrowTime);
            DemonHit.Hold(emerald, true);

            // 1. hold
            float t = 0f;
            while (t < data.HoldTime && owner != null && victim != null)
            {
                Vector3 hold = attackTransform != null
                    ? attackTransform.position - Vector3.up * 1f
                    : owner.transform.position + owner.transform.forward * 1f + Vector3.up * data.HoldHeight;
                DemonHit.MoveCharacter(victim, (hold - victim.position) * Mathf.Clamp01(Time.deltaTime * 15f));

                t += Time.deltaTime;
                yield return null;
            }

            DemonHit.Hold(emerald, false);
            if (owner == null || victim == null) yield break;

            // 2. throw
            Vector3 direction = Quaternion.AngleAxis(UnityEngine.Random.Range(-data.ThrowSpread, data.ThrowSpread), Vector3.up) * owner.transform.forward;
            direction.y = 0f;
            direction.Normalize();

            DemonFx.Sound(data.ThrowSound, victim.position);

            HashSet<Transform> bowled = new HashSet<Transform> { victim, owner.transform };
            Vector3 start = victim.position;
            float travelled = 0f;
            float speed = data.ThrowDistance / Mathf.Max(0.05f, data.ThrowTime);
            bool wall = false;
            t = 0f;

            while (travelled < data.ThrowDistance && victim != null)
            {
                float step = speed * Time.deltaTime;
                Vector3 chest = victim.position + Vector3.up * 1f;

                if (Physics.SphereCast(chest, 0.3f, direction, out RaycastHit hit, step + 0.3f, data.WallLayers, QueryTriggerInteraction.Ignore) &&
                    EmeraldBridge.TargetRoot(hit.collider.gameObject) != victim)
                {
                    wall = true;
                    DemonFx.Spawn(data.WallImpactEffect, hit.point, Quaternion.LookRotation(hit.normal), 2f);
                    break;
                }

                float arc = Mathf.Sin(Mathf.Clamp01(t / data.ThrowTime) * Mathf.PI) * data.ArcHeight;
                float previousArc = Mathf.Sin(Mathf.Clamp01((t - Time.deltaTime) / data.ThrowTime) * Mathf.PI) * data.ArcHeight;
                DemonHit.MoveCharacter(victim, direction * step + Vector3.up * (arc - previousArc));

                // knock over demons in the way (they're the thrower's friends, so no attacker)
                foreach (Transform other in DemonHit.InRadius(null, victim.position, 1f, false))
                {
                    if (!bowled.Add(other)) continue;
                    DemonHit.Apply(this, null, other.gameObject, direction,
                        new DemonHitModules(KnockbackSettings, null, null, DamageSettings), null, data.BowlingDamage, null, false);
                }

                travelled += step;
                t += Time.deltaTime;
                yield return null;
            }

            if (victim == null || owner == null) yield break;

            // 3. landing / wall hit
            float scale = wall ? data.WallDamageMultiplier : 1f;
            DemonHit.Apply(this, owner, victim.gameObject, direction, new DemonHitModules(null, null, null, DamageSettings), null, scale, null, false);
            DemonFx.Sound(data.LandSound, victim.position);
        }
    }

    [Serializable]
    public class GrabThrowData
    {
        public float GrabRange = 2f;
        public float GrabAngle = 90f;
        [Tooltip("Seconds the target is held up")]
        public float HoldTime = 0.7f;
        public float HoldHeight = 1.2f;
        [Tooltip("The target can't act while held and thrown")]
        public bool StunWhileHeld = true;
        public float ThrowDistance = 7f;
        public float ThrowTime = 0.45f;
        public float ArcHeight = 1.2f;
        [Tooltip("Random throw angle, degrees left/right")]
        public float ThrowSpread = 25f;
        [Tooltip("What counts as a wall")]
        public LayerMask WallLayers = 1;
        [Tooltip("Damage multiplier when slammed into a wall")]
        public float WallDamageMultiplier = 1.75f;
        [Tooltip("Damage (as a fraction of the Damage module) to demons hit by the flying body")]
        public float BowlingDamage = 0.5f;
        public GameObject WallImpactEffect;
        public AudioClip GrabSound;
        public AudioClip ThrowSound;
        public AudioClip LandSound;
    }
}
