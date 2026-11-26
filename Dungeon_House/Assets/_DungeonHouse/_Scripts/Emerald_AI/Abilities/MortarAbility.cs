// DEMON INCURSION: Mortar with Ground Marker (Emerald AI ability).
// Lobs shells at where the target is (or is heading). A pulsing circle marks each landing
// spot until the shell arrives, so the player can step out. Blast damage drops toward the edge.
// Create: Assets > Create > Emerald AI > Ability > Demon > Mortar
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Mortar Ability", menuName = "Emerald AI/Ability/Demon/Mortar")]
    public class MortarAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public MortarData MortarSettings = new MortarData();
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
            if (runner != null) runner.StartCoroutine(this.Barrage(Owner, AttackTransform));
        }

        private IEnumerator Barrage(GameObject owner, Transform attackTransform)
        {
            MortarData data = MortarSettings;
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) yield break;

            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            CombatModifierValues mods = EmeraldCombatModifiers.ValuesOf(owner);
            int shells = Mathf.Max(1, data.Shells + mods.ExtraShots);
            float between = data.TimeBetweenShells * Mathf.Max(0f, mods.TimeBetweenShotsMultiplier);

            for (int i = 0; i < shells; i++)
            {
                if (owner == null || target == null || !DemonHit.CanAct(emerald)) yield break;

                Vector3 muzzle = DemonHit.Muzzle(owner, attackTransform);
                DemonFx.Spawn(data.LaunchEffect, muzzle, attackTransform != null ? attackTransform.rotation : owner.transform.rotation, data.LaunchEffectSeconds);
                DemonFx.Sound(data.LaunchSounds, muzzle);

                Vector3 point = target.position;
                if (data.LeadTarget) point += MortarUtil.Velocity(target) * data.FlightTime * data.LeadAmount;

                // the first shell can be exact; the rest scatter (more with worse accuracy)
                float scatter = i == 0 && data.FirstShellExact ? 0f : data.Scatter * Mathf.Max(0f, mods.MissDistanceMultiplier);
                Vector2 offset = UnityEngine.Random.insideUnitCircle * scatter;
                point = DemonGroundMarker.GroundPoint(point + new Vector3(offset.x, 0f, offset.y));

                DemonDelayedBlast blast = DemonDelayedBlast.Spawn(point);
                blast.Ability = this;
                blast.Owner = owner;
                blast.Modules = new DemonHitModules(KnockbackSettings, StunnedSettings, SlowedSettings, DamageSettings);
                blast.Effect = EffectSettings;
                blast.Radius = data.BlastRadius;
                blast.EdgeDamage = data.EdgeDamage;
                blast.HostileOnly = !data.FriendlyFire;
                blast.ShellPrefab = data.ShellPrefab;
                blast.ShellFrom = muzzle;
                blast.ShellArcHeight = data.ArcHeight;
                blast.ExplosionEffect = data.ExplosionEffect;
                blast.ExplosionEffectSeconds = data.ExplosionEffectSeconds;
                blast.ExplosionSounds = data.ExplosionSounds;
                blast.Begin(data.FlightTime, data.Marker);

                if (between > 0f && i < shells - 1) yield return new WaitForSeconds(between);
            }
        }
    }

    [Serializable]
    public class MortarData
    {
        [Tooltip("Shells per attack")]
        public int Shells = 3;
        public float TimeBetweenShells = 0.35f;
        [Tooltip("Seconds from launch to impact (how long the warning circle shows)")]
        public float FlightTime = 1.6f;
        [Tooltip("Aim where the target is heading")]
        public bool LeadTarget = true;
        [Tooltip("1 = full prediction, 0.5 = half way")]
        [Range(0f, 1.5f)] public float LeadAmount = 0.7f;
        [Tooltip("Random spread of the landing spots, in metres")]
        public float Scatter = 2.5f;
        [Tooltip("First shell lands exactly on the aimed spot")]
        public bool FirstShellExact = true;

        [Header("Blast")]
        public float BlastRadius = 3.5f;
        [Tooltip("Damage at the edge of the blast (1 = full, 0.35 = 35%)")]
        [Range(0f, 1f)] public float EdgeDamage = 0.35f;
        [Tooltip("Also hurts the caster's allies")]
        public bool FriendlyFire = false;
        public DemonMarkerData Marker = new DemonMarkerData();

        [Header("Look")]
        [Tooltip("Optional shell model flying in an arc (no collider needed)")]
        public GameObject ShellPrefab;
        public float ArcHeight = 9f;
        public GameObject LaunchEffect;
        public float LaunchEffectSeconds = 1f;
        public List<AudioClip> LaunchSounds = new List<AudioClip>();
        public GameObject ExplosionEffect;
        public float ExplosionEffectSeconds = 3f;
        public List<AudioClip> ExplosionSounds = new List<AudioClip>();
    }

    internal static class MortarUtil
    {
        public static Vector3 Velocity(Transform target)
        {
            NavMeshAgent agent = target.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled) return Flat(agent.velocity);

            CharacterController controller = target.GetComponent<CharacterController>();
            if (controller != null && controller.enabled) return Flat(controller.velocity);

            Rigidbody body = target.GetComponent<Rigidbody>();
            if (body != null) return Flat(body.linearVelocity);

            return Vector3.zero;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
