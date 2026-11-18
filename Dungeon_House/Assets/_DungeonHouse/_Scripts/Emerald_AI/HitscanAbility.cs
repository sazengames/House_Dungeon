// DEMON INCURSION: Hitscan ability for Emerald AI.
// The shot hits instantly with a raycast (like GC2 Shooter's "Raycast" projectile) instead of
// spawning a moving bullet. Its Hitscan module has the settings of a GC2 weapon's Projectile
// section: Layer Mask, Max Distance, Pierces, Line Renderer (Duration, Material, Color, Width,
// Texture Mode, Texture Align), Impact Sound (GC2 Material Sounds) and Impact Effect; plus shots,
// pellets, spread, muzzle effect and fire sound.
// Hits go through Emerald's normal damage: Location Based Damage, Knockback, Slowed, Stunned,
// Damage (crits, damage over time) modules work like on the Bullet Projectile ability.
// Create: Assets > Create > Emerald AI > Ability > Hitscan Ability
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using EmeraldAI.Utility;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Hitscan Ability", menuName = "Emerald AI/Ability/Hitscan Ability")]
    public class HitscanAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public HitscanData HitscanSettings = new HitscanData();
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.StunnedData StunnedSettings;
        public AbilityData.SlowedData SlowedSettings;
        public AbilityData.DamageData DamageSettings;

        private static readonly RaycastHit[] HITS = new RaycastHit[64];
        private static readonly HitComparer COMPARER = new HitComparer();

        private class HitComparer : IComparer<RaycastHit>
        {
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        // ABILITY: -------------------------------------------------------------------------------

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MonoBehaviour runner = Owner.GetComponent<MonoBehaviour>();
            if (runner != null) runner.StartCoroutine(this.Shoot(Owner, AttackTransform));
        }

        private IEnumerator Shoot(GameObject owner, Transform attackTransform)
        {
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            int shots = Mathf.Max(1, HitscanSettings.ShotsPerAttack);

            for (int shot = 0; shot < shots; shot++)
            {
                if (owner == null) yield break;
                if (emerald != null)
                {
                    EmeraldAnimation anim = emerald.AnimationComponent;
                    if (anim.IsDodging || anim.IsGettingHit || anim.IsDead) yield break;
                }

                Transform muzzle = attackTransform != null ? attackTransform : owner.transform;
                Vector3 origin = attackTransform != null
                    ? attackTransform.position
                    : owner.transform.position + Vector3.up * 1.5f;

                HitscanSettings.PlayFireEffects(origin, muzzle.rotation);

                Vector3 aim = AimDirection(owner, muzzle, origin, target, out float targetDistance);
                aim = HitscanSettings.RollMiss(origin, aim, targetDistance);

                float spread = HitscanSettings.SpreadForShot(shot);
                int pellets = Mathf.Max(1, HitscanSettings.PelletsPerShot);
                for (int pellet = 0; pellet < pellets; pellet++)
                {
                    FireRay(owner, emerald, origin, Spread(aim, spread, HitscanSettings.SpreadBias));
                }

                if (HitscanSettings.TimeBetweenShots > 0f && shot < shots - 1)
                    yield return new WaitForSeconds(HitscanSettings.TimeBetweenShots);
            }
        }

        // RAYCAST: -------------------------------------------------------------------------------

        private void FireRay(GameObject owner, EmeraldSystem emerald, Vector3 origin, Vector3 direction)
        {
            float maxDistance = Mathf.Max(0.01f, HitscanSettings.MaxDistance);
            int count = Physics.RaycastNonAlloc(
                origin, direction, HITS, maxDistance, HitscanSettings.LayerMask,
                HitscanSettings.HitTriggers ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore
            );

            Array.Sort(HITS, 0, count, COMPARER);

            int allowed = Mathf.Max(0, HitscanSettings.Pierces) + 1;
            int used = 0;
            Vector3 end = origin + direction * maxDistance;
            HashSet<Transform> damaged = new HashSet<Transform>();

            for (int i = 0; i < count && used < allowed; i++)
            {
                RaycastHit hit = HITS[i];
                if (hit.collider == null || hit.collider.transform.IsChildOf(owner.transform)) continue; // never hit yourself

                used++;
                end = hit.point;

                HitscanSettings.PlayImpact(owner, hit);
                DamageTarget(owner, emerald, hit.collider.gameObject, direction, damaged);
            }

            if (HitscanSettings.UseLineRenderer)
            {
                HitscanTracer.Show(
                    origin, end, HitscanSettings.Duration, HitscanSettings.LineMaterial, HitscanSettings.Color,
                    HitscanSettings.Width, HitscanSettings.TextureMode, HitscanSettings.TextureAlign
                );
            }
        }

        private static Vector3 AimDirection(GameObject owner, Transform muzzle, Vector3 origin, Transform target, out float distance)
        {
            distance = 10f;
            if (target == null) return muzzle.forward;

            ICombat combat = target.GetComponent<ICombat>();
            Vector3 point = combat != null ? combat.DamagePosition() : target.position;
            Vector3 direction = point - origin;
            if (direction.sqrMagnitude < 0.0001f) return muzzle.forward;
            distance = direction.magnitude;

            // don't shoot behind the AI while it's still turning to face the target
            Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (Vector3.Angle(owner.transform.forward, flat) > 75f) return muzzle.forward;
            return direction.normalized;
        }

        // same maths as GC2 Shooter's accuracy: bias 0 = dead centre, 1 = anywhere in the cone
        private static Vector3 Spread(Vector3 direction, float degrees, float bias)
        {
            if (degrees <= 0f) return direction;

            float radius = 1f - Mathf.Pow(UnityEngine.Random.value, Mathf.Clamp01(bias));
            float angle = UnityEngine.Random.value * Mathf.PI * 2f;
            Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (radius * degrees);
            return Quaternion.LookRotation(direction) * Quaternion.Euler(offset.y, offset.x, 0f) * Vector3.forward;
        }

        // DAMAGE (same rules as Emerald's Bullet Projectile): ------------------------------------

        private void DamageTarget(GameObject owner, EmeraldSystem emerald, GameObject target, Vector3 direction, HashSet<Transform> damaged)
        {
            LocationBasedDamageArea area = target.GetComponent<LocationBasedDamageArea>();

            // Only damage layers in the AI's Detection Layer Mask, or Location Based Damage colliders
            if (emerald != null && area == null && ((1 << target.layer) & emerald.DetectionComponent.DetectionLayerMask) == 0) return;

            // Teleporting targets are skipped
            if (area != null && area.EmeraldComponent.transform.localScale == Vector3.one * 0.003f) return;
            if (target.transform.localScale == Vector3.one * 0.003f) return;

            ICombat combat = target.GetComponentInParent<ICombat>();

            // a pierce through several colliders of the same character only damages it once
            Transform root = combat != null ? combat.TargetTransform() : target.transform;
            if (root != null && !damaged.Add(root)) return;

            MonoBehaviour runner = owner.GetComponent<MonoBehaviour>();

            if (KnockbackSettings.Enabled && KnockbackSettings.RollForKnockback() && combat != null && runner != null)
            {
                runner.StartCoroutine(KnockbackSettings.KnockbackSequence(direction, combat.TargetTransform(), combat));
            }

            if (SlowedSettings.Enabled && SlowedSettings.RollForSlowEffect() && combat != null && runner != null)
            {
                EmeraldSystem targetEmerald = area == null ? combat.TargetTransform().GetComponent<EmeraldSystem>() : area.EmeraldComponent;
                if (targetEmerald != null &&
                    (!targetEmerald.AnimationComponent.IsSlowed ||
                     targetEmerald.AIAnimator.speed >= SlowedSettings.SlowPercentage * 0.01f))
                {
                    if (targetEmerald.CombatComponent.SlowedCoroutine != null) runner.StopCoroutine(targetEmerald.CombatComponent.SlowedCoroutine);
                    targetEmerald.CombatComponent.SlowedCoroutine = runner.StartCoroutine(SlowedSettings.SlowEffectSequence(combat.TargetTransform(), combat));
                }
            }

            if (StunnedSettings.Enabled && StunnedSettings.RollForStun() && combat != null)
            {
                combat.TriggerStun(StunnedSettings.StunLength);
            }

            if (!DamageSettings.Enabled) return;

            bool crit = DamageSettings.GenerateCritHit();
            int amount = DamageSettings.GenerateDamage(crit);
            int ragdoll = DamageSettings.BaseDamageSettings.RagdollForce;

            if (area != null)
            {
                area.DamageArea(amount, owner.transform, ragdoll, crit);
                if (combat != null) DamageSettings.DamageTargetOverTime(this, DamageSettings, owner, combat.TargetTransform().gameObject);
                return;
            }

            IDamageable damageable = target.GetComponent<IDamageable>() ?? target.GetComponentInParent<IDamageable>();
            if (damageable == null) return; // walls, props: impact only

            damageable.Damage(amount, owner.transform, ragdoll, crit);
            Component hitComponent = damageable as Component;
            DamageSettings.DamageTargetOverTime(this, DamageSettings, owner, hitComponent != null ? hitComponent.gameObject : target);
        }
    }

    // HITSCAN MODULE: ----------------------------------------------------------------------------

    /// <summary>
    /// The Hitscan module: GC2 Shooter "Projectile > Raycast" settings, plus shots and fire effects.
    /// </summary>
    [Serializable]
    public class HitscanData
    {
        [Header("Raycast (GC2 Projectile)")]
        [Tooltip("What the shot can hit")]
        public LayerMask LayerMask = Physics.DefaultRaycastLayers;
        [Tooltip("How far the shot reaches, in metres")]
        public float MaxDistance = 20f;
        [Tooltip("How many things one shot passes through. 0 = stops at the first hit")]
        [Min(0)] public int Pierces = 0;
        [Tooltip("Can the shot hit trigger colliders")]
        public bool HitTriggers = false;

        [Header("Line Renderer")]
        [Tooltip("Draw a line from the muzzle to where the shot ended")]
        public bool UseLineRenderer = true;
        [Tooltip("How long the line stays, in seconds (it fades out)")]
        public float Duration = 0.5f;
        [Tooltip("Line material. Empty = a plain coloured line")]
        public Material LineMaterial;
        public Color Color = Color.white;
        public float Width = 0.1f;
        public LineTextureMode TextureMode = LineTextureMode.Stretch;
        public LineAlignment TextureAlign = LineAlignment.View;

        [Header("Impact")]
        [Tooltip("GC2 Material Sounds played where the shot hits (sound depends on the surface)")]
        public MaterialSoundsAsset ImpactSound;
        [Tooltip("Spawned where the shot hits, facing out of the surface")]
        public GameObject ImpactEffect;
        [Tooltip("Seconds before the impact effect is removed")]
        public float ImpactEffectLifetime = 3f;

        [Header("Shots")]
        [Tooltip("Shots fired each time the ability is used")]
        [Min(1)] public int ShotsPerAttack = 1;
        [Tooltip("Seconds between those shots")]
        public float TimeBetweenShots = 0.1f;
        [Tooltip("Rays per shot (more than 1 = shotgun)")]
        [Min(1)] public int PelletsPerShot = 1;

        [Header("Accuracy")]
        [Tooltip("Chance (0-100%) that a shot is aimed at the target. A missed shot is aimed beside it instead")]
        [Range(0f, 100f)] public float HitChance = 70f;
        [Tooltip("How far beside the target a missed shot goes, in metres (min, max)")]
        public Vector2 MissDistance = new Vector2(0.6f, 1.5f);
        [Tooltip("Random spread of each ray, in degrees (the size of the cone)")]
        public float Spread = 3f;
        [Tooltip("Where rays land in the cone, like GC2's Spread Bias: 0 = always the centre, 1 = anywhere in the cone")]
        [Range(0f, 1f)] public float SpreadBias = 1f;
        [Tooltip("Extra spread, in degrees, added for each shot after the first in a burst")]
        public float SpreadPerShot = 0.5f;
        [Tooltip("The most spread a burst can reach, in degrees")]
        public float MaxSpread = 8f;

        [Header("Fire")]
        [Tooltip("Spawned at the attack transform for each shot")]
        public GameObject MuzzleEffect;
        public float MuzzleEffectLifetime = 1f;
        public AudioClip FireSound;
        [Range(0f, 1f)] public float FireVolume = 1f;

        public float SpreadForShot(int shotIndex)
        {
            float spread = Spread + Mathf.Max(0f, SpreadPerShot) * shotIndex;
            return Mathf.Max(0f, MaxSpread > 0f ? Mathf.Min(spread, Mathf.Max(MaxSpread, Spread)) : spread);
        }

        // On a miss, aim at a point beside the target (left, right, above or below) so the shot
        // goes past it instead of hitting.
        public Vector3 RollMiss(Vector3 origin, Vector3 aim, float targetDistance)
        {
            if (UnityEngine.Random.value * 100f < HitChance) return aim;

            Vector3 point = origin + aim * Mathf.Max(1f, targetDistance);

            Vector3 right = Vector3.Cross(Vector3.up, aim);
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(aim, right).normalized;

            float angle = UnityEngine.Random.value * Mathf.PI * 2f;
            float miss = UnityEngine.Random.Range(Mathf.Min(MissDistance.x, MissDistance.y), Mathf.Max(MissDistance.x, MissDistance.y));
            Vector3 offset = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle) * 0.5f) * miss;

            return (point + offset - origin).normalized;
        }

        public void PlayFireEffects(Vector3 position, Quaternion rotation)
        {
            if (MuzzleEffect != null) EmeraldObjectPool.SpawnEffect(MuzzleEffect, position, rotation, MuzzleEffectLifetime);
            if (FireSound != null) AudioSource.PlayClipAtPoint(FireSound, position, FireVolume);
        }

        public void PlayImpact(GameObject owner, RaycastHit hit)
        {
            if (ImpactSound != null)
            {
                MaterialSounds.Play(
                    new Args(owner, hit.collider.gameObject), hit.point, hit.normal,
                    hit.collider.gameObject, ImpactSound, UnityEngine.Random.Range(-180f, 180f)
                );
            }

            if (ImpactEffect != null)
            {
                Quaternion rotation = hit.normal.sqrMagnitude > 0f ? Quaternion.LookRotation(hit.normal) : Quaternion.identity;
                EmeraldObjectPool.SpawnEffect(ImpactEffect, hit.point, rotation, ImpactEffectLifetime);
            }
        }
    }
}
