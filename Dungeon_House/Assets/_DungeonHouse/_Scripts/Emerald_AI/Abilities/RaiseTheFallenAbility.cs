// DEMON INCURSION: Raise the Fallen (Emerald AI ability).
// Brings dead allies near the caster back to life (with part of their health), using Emerald's
// own respawn reset, and points them at the caster's target. Builds on the Summon idea, but
// reuses bodies already on the ground, so kill the necromancer first.
// Create: Assets > Create > Emerald AI > Ability > Demon > Raise the Fallen
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Raise the Fallen Ability", menuName = "Emerald AI/Ability/Demon/Raise the Fallen")]
    public class RaiseTheFallenAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public RaiseData RaiseSettings = new RaiseData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Raised", Duration = 5f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            RaiseData data = RaiseSettings;
            EmeraldSystem caster = Owner.GetComponent<EmeraldSystem>();
            if (caster == null) return;

            List<EmeraldSystem> bodies = FindBodies(caster, data);
            if (bodies.Count == 0) return;

            DemonFx.Spawn(data.CastEffect, Owner.transform.position, Owner.transform.rotation, data.CastEffectSeconds);
            DemonFx.Sound(data.CastSounds, Owner.transform.position);

            // the revival runs on its own object, so killing the caster mid-cast doesn't leave bodies half-raised
            GameObject host = new GameObject("Raise the Fallen");
            host.AddComponent<DemonCoroutineHost>().StartCoroutine(this.Raise(host, caster, bodies));
        }

        private List<EmeraldSystem> FindBodies(EmeraldSystem caster, RaiseData data)
        {
            List<EmeraldSystem> bodies = new List<EmeraldSystem>();
            Vector3 center = caster.transform.position;

            foreach (EmeraldSystem ai in UnityEngine.Object.FindObjectsByType<EmeraldSystem>(FindObjectsSortMode.None))
            {
                if (ai == null || ai == caster || !ai.gameObject.activeInHierarchy) continue;
                if (!EmeraldBridge.IsDead(ai)) continue;
                if ((ai.transform.position - center).sqrMagnitude > data.Radius * data.Radius) continue;
                if (data.OnlySameFaction && ai.DetectionComponent.CurrentFaction != caster.DetectionComponent.CurrentFaction) continue;
                if (ai.GetComponent<RaisedMarker>() is RaisedMarker marker && marker.Times >= data.MaxTimesPerBody) continue;

                bodies.Add(ai);
            }

            bodies.Sort((a, b) => (a.transform.position - center).sqrMagnitude.CompareTo((b.transform.position - center).sqrMagnitude));
            if (data.MaxRaised > 0 && bodies.Count > data.MaxRaised) bodies.RemoveRange(data.MaxRaised, bodies.Count - data.MaxRaised);
            return bodies;
        }

        private IEnumerator Raise(GameObject host, EmeraldSystem caster, List<EmeraldSystem> bodies)
        {
            RaiseData data = RaiseSettings;

            foreach (EmeraldSystem body in bodies)
            {
                DemonFx.Spawn(data.RaiseEffect, body.transform.position, Quaternion.identity, data.RaiseDelay + data.RaiseEffectSeconds);
            }

            yield return new WaitForSeconds(data.RaiseDelay);

            Transform target = caster != null ? caster.CombatTarget : null;

            foreach (EmeraldSystem body in bodies)
            {
                if (body == null || !EmeraldBridge.IsDead(body) || !body.gameObject.activeInHierarchy) continue;

                // Emerald resets a dead AI when it is enabled again (its respawn/pooling path)
                body.gameObject.SetActive(false);
                body.gameObject.SetActive(true);

                EmeraldHealth health = body.HealthComponent;
                if (health != null)
                {
                    int max = health.StartingHealth;
                    EmeraldAPI.Health.UpdateHealth(body, max, Mathf.Max(1, Mathf.RoundToInt(max * data.HealthPercent / 100f)));
                }

                RaisedMarker marker = body.GetComponent<RaisedMarker>();
                if (marker == null) marker = body.gameObject.AddComponent<RaisedMarker>();
                marker.Times++;

                DemonFx.Sound(data.RaiseSounds, body.transform.position);
                EffectSettings.ApplyTo(body.gameObject, caster != null ? caster.gameObject : null);

                if (data.AttackCastersTarget && target != null) EmeraldAPI.Combat.OverrideCombatTarget(body, target);
            }

            UnityEngine.Object.Destroy(host);
        }
    }

    [Serializable]
    public class RaiseData
    {
        [Tooltip("Dead allies within this many metres can be raised")]
        public float Radius = 12f;
        [Tooltip("Most bodies raised per cast (closest first). 0 = all")]
        public int MaxRaised = 2;
        [Tooltip("Only raise AIs of the caster's own faction")]
        public bool OnlySameFaction = true;
        [Tooltip("How many times the same body can be raised")]
        public int MaxTimesPerBody = 1;
        [Tooltip("Seconds between the cast and the bodies getting up")]
        public float RaiseDelay = 1.2f;
        [Tooltip("Health they come back with, in percent")]
        [Range(1f, 100f)] public float HealthPercent = 50f;
        [Tooltip("Raised AIs attack the caster's target")]
        public bool AttackCastersTarget = true;

        [Header("Effects")]
        public GameObject CastEffect;
        public float CastEffectSeconds = 2f;
        public List<AudioClip> CastSounds = new List<AudioClip>();
        [Tooltip("Spawned on each body while it rises")]
        public GameObject RaiseEffect;
        public float RaiseEffectSeconds = 1.5f;
        public List<AudioClip> RaiseSounds = new List<AudioClip>();
    }

    /// <summary>Counts how many times a body was raised.</summary>
    [AddComponentMenu("")]
    public class RaisedMarker : MonoBehaviour
    {
        public int Times;
    }
}
