// DEMON INCURSION: Brood Eggs (Emerald AI ability).
// Lays eggs around itself. Each egg has health and can be shot; any egg still standing when
// the timer runs out hatches into an Emerald AI (from the list) that joins the fight.
// Create: Assets > Create > Emerald AI > Ability > Demon > Brood Eggs
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using EmeraldAI.Utility;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Brood Eggs Ability", menuName = "Emerald AI/Ability/Demon/Brood Eggs")]
    public class BroodEggsAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public BroodData BroodSettings = new BroodData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            BroodData data = BroodSettings;
            if (data.HatchPrefabs.Count == 0) return;

            EmeraldSystem caster = Owner.GetComponent<EmeraldSystem>();
            int count = Mathf.Max(1, data.Eggs);

            for (int i = 0; i < count; i++)
            {
                float angle = (i + UnityEngine.Random.value * 0.5f) * Mathf.PI * 2f / count;
                Vector3 point = Owner.transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * data.Radius;
                if (NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, NavMesh.AllAreas)) point = hit.position;

                GameObject egg = data.EggPrefab != null
                    ? Instantiate(data.EggPrefab, point, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f))
                    : MakeDefaultEgg(point, data.EggRadius);

                DemonDestructible destructible = egg.GetComponent<DemonDestructible>();
                if (destructible == null) destructible = egg.AddComponent<DemonDestructible>();
                destructible.Setup(data.EggHealth);
                destructible.DestroyEffect = data.BreakEffect;
                destructible.DestroySounds = data.BreakSounds;
                DemonDestructible.EnsureCollider(egg, data.EggRadius);

                destructible.StartCoroutine(Hatch(destructible, data, caster));
            }

            DemonFx.Sound(data.LaySounds, Owner.transform.position);
        }

        private static IEnumerator Hatch(DemonDestructible egg, BroodData data, EmeraldSystem caster)
        {
            yield return new WaitForSeconds(data.HatchTime + UnityEngine.Random.Range(0f, data.HatchTimeRandom));
            if (egg == null || egg.Broken) yield break;

            Vector3 position = egg.transform.position;
            GameObject prefab = data.HatchPrefabs[UnityEngine.Random.Range(0, data.HatchPrefabs.Count)];
            if (prefab != null)
            {
                GameObject spawned = EmeraldObjectPool.Spawn(prefab, position, egg.transform.rotation);
                EmeraldSystem hatchling = spawned != null ? spawned.GetComponent<EmeraldSystem>() : null;

                Transform target = caster != null ? caster.CombatTarget : null;
                if (hatchling != null && target != null) EmeraldAPI.Combat.OverrideCombatTarget(hatchling, target);
            }

            DemonFx.Spawn(data.HatchEffect, position, Quaternion.identity, 2f);
            DemonFx.Sound(data.HatchSounds, position);
            UnityEngine.Object.Destroy(egg.gameObject);
        }

        private static GameObject MakeDefaultEgg(Vector3 point, float radius)
        {
            GameObject egg = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            egg.name = "Demon Egg";
            egg.transform.position = point + Vector3.up * radius;
            egg.transform.localScale = new Vector3(radius * 1.6f, radius * 2.2f, radius * 1.6f);
            return egg;
        }
    }

    [Serializable]
    public class BroodData
    {
        public int Eggs = 3;
        [Tooltip("Eggs are laid in a ring this far from the AI")]
        public float Radius = 2f;
        [Tooltip("Egg model (needs no script). Empty = a plain sphere")]
        public GameObject EggPrefab;
        [Tooltip("Collider size if the egg model has none")]
        public float EggRadius = 0.35f;
        public int EggHealth = 25;
        [Tooltip("Seconds before an egg hatches")]
        public float HatchTime = 6f;
        [Tooltip("Up to this many extra random seconds per egg")]
        public float HatchTimeRandom = 1.5f;
        [Tooltip("Emerald AI prefabs that hatch (one picked at random per egg)")]
        public List<GameObject> HatchPrefabs = new List<GameObject>();
        public GameObject HatchEffect;
        public GameObject BreakEffect;
        public List<AudioClip> LaySounds = new List<AudioClip>();
        public List<AudioClip> HatchSounds = new List<AudioClip>();
        public List<AudioClip> BreakSounds = new List<AudioClip>();
    }
}
