// DEMON INCURSION: Demon Beam (Emerald AI ability).
// A thin warning line first, then a held beam that sweeps toward the target slowly enough to
// outrun. The beam stops at the first thing it hits and damages it every tick.
// Create: Assets > Create > Emerald AI > Ability > Demon > Demon Beam
using System;
using System.Collections;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Demon Beam Ability", menuName = "Emerald AI/Ability/Demon/Demon Beam")]
    public class DemonBeamAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public BeamData BeamSettings = new BeamData();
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
            if (runner != null) runner.StartCoroutine(this.Beam(Owner, AttackTransform));
        }

        private IEnumerator Beam(GameObject owner, Transform attackTransform)
        {
            BeamData data = BeamSettings;
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            DemonHitModules modules = new DemonHitModules(KnockbackSettings, StunnedSettings, SlowedSettings, DamageSettings);

            Vector3 origin = DemonHit.Muzzle(owner, attackTransform);
            Vector3 direction = target != null
                ? (DemonHit.AimPoint(target) - origin).normalized
                : (attackTransform != null ? attackTransform.forward : owner.transform.forward);

            // start a little to the side, so the sweep is visible and can be dodged
            direction = Quaternion.AngleAxis(UnityEngine.Random.value < 0.5f ? -data.StartOffsetAngle : data.StartOffsetAngle, Vector3.up) * direction;

            float total = data.WarmUpTime + data.Duration;
            DemonLine line = DemonLine.Create("Demon Beam", data.Beam).RemoveAfter(total + 1f);
            AudioSource loop = DemonConeUtil.StartLoop(data.LoopSound, attackTransform != null ? attackTransform : owner.transform);
            if (data.HoldStill) DemonHit.Hold(emerald, true);

            float elapsed = 0f;
            float nextTick = data.WarmUpTime;

            while (elapsed < total)
            {
                if (owner == null || !DemonHit.CanAct(emerald)) break;

                origin = DemonHit.Muzzle(owner, attackTransform);
                if (target != null)
                {
                    Vector3 wanted = (DemonHit.AimPoint(target) - origin).normalized;
                    direction = Vector3.RotateTowards(direction, wanted, data.SweepSpeed * Mathf.Deg2Rad * Time.deltaTime, 0f);
                    DemonHit.FaceTowards(owner, origin + direction, data.SweepSpeed * 2f);
                }

                bool warming = elapsed < data.WarmUpTime;
                GameObject hitObject = null;
                RaycastHit firstHit = default;

                Vector3 end = DemonHit.Ray(owner, origin, direction, data.Range, data.LayerMask, 0, false, hit =>
                {
                    hitObject = hit.collider.gameObject;
                    firstHit = hit;
                });

                line.Set(origin, end);
                line.SetWidth(warming ? data.WarningWidth : data.Beam.Width * (0.85f + 0.15f * Mathf.Sin(Time.time * 40f)));
                line.SetAlpha(warming ? 0.5f : 1f);

                if (!warming && elapsed >= nextTick)
                {
                    nextTick += Mathf.Max(0.05f, data.TickRate);
                    if (hitObject != null)
                    {
                        DemonFx.Spawn(data.HitEffect, firstHit.point, Quaternion.LookRotation(firstHit.normal.sqrMagnitude > 0f ? firstHit.normal : -direction), data.HitEffectSeconds);
                        if (DemonHit.Apply(this, owner, hitObject, direction, modules))
                        {
                            EffectSettings.ApplyTo(hitObject, owner);
                        }
                    }
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            line.Remove();
            if (loop != null) UnityEngine.Object.Destroy(loop.gameObject);
            if (data.HoldStill) DemonHit.Hold(emerald, false);
        }
    }

    [Serializable]
    public class BeamData
    {
        [Tooltip("Seconds of thin warning line before the beam starts hurting")]
        public float WarmUpTime = 0.7f;
        [Tooltip("Seconds the beam burns")]
        public float Duration = 3f;
        [Tooltip("Seconds between damage ticks while the beam touches something")]
        public float TickRate = 0.2f;
        [Tooltip("How fast the beam turns toward the target, degrees per second. Lower = easier to outrun")]
        public float SweepSpeed = 22f;
        [Tooltip("The beam starts this many degrees to the side of the target")]
        public float StartOffsetAngle = 20f;
        public float Range = 18f;
        [Tooltip("What the beam hits / is blocked by")]
        public LayerMask LayerMask = Physics.DefaultRaycastLayers;
        [Tooltip("Stop moving while channelling")]
        public bool HoldStill = true;
        public DemonLineData Beam = new DemonLineData { Color = new Color(1f, 0.25f, 0.1f, 1f), Width = 0.3f };
        public float WarningWidth = 0.04f;
        [Tooltip("Spawned where the beam hits, every tick")]
        public GameObject HitEffect;
        public float HitEffectSeconds = 0.5f;
        public AudioClip LoopSound;
    }
}
