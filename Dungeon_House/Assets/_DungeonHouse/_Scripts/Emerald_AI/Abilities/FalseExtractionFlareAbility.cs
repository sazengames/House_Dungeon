// DEMON INCURSION: False Extraction Flare (Emerald AI ability).
// Puts up a fake extraction signal (use your real extraction flare/beacon model so it looks
// right). When a hostile gets close, demons pour out of the ground around it and the flare
// dies. Puts "FalseExtraction" on the player when it's lit, so GC2 can show a map marker.
// Create: Assets > Create > Emerald AI > Ability > Demon > False Extraction Flare
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using EmeraldAI.Utility;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "False Extraction Flare Ability", menuName = "Emerald AI/Ability/Demon/False Extraction Flare")]
    public class FalseExtractionFlareAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public FalseFlareData FlareSettings = new FalseFlareData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "FalseExtraction", Duration = 60f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            FalseFlareData data = FlareSettings;
            if (data.FlarePrefab == null) return;

            Vector2 offset = UnityEngine.Random.insideUnitCircle.normalized * data.PlaceDistance;
            Vector3 point = Owner.transform.position + new Vector3(offset.x, 0f, offset.y);
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, 4f, NavMesh.AllAreas)) point = hit.position;

            GameObject flare = Instantiate(data.FlarePrefab, point, Quaternion.identity);
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);
            if (target != null) DemonEffects.Apply(target.gameObject, EffectSettings.EffectName, EffectSettings.Duration, flare);

            flare.AddComponent<DemonCoroutineHost>().StartCoroutine(this.Wait(flare, Owner, target));
        }

        private IEnumerator Wait(GameObject flare, GameObject owner, Transform target)
        {
            FalseFlareData data = FlareSettings;
            float elapsed = 0f;

            while (elapsed < data.Lifetime && flare != null)
            {
                foreach (Transform root in DemonHit.InRadius(owner, flare.transform.position, data.TriggerRadius, true))
                {
                    this.Spring(flare, root);
                    yield break;
                }

                elapsed += 0.2f;
                yield return new WaitForSeconds(0.2f);
            }

            if (target != null) DemonEffects.Remove(target.gameObject, EffectSettings.EffectName);
            if (flare != null) UnityEngine.Object.Destroy(flare);
        }

        private void Spring(GameObject flare, Transform victim)
        {
            FalseFlareData data = FlareSettings;
            Vector3 center = flare.transform.position;

            DemonFx.Spawn(data.SpringEffect, center, Quaternion.identity, 3f);
            DemonFx.Sound(data.SpringSounds, center);
            DemonEffects.Remove(victim.gameObject, EffectSettings.EffectName);

            int count = Mathf.Max(1, data.Ambushers);
            for (int i = 0; i < count && data.AmbushPrefabs.Count > 0; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                Vector3 point = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * data.AmbushRadius;
                if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;

                GameObject prefab = data.AmbushPrefabs[UnityEngine.Random.Range(0, data.AmbushPrefabs.Count)];
                if (prefab == null) continue;

                GameObject spawned = EmeraldObjectPool.Spawn(prefab, hit.position, Quaternion.LookRotation(center - hit.position));
                EmeraldSystem ai = spawned != null ? spawned.GetComponent<EmeraldSystem>() : null;
                if (ai != null) EmeraldAPI.Combat.OverrideCombatTarget(ai, victim);
                DemonFx.Spawn(data.AmbusherEffect, hit.position, Quaternion.identity, 2f);
            }

            UnityEngine.Object.Destroy(flare);
        }
    }

    [Serializable]
    public class FalseFlareData
    {
        [Tooltip("Your extraction flare / beacon model, so the fake looks real")]
        public GameObject FlarePrefab;
        [Tooltip("Placed this far from the caster")]
        public float PlaceDistance = 12f;
        [Tooltip("Seconds before the fake fizzles out")]
        public float Lifetime = 60f;
        [Tooltip("Sprung when a hostile comes this close")]
        public float TriggerRadius = 4f;
        public int Ambushers = 4;
        public float AmbushRadius = 5f;
        [Tooltip("Emerald AI prefabs that come out (one picked at random each)")]
        public List<GameObject> AmbushPrefabs = new List<GameObject>();
        public GameObject SpringEffect;
        public GameObject AmbusherEffect;
        public List<AudioClip> SpringSounds = new List<AudioClip>();
    }
}
