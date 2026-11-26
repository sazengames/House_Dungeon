// DEMON INCURSION: Bone Shield (Emerald AI ability).
// A shell that soaks up the next few hits completely, from any source. Breaks when the hits
// are used up or the time runs out. Best with the ability's Condition module (e.g. low health).
// Create: Assets > Create > Emerald AI > Ability > Demon > Bone Shield
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Bone Shield Ability", menuName = "Emerald AI/Ability/Demon/Bone Shield")]
    public class BoneShieldAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public BoneShieldData ShieldSettings = new BoneShieldData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            BoneShieldData data = ShieldSettings;
            DemonFx.Sound(data.RaiseSounds, Owner.transform.position);
            DemonShield.Raise(Owner, data.Hits, data.Duration, data.ShieldVisual, data.HitEffect, data.BreakEffect,
                data.HitSounds, data.EffectName);
        }
    }

    [Serializable]
    public class BoneShieldData
    {
        [Tooltip("Hits fully blocked before it breaks")]
        public int Hits = 4;
        [Tooltip("Seconds before it breaks anyway. 0 = until the hits are used")]
        public float Duration = 10f;
        [Tooltip("Shell model/particles attached to the AI while the shield is up")]
        public GameObject ShieldVisual;
        public GameObject HitEffect;
        public GameObject BreakEffect;
        public List<AudioClip> RaiseSounds = new List<AudioClip>();
        public List<AudioClip> HitSounds = new List<AudioClip>();
        [Tooltip("Ability effect name while shielded (for GC2). Empty = none")]
        public string EffectName = "Shielded";
    }
}
