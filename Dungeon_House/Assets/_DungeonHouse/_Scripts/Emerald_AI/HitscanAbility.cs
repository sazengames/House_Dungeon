// DEMON INCURSION: Hitscan ability for Emerald AI.
// The shot hits instantly with a raycast (like GC2 Shooter's "Raycast" projectile) instead of
// spawning a moving bullet. Its Hitscan module has the settings of a GC2 weapon's Projectile
// section: Layer Mask, Max Distance, Pierces, Line Renderer (Duration, Material, Color, Width,
// Texture Mode, Texture Align), Impact Sound (GC2 Material Sounds) and Impact Effect; plus shots,
// hit chance, miss distance, pellets and spread, muzzle effect and fire sound.
// Hits go through Emerald's normal damage: Location Based Damage, Knockback, Slowed, Stunned,
// Damage (crits, damage over time) modules work like on the Bullet Projectile ability.
// The AI's Emerald Combat Modifiers change hit chance, miss distance, shots and fire rate.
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

        public DemonHitModules Modules => new DemonHitModules(KnockbackSettings, StunnedSettings, SlowedSettings, DamageSettings);

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MonoBehaviour runner = DemonHit.Runner(Owner);
            if (runner != null) runner.StartCoroutine(this.Shoot(Owner, AttackTransform));
        }

        private IEnumerator Shoot(GameObject owner, Transform attackTransform)
        {
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            CombatModifierValues mods = EmeraldCombatModifiers.ValuesOf(owner);

            int shots = Mathf.Max(1, HitscanSettings.ShotsPerAttack + mods.ExtraShots);
            float between = HitscanSettings.TimeBetweenShots * Mathf.Max(0f, mods.TimeBetweenShotsMultiplier);

            for (int shot = 0; shot < shots; shot++)
            {
                if (owner == null) yield break;
                if (emerald != null && (emerald.AnimationComponent.IsDodging || emerald.AnimationComponent.IsGettingHit ||
                                        emerald.AnimationComponent.IsDead)) yield break;

                HitscanSettings.FireShot(this, owner, attackTransform, target, shot, Modules);

                if (between > 0f && shot < shots - 1) yield return new WaitForSeconds(between);
            }
        }
    }

    // HITSCAN MODULE: ----------------------------------------------------------------------------

    /// <summary>
    /// The Hitscan module: GC2 Shooter "Projectile > Raycast" settings, plus shots and fire effects.
    /// Also used by Sniper Lock-On and Suppressive Fire.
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

        [Header("Accuracy")]
        [Tooltip("Chance (0-100%) that a shot is aimed at the target. A missed shot is aimed beside it instead")]
        [Range(0f, 100f)] public float HitChance = 70f;
        [Tooltip("How far beside the target a missed shot goes, in metres (min, max)")]
        public Vector2 MissDistance = new Vector2(0.6f, 1.5f);

        [Header("Pellets (spread is only used when Pellets Per Shot is more than 1)")]
        [Tooltip("Rays per shot. 1 = a single exact ray (no spread). More than 1 = shotgun")]
        [Min(1)] public int PelletsPerShot = 1;
        [Tooltip("Size of the pellet cone, in degrees")]
        public float Spread = 3f;
        [Tooltip("Where pellets land in the cone, like GC2's Spread Bias: 0 = always the centre, 1 = anywhere in the cone")]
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

        /// <summary>What one shot did.</summary>
        public class ShotResult
        {
            public Vector3 Origin;
            public readonly List<Vector3> Ends = new List<Vector3>();
            public readonly HashSet<Transform> Hit = new HashSet<Transform>();
            public bool Missed;
        }

        public float SpreadForShot(int shotIndex)
        {
            float spread = Spread + Mathf.Max(0f, SpreadPerShot) * shotIndex;
            return Mathf.Max(0f, MaxSpread > 0f ? Mathf.Min(spread, Mathf.Max(MaxSpread, Spread)) : spread);
        }

        /// <summary>
        /// Fires one shot (all its pellets) at the target, rolling Hit Chance with the owner's
        /// modifiers. Pass a direction to skip the aim and miss roll (e.g. along a laser sight).
        /// </summary>
        public ShotResult FireShot(EmeraldAbilityObject ability, GameObject owner, Transform attackTransform,
            Transform target, int shotIndex, DemonHitModules modules, Vector3? forcedDirection = null,
            Action<RaycastHit> onHit = null)
        {
            ShotResult result = new ShotResult();

            Transform muzzle = attackTransform != null ? attackTransform : owner.transform;
            Vector3 origin = DemonHit.Muzzle(owner, attackTransform);
            result.Origin = origin;

            PlayFireEffects(origin, muzzle.rotation);

            Vector3 aim;
            if (forcedDirection.HasValue)
            {
                aim = forcedDirection.Value.normalized;
            }
            else
            {
                aim = AimDirection(owner, muzzle, origin, target, out float targetDistance);

                CombatModifierValues mods = EmeraldCombatModifiers.ValuesOf(owner);
                float chance = EmeraldCombatModifiers.HitChanceFor(owner, HitChance);
                if (!DemonHit.Roll(chance))
                {
                    result.Missed = true;
                    aim = DemonHit.MissDirection(origin, aim, targetDistance, MissDistance, mods.MissDistanceMultiplier);
                }
            }

            int pellets = Mathf.Max(1, PelletsPerShot);
            float spread = pellets > 1 ? SpreadForShot(shotIndex) : 0f;

            for (int pellet = 0; pellet < pellets; pellet++)
            {
                Vector3 direction = pellets > 1 ? DemonHit.Spread(aim, spread, SpreadBias) : aim;
                HashSet<Transform> damaged = new HashSet<Transform>();

                Vector3 end = DemonHit.Ray(owner, origin, direction, MaxDistance, LayerMask, Pierces, HitTriggers, hit =>
                {
                    DemonFx.Impact(owner, hit, ImpactSound, ImpactEffect, ImpactEffectLifetime);
                    if (DemonHit.Apply(ability, owner, hit.collider.gameObject, direction, modules, damaged))
                    {
                        Transform root = EmeraldBridge.TargetRoot(hit.collider.gameObject);
                        if (root != null) result.Hit.Add(root);
                    }

                    onHit?.Invoke(hit);
                });

                result.Ends.Add(end);

                if (UseLineRenderer)
                {
                    HitscanTracer.Show(origin, end, Duration, LineMaterial, Color, Width, TextureMode, TextureAlign);
                }
            }

            return result;
        }

        public static Vector3 AimDirection(GameObject owner, Transform muzzle, Vector3 origin, Transform target, out float distance)
        {
            distance = 10f;
            if (target == null) return muzzle.forward;

            Vector3 direction = DemonHit.AimPoint(target) - origin;
            if (direction.sqrMagnitude < 0.0001f) return muzzle.forward;
            distance = direction.magnitude;

            // don't shoot behind the AI while it's still turning to face the target
            Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (Vector3.Angle(owner.transform.forward, flat) > 75f) return muzzle.forward;
            return direction.normalized;
        }

        public void PlayFireEffects(Vector3 position, Quaternion rotation)
        {
            if (MuzzleEffect != null) EmeraldObjectPool.SpawnEffect(MuzzleEffect, position, rotation, MuzzleEffectLifetime);
            if (FireSound != null) AudioSource.PlayClipAtPoint(FireSound, position, FireVolume);
        }
    }
}
