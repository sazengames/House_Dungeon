// DEMON INCURSION: Overcharge (Emerald AI ability).
// The AI glows (the tell): its next hit, from any of its abilities, deals triple damage.
// The charge fades if it doesn't land a hit in time. Back off while it glows.
// Create: Assets > Create > Emerald AI > Ability > Demon > Overcharge
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Overcharge Ability", menuName = "Emerald AI/Ability/Demon/Overcharge")]
    public class OverchargeAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public OverchargeData OverchargeSettings = new OverchargeData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            OverchargeData data = OverchargeSettings;
            DemonOvercharge.Charge(Owner, data.DamageMultiplier, data.ChargedHits, data.Duration, data.GlowEffect, data.EffectName);
            DemonFx.Sound(data.ChargeSounds, Owner.transform.position);
        }
    }

    [Serializable]
    public class OverchargeData
    {
        [Tooltip("Damage multiplier for the charged hit(s)")]
        public float DamageMultiplier = 3f;
        [Tooltip("How many hits are charged")]
        public int ChargedHits = 1;
        [Tooltip("Seconds before the charge fades unused")]
        public float Duration = 6f;
        [Tooltip("Attached to the AI while charged")]
        public GameObject GlowEffect;
        public List<AudioClip> ChargeSounds = new List<AudioClip>();
        [Tooltip("Ability effect on the AI while charged (for GC2). Empty = none")]
        public string EffectName = "Overcharged";
    }
}
