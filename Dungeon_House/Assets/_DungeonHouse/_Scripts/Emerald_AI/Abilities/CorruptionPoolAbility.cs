// DEMON INCURSION: Corruption Pool (Emerald AI ability).
// Leaves a pool on the ground (under the target, the caster, or between them) that hurts and
// slows everything hostile standing in it, tick after tick, and marks it "Corrupted". The pool
// keeps going even if the caster dies. A warning circle shows first.
// Create: Assets > Create > Emerald AI > Ability > Demon > Corruption Pool
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Corruption Pool Ability", menuName = "Emerald AI/Ability/Demon/Corruption Pool")]
    public class CorruptionPoolAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public CorruptionPoolData PoolSettings = new CorruptionPoolData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Corrupted", Duration = 1f };
        public AbilityData.SlowedData SlowedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            CorruptionPoolData data = PoolSettings;
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);

            Vector3 position = Owner.transform.position;
            if (target != null && data.SpawnAt == CorruptionPoolData.Places.Target) position = target.position;
            if (target != null && data.SpawnAt == CorruptionPoolData.Places.BetweenSelfAndTarget)
                position = Vector3.Lerp(Owner.transform.position, target.position, 0.5f);

            Vector2 scatter = UnityEngine.Random.insideUnitCircle * data.Scatter;
            position = DemonGroundMarker.GroundPoint(position + new Vector3(scatter.x, 0f, scatter.y));

            MonoBehaviour runner = DemonHit.Runner(Owner);
            if (runner != null) runner.StartCoroutine(this.Create(Owner, position));
        }

        private IEnumerator Create(GameObject owner, Vector3 position)
        {
            CorruptionPoolData data = PoolSettings;

            if (data.Delay > 0f)
            {
                DemonGroundMarker.Show(position, data.Radius, data.Delay, data.Marker);
                yield return new WaitForSeconds(data.Delay);
            }

            DemonFx.Spawn(data.PoolEffect, position, Quaternion.identity, data.Duration + data.PoolEffectLinger);
            DemonFx.Sound(data.SpawnSounds, position);

            DemonHazardZone zone = DemonHazardZone.Spawn(position, data.Radius, data.Duration, data.TickRate);
            zone.Ability = this;
            zone.Owner = owner;
            zone.Modules = new DemonHitModules(null, null, SlowedSettings, DamageSettings);
            zone.Effect = EffectSettings;
            zone.HostileOnly = data.HostileOnly;
            zone.Begin();
        }
    }

    [Serializable]
    public class CorruptionPoolData
    {
        public enum Places { Target, Self, BetweenSelfAndTarget }

        [Tooltip("Where the pool appears")]
        public Places SpawnAt = Places.Target;
        [Tooltip("Random offset from that spot, in metres")]
        public float Scatter = 0.5f;
        [Tooltip("Seconds the warning circle shows before the pool starts hurting")]
        public float Delay = 0.6f;
        public float Radius = 3f;
        [Tooltip("Seconds the pool lasts")]
        public float Duration = 8f;
        [Tooltip("Seconds between damage ticks. Each tick deals the Damage module's damage")]
        public float TickRate = 0.5f;
        [Tooltip("Only hurts the caster's enemies")]
        public bool HostileOnly = true;
        public DemonMarkerData Marker = new DemonMarkerData { Color = new Color(0.5f, 0.1f, 0.8f, 0.8f) };
        [Tooltip("The pool's look (decal, particles). Removed when the pool ends")]
        public GameObject PoolEffect;
        public float PoolEffectLinger = 0.5f;
        public List<AudioClip> SpawnSounds = new List<AudioClip>();
    }
}
