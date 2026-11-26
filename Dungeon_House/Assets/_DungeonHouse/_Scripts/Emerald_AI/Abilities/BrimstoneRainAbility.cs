// DEMON INCURSION: Brimstone Rain (Emerald AI ability).
// Burning rocks fall at random spots around the target over a few seconds, each with its own
// warning circle. Keep moving.
// Create: Assets > Create > Emerald AI > Ability > Demon > Brimstone Rain
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Brimstone Rain Ability", menuName = "Emerald AI/Ability/Demon/Brimstone Rain")]
    public class BrimstoneRainAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public BrimstoneData RainSettings = new BrimstoneData();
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
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) return;

            // runs on its own object so the rain keeps falling if the caster dies
            GameObject host = new GameObject("Brimstone Rain");
            host.AddComponent<DemonCoroutineHost>().StartCoroutine(this.Rain(host, Owner, target));
        }

        private IEnumerator Rain(GameObject host, GameObject owner, Transform target)
        {
            BrimstoneData data = RainSettings;
            Vector3 center = target.position;
            int count = Mathf.Max(1, data.Impacts);
            float between = count > 1 ? data.Duration / (count - 1) : 0f;

            DemonFx.Sound(data.CastSounds, owner != null ? owner.transform.position : center);

            for (int i = 0; i < count; i++)
            {
                if (target != null && data.FollowTarget) center = target.position;

                Vector3 point = center;
                if (i >= data.ExactImpacts)
                {
                    Vector2 offset = UnityEngine.Random.insideUnitCircle * data.Radius;
                    point += new Vector3(offset.x, 0f, offset.y);
                }

                point = DemonGroundMarker.GroundPoint(point);

                DemonDelayedBlast blast = DemonDelayedBlast.Spawn(point);
                blast.Ability = this;
                blast.Owner = owner;
                blast.Modules = new DemonHitModules(KnockbackSettings, StunnedSettings, SlowedSettings, DamageSettings);
                blast.Effect = EffectSettings;
                blast.Radius = data.ImpactRadius;
                blast.EdgeDamage = data.EdgeDamage;
                blast.HostileOnly = true;
                blast.ShellPrefab = data.RockPrefab;
                blast.ShellFrom = point + Vector3.up * data.FallHeight + UnityEngine.Random.insideUnitSphere * 2f;
                blast.ShellArcHeight = 0f;
                blast.ExplosionEffect = data.ImpactEffect;
                blast.ExplosionEffectSeconds = data.ImpactEffectSeconds;
                blast.ExplosionSounds = data.ImpactSounds;
                blast.Begin(data.WarningTime, data.Marker);

                if (between > 0f && i < count - 1) yield return new WaitForSeconds(between);
            }

            UnityEngine.Object.Destroy(host, data.WarningTime + 0.5f);
        }
    }

    [Serializable]
    public class BrimstoneData
    {
        [Tooltip("Rocks per cast")]
        public int Impacts = 8;
        [Tooltip("Seconds over which the rocks fall")]
        public float Duration = 3f;
        [Tooltip("Rocks land within this many metres of the target")]
        public float Radius = 6f;
        [Tooltip("The first rocks aim right at the target")]
        public int ExactImpacts = 1;
        [Tooltip("Keep centring on the target as it moves")]
        public bool FollowTarget = true;
        [Tooltip("Seconds between the warning circle and the impact")]
        public float WarningTime = 1.1f;
        public float ImpactRadius = 2f;
        [Range(0f, 1f)] public float EdgeDamage = 0.4f;
        public DemonMarkerData Marker = new DemonMarkerData { Color = new Color(1f, 0.45f, 0.05f, 0.85f) };
        [Tooltip("Optional falling rock model")]
        public GameObject RockPrefab;
        public float FallHeight = 14f;
        public GameObject ImpactEffect;
        public float ImpactEffectSeconds = 3f;
        public List<AudioClip> ImpactSounds = new List<AudioClip>();
        public List<AudioClip> CastSounds = new List<AudioClip>();
    }
}
