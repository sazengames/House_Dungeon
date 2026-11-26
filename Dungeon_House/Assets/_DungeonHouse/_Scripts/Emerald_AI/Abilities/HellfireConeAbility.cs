// DEMON INCURSION: Hellfire Cone / Flamethrower (Emerald AI ability).
// A channelled cone in front of the AI. Every tick it damages everything hostile inside the
// cone (walls block it) and puts "Burning" on it. Use the Damage module's Damage Over Time for
// burning that keeps hurting after leaving the flames.
// Create: Assets > Create > Emerald AI > Ability > Demon > Hellfire Cone
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Hellfire Cone Ability", menuName = "Emerald AI/Ability/Demon/Hellfire Cone")]
    public class HellfireConeAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public ConeData ConeSettings = new ConeData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Burning", Duration = 2f };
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
            if (runner != null) runner.StartCoroutine(this.Channel(Owner, AttackTransform));
        }

        private IEnumerator Channel(GameObject owner, Transform attackTransform)
        {
            ConeData data = ConeSettings;
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            DemonHitModules modules = new DemonHitModules(KnockbackSettings, StunnedSettings, SlowedSettings, DamageSettings);

            Transform anchor = attackTransform != null ? attackTransform : owner.transform;
            GameObject flames = DemonFx.Spawn(data.FlameEffect, anchor.position, anchor.rotation, data.Duration + data.EffectLinger, anchor);
            AudioSource loop = DemonConeUtil.StartLoop(data.LoopSound, anchor);

            if (data.HoldStill) DemonHit.Hold(emerald, true);

            float elapsed = 0f;
            float nextTick = 0f;

            while (elapsed < data.Duration)
            {
                if (owner == null || !DemonHit.CanAct(emerald)) break;
                if (target != null && data.TurnSpeed > 0f) DemonHit.FaceTowards(owner, target.position, data.TurnSpeed);

                if (elapsed >= nextTick)
                {
                    nextTick += Mathf.Max(0.05f, data.TickRate);
                    this.Tick(owner, attackTransform, modules);
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (loop != null) UnityEngine.Object.Destroy(loop.gameObject);
            if (flames != null) DemonConeUtil.StopParticles(flames);
            if (data.HoldStill) DemonHit.Hold(emerald, false);
        }

        private void Tick(GameObject owner, Transform attackTransform, DemonHitModules modules)
        {
            ConeData data = ConeSettings;
            Vector3 origin = DemonHit.Muzzle(owner, attackTransform);
            Vector3 forward = attackTransform != null ? attackTransform.forward : owner.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = owner.transform.forward;

            List<Transform> inside = DemonHit.InRadius(owner, origin, data.Range, true);
            foreach (Transform root in inside)
            {
                Vector3 to = DemonHit.AimPoint(root) - origin;
                if (Mathf.Abs(to.y) > data.HeightTolerance) continue;

                Vector3 flat = to;
                flat.y = 0f;
                if (Vector3.Angle(forward, flat) > data.ConeAngle * 0.5f) continue;
                if (!DemonHit.HasLineOfSight(origin, root, data.BlockedBy, owner)) continue;

                if (DemonHit.Apply(this, owner, root.gameObject, flat, modules, null, 1f, null, false))
                {
                    EffectSettings.ApplyTo(root.gameObject, owner);
                }
            }
        }
    }

    [Serializable]
    public class ConeData
    {
        [Tooltip("How long the flames last, in seconds")]
        public float Duration = 2.5f;
        [Tooltip("Seconds between damage ticks. Each tick deals the Damage module's damage")]
        public float TickRate = 0.25f;
        [Tooltip("How far the flames reach, in metres")]
        public float Range = 6f;
        [Tooltip("Width of the cone, in degrees")]
        public float ConeAngle = 40f;
        [Tooltip("Targets more than this far above/below the muzzle aren't hit")]
        public float HeightTolerance = 2f;
        [Tooltip("What stops the flames (walls)")]
        public LayerMask BlockedBy = 1;
        [Tooltip("Turn towards the target while channelling, degrees per second. 0 = don't")]
        public float TurnSpeed = 90f;
        [Tooltip("Stop moving while channelling")]
        public bool HoldStill = true;
        [Tooltip("Flame particles, attached to the attack transform")]
        public GameObject FlameEffect;
        [Tooltip("Extra seconds the flame effect stays after the channel (so particles fade out)")]
        public float EffectLinger = 1f;
        public AudioClip LoopSound;
    }

    internal static class DemonConeUtil
    {
        public static AudioSource StartLoop(AudioClip clip, Transform parent)
        {
            if (clip == null) return null;

            GameObject go = new GameObject("Demon Loop Sound");
            go.transform.SetParent(parent, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 1f;
            source.Play();
            return source;
        }

        public static void StopParticles(GameObject effect)
        {
            foreach (ParticleSystem particles in effect.GetComponentsInChildren<ParticleSystem>())
            {
                particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}
