// DEMON INCURSION: Carrion Swarm (Emerald AI ability).
// Releases a fly swarm that chases the target for a while, biting everything hostile inside
// it and putting "Swarmed" on it (use in GC2 to blur or block vision). The swarm can be shot.
// Create: Assets > Create > Emerald AI > Ability > Demon > Carrion Swarm
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Carrion Swarm Ability", menuName = "Emerald AI/Ability/Demon/Carrion Swarm")]
    public class CarrionSwarmAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public CarrionSwarmData SwarmSettings = new CarrionSwarmData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Swarmed", Duration = 1f };
        public AbilityData.SlowedData SlowedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            CarrionSwarmData data = SwarmSettings;
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) return;

            Vector3 start = DemonHit.Muzzle(Owner, AttackTransform);
            GameObject swarm = data.SwarmPrefab != null ? Instantiate(data.SwarmPrefab, start, Quaternion.identity) : new GameObject("Carrion Swarm");
            swarm.transform.position = start;

            if (data.Health > 0)
            {
                DemonDestructible destructible = swarm.AddComponent<DemonDestructible>();
                destructible.Setup(data.Health);
                destructible.DestroyEffect = data.DieEffect;
                // a small solid core so gun raycasts (which skip triggers) can hit it
                DemonDestructible.EnsureCollider(swarm, 0.4f);
            }

            DemonFx.Sound(data.ReleaseSounds, start);
            swarm.AddComponent<DemonCoroutineHost>().StartCoroutine(this.Chase(swarm, Owner, target));
        }

        private IEnumerator Chase(GameObject swarm, GameObject owner, Transform target)
        {
            CarrionSwarmData data = SwarmSettings;
            DemonHitModules modules = new DemonHitModules(null, null, SlowedSettings, DamageSettings);
            AudioSource buzz = DemonConeUtil.StartLoop(data.BuzzLoop, swarm.transform);

            float elapsed = 0f;
            float nextTick = 0f;
            while (elapsed < data.Duration && swarm != null)
            {
                if (target != null)
                {
                    Vector3 goal = DemonHit.AimPoint(target);
                    swarm.transform.position = Vector3.MoveTowards(swarm.transform.position, goal, data.Speed * Time.deltaTime)
                                               + UnityEngine.Random.insideUnitSphere * (data.Jitter * Time.deltaTime);
                }

                if (elapsed >= nextTick)
                {
                    nextTick += Mathf.Max(0.1f, data.TickRate);
                    foreach (Transform root in DemonHit.InRadius(owner, swarm.transform.position, data.Radius, true))
                    {
                        DemonHit.Apply(this, owner, root.gameObject, root.position - swarm.transform.position, modules, null, 1f, null, false);
                        DemonEffects.Apply(root.gameObject, EffectSettings.EffectName, data.TickRate + EffectSettings.Duration, owner);
                    }
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (buzz != null) UnityEngine.Object.Destroy(buzz.gameObject);
            if (swarm != null)
            {
                DemonFx.Spawn(data.DieEffect, swarm.transform.position, Quaternion.identity, 2f);
                UnityEngine.Object.Destroy(swarm);
            }
        }
    }

    [Serializable]
    public class CarrionSwarmData
    {
        [Tooltip("Seconds the swarm lives")]
        public float Duration = 8f;
        [Tooltip("How fast it chases, metres per second (a bit slower than a sprint lets you outrun it)")]
        public float Speed = 4.5f;
        public float Jitter = 3f;
        [Tooltip("Bite radius")]
        public float Radius = 1.6f;
        public float TickRate = 0.5f;
        [Tooltip("Health so it can be shot. 0 = can't be hurt")]
        public int Health = 15;
        [Tooltip("The swarm's look (particles). Empty = invisible (sounds and effects only)")]
        public GameObject SwarmPrefab;
        public GameObject DieEffect;
        public AudioClip BuzzLoop;
        public List<AudioClip> ReleaseSounds = new List<AudioClip>();
    }
}
