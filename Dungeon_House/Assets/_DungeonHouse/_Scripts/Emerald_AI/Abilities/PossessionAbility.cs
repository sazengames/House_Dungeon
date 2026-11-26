// DEMON INCURSION: Possession (Emerald AI ability).
// The caster dives into the weakest nearby ally: the caster vanishes (and can't be hurt), the
// host gets much stronger and faster. When it ends, or the host dies, the caster bursts back
// out next to the host (stunned for a moment if the host was killed).
// Create: Assets > Create > Emerald AI > Ability > Demon > Possession
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Possession Ability", menuName = "Emerald AI/Ability/Demon/Possession")]
    public class PossessionAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public PossessionData PossessSettings = new PossessionData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Possessed", Duration = 10f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            EmeraldSystem caster = Owner.GetComponent<EmeraldSystem>();
            if (caster == null) return;

            EmeraldSystem host = this.FindHost(caster);
            if (host == null) return;

            caster.StartCoroutine(this.Possess(caster, host));
        }

        private EmeraldSystem FindHost(EmeraldSystem caster)
        {
            PossessionData data = PossessSettings;
            EmeraldSystem best = null;
            int bestHealth = int.MaxValue;

            foreach (Transform root in DemonHit.InRadius(caster.gameObject, caster.transform.position, data.Radius, false))
            {
                if (!DemonHit.IsFriendly(caster.gameObject, root)) continue;
                EmeraldSystem ai = root.GetComponent<EmeraldSystem>();
                if (ai == null || ai == caster || EmeraldBridge.IsDead(ai) || ai.HealthComponent == null) continue;

                int health = ai.HealthComponent.StartingHealth;
                if (health < bestHealth)
                {
                    best = ai;
                    bestHealth = health;
                }
            }

            return best;
        }

        private IEnumerator Possess(EmeraldSystem caster, EmeraldSystem host)
        {
            PossessionData data = PossessSettings;
            GameObject casterGO = caster.gameObject;
            const string source = "Possession";

            DemonFx.Spawn(data.EnterEffect, caster.transform.position, Quaternion.identity, 2f);
            DemonFx.Sound(data.EnterSounds, caster.transform.position);

            // hide the caster inside the host
            DemonVisibility.Set(casterGO, false);
            List<Collider> colliders = new List<Collider>();
            foreach (Collider c in casterGO.GetComponentsInChildren<Collider>()) if (c.enabled) { c.enabled = false; colliders.Add(c); }

            EmeraldCombatModifiers casterMods = EmeraldCombatModifiers.Get(casterGO, true);
            casterMods.AddTimed(EmeraldCombatModifiers.Single(CombatModifierStat.DamageTakenMultiplier, 0f), data.Duration + 1f, source);

            // a hidden caster mustn't keep attacking from inside the host
            EmeraldBehaviors.BehaviorTypes behavior = caster.BehaviorsComponent.CurrentBehaviorType;
            caster.BehaviorsComponent.CurrentBehaviorType = EmeraldBehaviors.BehaviorTypes.Passive;

            NavMeshAgent agent = caster.m_NavMeshAgent;
            bool usedAgent = agent != null && agent.enabled && agent.isOnNavMesh;
            if (usedAgent) { agent.isStopped = true; agent.updatePosition = false; }

            // empower the host
            EmeraldCombatModifiers.Get(host.gameObject, true).AddTimed(data.HostBuff, data.Duration, source);
            DemonSpeedBoost.Apply(host.gameObject, data.HostSpeedMultiplier, data.Duration, source);
            GameObject aura = DemonFx.Spawn(data.HostAura, host.transform.position, host.transform.rotation, data.Duration, host.transform);
            EffectSettings.ApplyTo(host.gameObject, casterGO);

            float elapsed = 0f;
            bool hostDied = false;
            while (elapsed < data.Duration)
            {
                if (caster == null) yield break;
                if (host == null || EmeraldBridge.IsDead(host) || !host.gameObject.activeInHierarchy) { hostDied = true; break; }

                caster.transform.position = host.transform.position;
                elapsed += Time.deltaTime;
                yield return null;
            }

            // come back out
            Vector3 exit = caster.transform.position + (host != null ? -host.transform.forward : Vector3.back) * 1.2f;
            if (NavMesh.SamplePosition(exit, out NavMeshHit navHit, 2f, NavMesh.AllAreas)) exit = navHit.position;

            caster.transform.position = exit;
            if (usedAgent && agent != null)
            {
                agent.Warp(exit);
                agent.updatePosition = true;
                agent.isStopped = false;
            }

            foreach (Collider c in colliders) if (c != null) c.enabled = true;
            DemonVisibility.Set(casterGO, true);
            casterMods.RemoveTimed(source);
            caster.BehaviorsComponent.CurrentBehaviorType = behavior;

            if (host != null)
            {
                EmeraldCombatModifiers hostMods = EmeraldCombatModifiers.Get(host.gameObject);
                if (hostMods != null) hostMods.RemoveTimed(source);
                DemonSpeedBoost.Remove(host.gameObject, source);
                DemonEffects.Remove(host.gameObject, EffectSettings.EffectName);
            }

            if (aura != null) aura.transform.SetParent(null, true);
            DemonFx.Spawn(data.ExitEffect, exit, Quaternion.identity, 2f);

            if (hostDied && data.StunIfHostKilled > 0f)
            {
                ICombat combat = casterGO.GetComponent<ICombat>();
                if (combat != null) combat.TriggerStun(data.StunIfHostKilled);
            }
        }
    }

    [Serializable]
    public class PossessionData
    {
        [Tooltip("Allies within this many metres can be possessed (the one with the lowest max health is picked)")]
        public float Radius = 10f;
        [Tooltip("Seconds the possession lasts")]
        public float Duration = 10f;
        [Tooltip("Added to the host while possessed")]
        public CombatModifierValues HostBuff = new CombatModifierValues
        {
            DamageMultiplier = 1.75f, DamageTakenMultiplier = 0.6f, HitChanceBonus = 25f, TimeBetweenShotsMultiplier = 0.7f
        };
        public float HostSpeedMultiplier = 1.4f;
        [Tooltip("Caster is stunned this long when the host is killed. 0 = not")]
        public float StunIfHostKilled = 2f;
        public GameObject EnterEffect;
        public GameObject ExitEffect;
        [Tooltip("Attached to the host while possessed (glow, smoke)")]
        public GameObject HostAura;
        public List<AudioClip> EnterSounds = new List<AudioClip>();
    }
}
