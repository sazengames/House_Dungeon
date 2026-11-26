// DEMON INCURSION: Gravity Well (Emerald AI ability).
// Opens a well at the target's feet that drags everything hostile nearby toward its centre
// for a few seconds, then detonates. Run outward the whole time.
// Create: Assets > Create > Emerald AI > Ability > Demon > Gravity Well
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Gravity Well Ability", menuName = "Emerald AI/Ability/Demon/Gravity Well")]
    public class GravityWellAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public GravityWellData WellSettings = new GravityWellData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Pulled", Duration = 0.5f };
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.StunnedData StunnedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) return;

            Vector3 center = DemonGroundMarker.GroundPoint(target.position);
            GameObject host = new GameObject("Gravity Well");
            host.transform.position = center;
            host.AddComponent<DemonCoroutineHost>().StartCoroutine(this.Pull(host, Owner, center));
        }

        private IEnumerator Pull(GameObject host, GameObject owner, Vector3 center)
        {
            GravityWellData data = WellSettings;
            MonoBehaviour runner = host.GetComponent<DemonCoroutineHost>();

            DemonFx.Spawn(data.WellEffect, center, Quaternion.identity, data.PullTime + 0.5f);
            DemonFx.Sound(data.OpenSounds, center);
            DemonGroundMarker.Show(center, data.PullRadius, data.PullTime, data.Marker);

            float elapsed = 0f;
            while (elapsed < data.PullTime)
            {
                foreach (Transform root in DemonHit.InRadius(owner, center, data.PullRadius, true))
                {
                    Vector3 to = center - root.position;
                    to.y = 0f;
                    float distance = to.magnitude;
                    if (distance < 0.3f) continue;

                    // stronger near the middle
                    float strength = data.PullStrength * Mathf.Lerp(1.5f, 0.5f, distance / data.PullRadius);
                    DemonHit.MoveCharacter(root, to.normalized * Mathf.Min(distance, strength * Time.deltaTime));
                    DemonEffects.Apply(root.gameObject, EffectSettings.EffectName, EffectSettings.Duration, owner);
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            DemonFx.Spawn(data.BlastEffect, center, Quaternion.identity, 3f);
            DemonFx.Sound(data.BlastSounds, center);
            DemonHit.Explode(this, owner, center, data.BlastRadius,
                new DemonHitModules(KnockbackSettings, StunnedSettings, null, DamageSettings), true, data.EdgeDamage, runner);

            UnityEngine.Object.Destroy(host, 2f);
        }
    }

    [Serializable]
    public class GravityWellData
    {
        public float PullRadius = 8f;
        [Tooltip("Pull speed in metres per second (walking at about this speed outward holds you in place)")]
        public float PullStrength = 3.5f;
        [Tooltip("Seconds of pulling before it detonates")]
        public float PullTime = 2.5f;
        public float BlastRadius = 3f;
        [Range(0f, 1f)] public float EdgeDamage = 0.4f;
        public DemonMarkerData Marker = new DemonMarkerData { Color = new Color(0.4f, 0.2f, 1f, 0.8f) };
        public GameObject WellEffect;
        public GameObject BlastEffect;
        public List<AudioClip> OpenSounds = new List<AudioClip>();
        public List<AudioClip> BlastSounds = new List<AudioClip>();
    }
}
