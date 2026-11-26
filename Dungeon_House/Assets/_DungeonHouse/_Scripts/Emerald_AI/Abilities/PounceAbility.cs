// DEMON INCURSION: Pounce / Leap (Emerald AI ability).
// The AI leaps in an arc to just in front of its target and slams down, hitting everything
// hostile around the landing spot (knockback works well here). Needs a NavMesh at the landing.
// Create: Assets > Create > Emerald AI > Ability > Demon > Pounce
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Pounce Ability", menuName = "Emerald AI/Ability/Demon/Pounce")]
    public class PounceAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public PounceData PounceSettings = new PounceData();
        public DemonEffectData EffectSettings = new DemonEffectData();
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.StunnedData StunnedSettings;
        public AbilityData.SlowedData SlowedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MonoBehaviour runner = DemonHit.Runner(Owner);
            if (runner != null) runner.StartCoroutine(this.Leap(Owner));
        }

        private IEnumerator Leap(GameObject owner)
        {
            PounceData data = PounceSettings;
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) yield break;

            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            NavMeshAgent agent = emerald != null ? emerald.m_NavMeshAgent : owner.GetComponent<NavMeshAgent>();

            Vector3 start = owner.transform.position;
            Vector3 flat = target.position - start;
            flat.y = 0f;
            float distance = flat.magnitude;
            if (distance < 0.1f) yield break;

            Vector3 direction = flat / distance;
            float leap = Mathf.Clamp(distance - data.StopShort, 0f, data.MaxLeapDistance);
            Vector3 wanted = start + direction * leap;
            wanted.y = target.position.y;

            if (!NavMesh.SamplePosition(wanted, out NavMeshHit navHit, 2f, NavMesh.AllAreas)) yield break;
            Vector3 end = navHit.position;

            DemonFx.Sound(data.LeapSound, start);
            owner.transform.rotation = Quaternion.LookRotation(direction);

            bool usedAgent = agent != null && agent.enabled && agent.isOnNavMesh;
            if (usedAgent)
            {
                agent.isStopped = true;
                agent.updatePosition = false;
            }

            float elapsed = 0f;
            float time = Mathf.Max(0.05f, data.LeapTime);
            while (elapsed < time)
            {
                if (owner == null) yield break;
                if (emerald != null && emerald.AnimationComponent.IsDead) break;

                float t = elapsed / time;
                owner.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * data.ArcHeight);

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (owner == null) yield break;
            owner.transform.position = end;

            if (usedAgent && agent != null)
            {
                agent.Warp(end);
                agent.updatePosition = true;
                agent.isStopped = false;
            }

            if (emerald != null && emerald.AnimationComponent.IsDead) yield break;

            DemonFx.Spawn(data.LandEffect, end, Quaternion.identity, data.LandEffectSeconds);
            DemonFx.Sound(data.LandSounds, end);

            List<Transform> hit = DemonHit.Explode(this, owner, end, data.LandingRadius,
                new DemonHitModules(KnockbackSettings, StunnedSettings, SlowedSettings, DamageSettings), true, data.EdgeDamage);

            foreach (Transform root in hit) EffectSettings.ApplyTo(root.gameObject, owner);
        }
    }

    [Serializable]
    public class PounceData
    {
        [Tooltip("Longest leap, in metres")]
        public float MaxLeapDistance = 10f;
        [Tooltip("Land this far in front of the target")]
        public float StopShort = 1.2f;
        [Tooltip("Seconds in the air")]
        public float LeapTime = 0.55f;
        [Tooltip("Height of the arc, in metres")]
        public float ArcHeight = 2.5f;
        [Tooltip("Hostiles this close to the landing are hit")]
        public float LandingRadius = 2.5f;
        [Tooltip("Damage at the edge of the landing radius (1 = full, 0.5 = half)")]
        [Range(0f, 1f)] public float EdgeDamage = 0.5f;
        public AudioClip LeapSound;
        public GameObject LandEffect;
        public float LandEffectSeconds = 2f;
        public List<AudioClip> LandSounds = new List<AudioClip>();
    }
}
