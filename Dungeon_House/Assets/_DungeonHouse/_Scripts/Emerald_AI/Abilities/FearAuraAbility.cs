// DEMON INCURSION: Fear Aura (Emerald AI ability).
// For a while, everything hostile near the AI is "Terrified" (react in GC2: no sprint, shaky
// aim, screen effect). Emerald AI targets lose Hit Chance. Optional slow from the Slowed module.
// Create: Assets > Create > Emerald AI > Ability > Demon > Fear Aura
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Fear Aura Ability", menuName = "Emerald AI/Ability/Demon/Fear Aura")]
    public class FearAuraAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public FearAuraData AuraSettings = new FearAuraData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Terrified", Duration = 1f };
        public AbilityData.SlowedData SlowedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MonoBehaviour runner = DemonHit.Runner(Owner);
            if (runner != null) runner.StartCoroutine(this.Aura(Owner));
        }

        private IEnumerator Aura(GameObject owner)
        {
            FearAuraData data = AuraSettings;
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            DemonHitModules modules = new DemonHitModules(null, null, SlowedSettings, DamageSettings);

            DemonFx.Spawn(data.AuraEffect, owner.transform.position, owner.transform.rotation, data.Duration, owner.transform);
            DemonFx.Sound(data.StartSounds, owner.transform.position);

            float elapsed = 0f;
            WaitForSeconds wait = new WaitForSeconds(Mathf.Max(0.1f, data.TickRate));

            while (elapsed < data.Duration)
            {
                if (owner == null || DemonHit.IsDead(emerald) && emerald != null) yield break;

                foreach (Transform root in DemonHit.InRadius(owner, owner.transform.position, data.Radius, true))
                {
                    DemonEffects.Apply(root.gameObject, EffectSettings.EffectName, data.TickRate + EffectSettings.Duration, owner);
                    DemonHit.Apply(this, owner, root.gameObject, root.position - owner.transform.position, modules, null, 1f, null, false);

                    if (data.AIHitChancePenalty != 0f && EmeraldBridge.GetAI(root.gameObject) != null)
                    {
                        EmeraldCombatModifiers.Get(root.gameObject, true).AddTimed(
                            EmeraldCombatModifiers.Single(CombatModifierStat.HitChanceBonus, -Mathf.Abs(data.AIHitChancePenalty)),
                            data.TickRate + 0.5f, "Terrified");
                    }
                }

                elapsed += data.TickRate;
                yield return wait;
            }
        }
    }

    [Serializable]
    public class FearAuraData
    {
        public float Radius = 7f;
        [Tooltip("Seconds the aura lasts")]
        public float Duration = 8f;
        [Tooltip("Seconds between checks. Each check refreshes the effect and deals the Damage module's damage (if on)")]
        public float TickRate = 0.5f;
        [Tooltip("Emerald AI targets lose this much Hit Chance while terrified")]
        public float AIHitChancePenalty = 30f;
        [Tooltip("Attached to the AI for the duration")]
        public GameObject AuraEffect;
        public List<AudioClip> StartSounds = new List<AudioClip>();
    }
}
