// DEMON INCURSION: Sniper Lock-On (Emerald AI ability).
// A laser sight tracks the target for Aim Time, then one hitscan shot fires along the laser.
// The laser turns slower than the target can move, so sidestepping at the last moment makes
// it miss; breaking line of sight for Break Sight Time cancels the shot.
// Create: Assets > Create > Emerald AI > Ability > Demon > Sniper Lock-On
using System;
using System.Collections;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Sniper Lock-On Ability", menuName = "Emerald AI/Ability/Demon/Sniper Lock-On")]
    public class SniperLockOnAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public SniperLockOnData LockOnSettings = new SniperLockOnData();
        public HitscanData ShotSettings = new HitscanData { MaxDistance = 40f, Width = 0.06f, HitChance = 100f };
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
            if (runner != null) runner.StartCoroutine(this.LockOn(Owner, AttackTransform));
        }

        private IEnumerator LockOn(GameObject owner, Transform attackTransform)
        {
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) yield break;

            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            SniperLockOnData data = LockOnSettings;
            if (data.HoldStill) DemonHit.Hold(emerald, true);

            Vector3 origin = DemonHit.Muzzle(owner, attackTransform);
            Vector3 direction = (DemonHit.AimPoint(target) - origin).normalized;

            DemonLine laser = DemonLine.Create("Sniper Laser", data.Laser).RemoveAfter(data.AimTime + 2f);
            DemonFx.Sound(data.LockOnSound, origin);

            float elapsed = 0f;
            float blocked = 0f;
            bool cancelled = false;

            while (elapsed < data.AimTime)
            {
                if (owner == null || target == null || !DemonHit.CanAct(emerald)) { cancelled = true; break; }

                origin = DemonHit.Muzzle(owner, attackTransform);
                Vector3 wanted = (DemonHit.AimPoint(target) - origin).normalized;
                direction = Vector3.RotateTowards(direction, wanted, data.TrackingSpeed * Mathf.Deg2Rad * Time.deltaTime, 0f);
                DemonHit.FaceTowards(owner, target.position, 360f);

                if (DemonHit.HasLineOfSight(origin, target, data.SightBlockers, owner)) blocked = 0f;
                else blocked += Time.deltaTime;

                if (blocked >= data.BreakSightTime) { cancelled = true; break; }

                Vector3 end = DemonHit.Ray(owner, origin, direction, ShotSettings.MaxDistance, ShotSettings.LayerMask, 0, false, null);
                laser.Set(origin, end);

                float left = data.AimTime - elapsed;
                float t = elapsed / Mathf.Max(0.01f, data.AimTime);
                laser.SetWidth(Mathf.Lerp(data.Laser.Width, data.Laser.Width * data.WidthAtFire, t));
                laser.SetAlpha(left < data.BlinkTime ? (Mathf.Repeat(Time.time * 20f, 1f) > 0.5f ? 1f : 0.2f) : 1f);

                elapsed += Time.deltaTime;
                yield return null;
            }

            laser.Remove();
            if (data.HoldStill) DemonHit.Hold(emerald, false);

            if (cancelled)
            {
                if (owner != null) DemonFx.Sound(data.CancelSound, DemonHit.Muzzle(owner, attackTransform));
                yield break;
            }

            HitscanData.ShotResult result = ShotSettings.FireShot(this, owner, attackTransform, target, 0,
                new DemonHitModules(KnockbackSettings, StunnedSettings, SlowedSettings, DamageSettings), direction);

            foreach (Transform hit in result.Hit) EffectSettings.ApplyTo(hit.gameObject, owner);
        }
    }

    [Serializable]
    public class SniperLockOnData
    {
        [Tooltip("Seconds the laser tracks the target before the shot")]
        public float AimTime = 1.6f;
        [Tooltip("How fast the laser follows the target, in degrees per second. Lower = easier to dodge")]
        public float TrackingSpeed = 35f;
        [Tooltip("Cancel the shot if the target is out of sight this long (seconds)")]
        public float BreakSightTime = 0.35f;
        [Tooltip("What blocks line of sight (walls, cover)")]
        public LayerMask SightBlockers = 1;
        [Tooltip("The laser blinks for this many seconds right before firing")]
        public float BlinkTime = 0.3f;
        [Tooltip("The laser grows to this many times its width as the shot comes")]
        public float WidthAtFire = 2.5f;
        [Tooltip("Stop moving while aiming")]
        public bool HoldStill = true;
        public DemonLineData Laser = new DemonLineData();
        public AudioClip LockOnSound;
        public AudioClip CancelSound;
    }
}
