// DEMON INCURSION: Hellhound Pack Call (Emerald AI ability).
// A howl that sends nearby allies (optionally only ones whose name contains e.g. "Hound") at
// the caster's target, with a short speed and damage boost.
// Create: Assets > Create > Emerald AI > Ability > Demon > Pack Call
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Pack Call Ability", menuName = "Emerald AI/Ability/Demon/Pack Call")]
    public class PackCallAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public PackCallData PackSettings = new PackCallData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Hunted", Duration = 6f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            PackCallData data = PackSettings;
            EmeraldSystem caster = Owner.GetComponent<EmeraldSystem>();
            Transform target = caster != null ? caster.CombatTarget : null;
            if (target == null) return;

            DemonFx.Spawn(data.HowlEffect, Owner.transform.position, Owner.transform.rotation, data.HowlEffectSeconds);
            DemonFx.Sound(data.HowlSounds, Owner.transform.position);
            EffectSettings.ApplyTo(target.gameObject, Owner);

            List<Transform> allies = DemonHit.InRadius(Owner, Owner.transform.position, data.Radius, false);
            allies.Sort((a, b) => (a.position - Owner.transform.position).sqrMagnitude.CompareTo((b.position - Owner.transform.position).sqrMagnitude));

            int called = 0;
            foreach (Transform ally in allies)
            {
                if (data.MaxCalled > 0 && called >= data.MaxCalled) break;
                if (!DemonHit.IsFriendly(Owner, ally)) continue;
                if (!string.IsNullOrEmpty(data.NameContains) &&
                    ally.name.IndexOf(data.NameContains, StringComparison.OrdinalIgnoreCase) < 0) continue;

                EmeraldSystem ai = ally.GetComponent<EmeraldSystem>();
                if (ai == null || EmeraldBridge.IsDead(ai)) continue;

                EmeraldAPI.Combat.OverrideCombatTarget(ai, target);
                if (data.BoostSeconds > 0f)
                {
                    DemonSpeedBoost.Apply(ai.gameObject, data.SpeedMultiplier, data.BoostSeconds, "Pack Call");
                    EmeraldCombatModifiers.Get(ai.gameObject, true).AddTimed(
                        EmeraldCombatModifiers.Single(CombatModifierStat.DamageMultiplier, data.DamageMultiplier),
                        data.BoostSeconds, "Pack Call");
                }

                called++;
            }
        }
    }

    [Serializable]
    public class PackCallData
    {
        [Tooltip("Allies within this many metres hear the call")]
        public float Radius = 25f;
        [Tooltip("Only allies whose name contains this (e.g. Hound). Empty = any ally")]
        public string NameContains = "";
        [Tooltip("Most allies called (closest first). 0 = all")]
        public int MaxCalled = 6;
        [Tooltip("Seconds of speed and damage boost for the called allies. 0 = none")]
        public float BoostSeconds = 6f;
        public float SpeedMultiplier = 1.35f;
        public float DamageMultiplier = 1.15f;
        public GameObject HowlEffect;
        public float HowlEffectSeconds = 2f;
        public List<AudioClip> HowlSounds = new List<AudioClip>();
    }
}
