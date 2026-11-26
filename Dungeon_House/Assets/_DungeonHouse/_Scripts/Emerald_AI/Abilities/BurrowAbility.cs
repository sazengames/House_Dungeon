// DEMON INCURSION: Burrow (Emerald AI ability).
// Digs into the ground (can't be hurt), travels under the floor toward the target with a dust
// trail, then a warning circle appears and it erupts out of the ground, hitting everything there.
// Create: Assets > Create > Emerald AI > Ability > Demon > Burrow
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Burrow Ability", menuName = "Emerald AI/Ability/Demon/Burrow")]
    public class BurrowAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public BurrowData BurrowSettings = new BurrowData();
        public DemonEffectData EffectSettings = new DemonEffectData();
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.StunnedData StunnedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            EmeraldSystem emerald = Owner.GetComponent<EmeraldSystem>();
            if (emerald != null) emerald.StartCoroutine(this.Dig(emerald));
        }

        private IEnumerator Dig(EmeraldSystem emerald)
        {
            BurrowData data = BurrowSettings;
            GameObject owner = emerald.gameObject;
            Transform target = emerald.CombatTarget;
            if (target == null) yield break;

            const string source = "Burrow";
            DemonFx.Spawn(data.DigEffect, owner.transform.position, Quaternion.identity, 2f);
            DemonFx.Sound(data.DigSounds, owner.transform.position);

            DemonVisibility.Set(owner, false);
            EmeraldCombatModifiers.Get(owner, true).AddTimed(
                EmeraldCombatModifiers.Single(CombatModifierStat.DamageTakenMultiplier, 0f), data.MaxTravelTime + data.EruptWarning + 1f, source);

            NavMeshAgent agent = emerald.m_NavMeshAgent;
            bool usedAgent = agent != null && agent.enabled && agent.isOnNavMesh;
            if (usedAgent) { agent.isStopped = true; agent.updatePosition = false; }

            // travel underground
            float elapsed = 0f;
            GameObject dust = DemonFx.Spawn(data.TrailEffect, owner.transform.position, Quaternion.identity, data.MaxTravelTime + 1f);
            while (elapsed < data.MaxTravelTime && target != null)
            {
                Vector3 to = target.position - owner.transform.position;
                to.y = 0f;
                if (to.magnitude <= 0.5f) break;

                owner.transform.position += to.normalized * Mathf.Min(data.TravelSpeed * Time.deltaTime, to.magnitude);
                if (dust != null) dust.transform.position = DemonGroundMarker.GroundPoint(owner.transform.position);

                elapsed += Time.deltaTime;
                yield return null;
            }

            Vector3 spot = owner.transform.position;
            if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 3f, NavMesh.AllAreas)) spot = hit.position;

            // warning, then erupt
            DemonGroundMarker.Show(spot, data.EruptRadius, data.EruptWarning, data.Marker);
            yield return new WaitForSeconds(data.EruptWarning);

            owner.transform.position = spot;
            if (usedAgent && agent != null)
            {
                agent.Warp(spot);
                agent.updatePosition = true;
                agent.isStopped = false;
            }

            DemonVisibility.Set(owner, true);
            EmeraldCombatModifiers.Get(owner, true).RemoveTimed(source);

            DemonFx.Spawn(data.EruptEffect, spot, Quaternion.identity, 2f);
            DemonFx.Sound(data.EruptSounds, spot);

            List<Transform> struck = DemonHit.Explode(this, owner, spot, data.EruptRadius,
                new DemonHitModules(KnockbackSettings, StunnedSettings, null, DamageSettings), true, data.EdgeDamage);
            foreach (Transform root in struck) EffectSettings.ApplyTo(root.gameObject, owner);
        }
    }

    [Serializable]
    public class BurrowData
    {
        public float TravelSpeed = 7f;
        [Tooltip("Longest time underground, in seconds")]
        public float MaxTravelTime = 3f;
        [Tooltip("Seconds of warning circle before it bursts out")]
        public float EruptWarning = 0.8f;
        public float EruptRadius = 2.5f;
        [Range(0f, 1f)] public float EdgeDamage = 0.5f;
        public DemonMarkerData Marker = new DemonMarkerData { Color = new Color(0.8f, 0.6f, 0.3f, 0.9f) };
        public GameObject DigEffect;
        [Tooltip("Follows it along the ground while it travels (dust, cracks)")]
        public GameObject TrailEffect;
        public GameObject EruptEffect;
        public List<AudioClip> DigSounds = new List<AudioClip>();
        public List<AudioClip> EruptSounds = new List<AudioClip>();
    }
}
