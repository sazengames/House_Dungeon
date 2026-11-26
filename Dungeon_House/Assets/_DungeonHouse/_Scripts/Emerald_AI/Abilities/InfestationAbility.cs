// DEMON INCURSION: Infestation.
// Infested AIs burst into small crawlers when they die.
//  - Ability "Infestation": infests the caster and nearby allies (for a while, or for good).
//  - Component "Emerald Infested": put it on an AI prefab to make it always infested.
// Create: Assets > Create > Emerald AI > Ability > Demon > Infestation
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using EmeraldAI.Utility;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Infestation Ability", menuName = "Emerald AI/Ability/Demon/Infestation")]
    public class InfestationAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public InfestationData InfestSettings = new InfestationData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            InfestationData data = InfestSettings;
            if (data.Crawlers.CrawlerPrefabs.Count == 0) return;

            DemonFx.Spawn(data.CastEffect, Owner.transform.position, Quaternion.identity, 2f);
            DemonFx.Sound(data.CastSounds, Owner.transform.position);

            int infested = 0;
            foreach (Transform root in DemonHit.InRadius(Owner, Owner.transform.position, data.Radius, false, true))
            {
                if (data.MaxInfested > 0 && infested >= data.MaxInfested) break;
                if (!DemonHit.IsFriendly(Owner, root)) continue;

                EmeraldSystem ai = root.GetComponent<EmeraldSystem>();
                if (ai == null || EmeraldBridge.IsDead(ai)) continue;

                EmeraldInfested infestation = ai.GetComponent<EmeraldInfested>();
                if (infestation == null) infestation = ai.gameObject.AddComponent<EmeraldInfested>();
                infestation.Infest(data.Crawlers, data.Duration);
                DemonFx.Spawn(data.InfestedEffect, ai.transform.position, ai.transform.rotation, data.Duration > 0f ? data.Duration : 600f, ai.transform);
                infested++;
            }
        }
    }

    [Serializable]
    public class InfestationData
    {
        public float Radius = 8f;
        [Tooltip("Most AIs infested per cast (caster included). 0 = all in range")]
        public int MaxInfested = 4;
        [Tooltip("Seconds the infestation lasts. 0 = until they die")]
        public float Duration = 0f;
        public CrawlerData Crawlers = new CrawlerData();
        public GameObject CastEffect;
        [Tooltip("Attached to infested AIs (pulsing boils)")]
        public GameObject InfestedEffect;
        public List<AudioClip> CastSounds = new List<AudioClip>();
    }

    [Serializable]
    public class CrawlerData
    {
        [Tooltip("Crawlers that burst out on death")]
        public int Count = 3;
        [Tooltip("Small Emerald AI prefabs (one picked at random each)")]
        public List<GameObject> CrawlerPrefabs = new List<GameObject>();
        public float BurstRadius = 1.2f;
        public GameObject BurstEffect;
        public List<AudioClip> BurstSounds = new List<AudioClip>();
    }

    [AddComponentMenu("Game Creator/Emerald AI/Emerald Infested")]
    [DisallowMultipleComponent]
    public class EmeraldInfested : MonoBehaviour
    {
        [Tooltip("Set here to make this AI always infested")]
        [SerializeField] private CrawlerData m_Crawlers = new CrawlerData();
        [SerializeField] private bool m_InfestedFromStart = true;

        private EmeraldSystem m_Emerald;
        private bool m_Active;
        private float m_Until = float.MaxValue;

        private void OnEnable()
        {
            this.m_Emerald = this.GetComponent<EmeraldSystem>();
            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null)
            {
                this.m_Emerald.HealthComponent.OnDeath -= this.OnDeath;
                this.m_Emerald.HealthComponent.OnDeath += this.OnDeath;
            }

            this.m_Active = this.m_InfestedFromStart && this.m_Crawlers.CrawlerPrefabs.Count > 0;
            this.m_Until = float.MaxValue;
        }

        private void OnDisable()
        {
            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null)
                this.m_Emerald.HealthComponent.OnDeath -= this.OnDeath;
        }

        public void Infest(CrawlerData crawlers, float seconds)
        {
            this.m_Crawlers = crawlers;
            this.m_Active = true;
            this.m_Until = seconds > 0f ? Time.time + seconds : float.MaxValue;
        }

        private void OnDeath()
        {
            if (!this.m_Active || Time.time > this.m_Until) return;
            this.m_Active = false;

            Vector3 center = this.transform.position;
            DemonFx.Spawn(this.m_Crawlers.BurstEffect, center + Vector3.up * 0.5f, Quaternion.identity, 2f);
            DemonFx.Sound(this.m_Crawlers.BurstSounds, center);

            Transform killer = this.m_Emerald != null ? this.m_Emerald.CombatComponent.LastAttacker : null;
            for (int i = 0; i < this.m_Crawlers.Count && this.m_Crawlers.CrawlerPrefabs.Count > 0; i++)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * this.m_Crawlers.BurstRadius;
                Vector3 point = center + new Vector3(offset.x, 0f, offset.y);
                if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;

                GameObject prefab = this.m_Crawlers.CrawlerPrefabs[UnityEngine.Random.Range(0, this.m_Crawlers.CrawlerPrefabs.Count)];
                if (prefab == null) continue;

                GameObject spawned = EmeraldObjectPool.Spawn(prefab, hit.position, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
                EmeraldSystem crawler = spawned != null ? spawned.GetComponent<EmeraldSystem>() : null;
                if (crawler != null && killer != null) EmeraldAPI.Combat.OverrideCombatTarget(crawler, killer);
            }
        }
    }
}
