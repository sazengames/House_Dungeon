// DEMON INCURSION: Mirror Ward (Emerald AI ability).
// For a few seconds the AI reflects part of every hit back at whoever hit it, and shrugs off
// part of it. Stop shooting while it shimmers.
// Create: Assets > Create > Emerald AI > Ability > Demon > Mirror Ward
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Mirror Ward Ability", menuName = "Emerald AI/Ability/Demon/Mirror Ward")]
    public class MirrorWardAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public MirrorWardData WardSettings = new MirrorWardData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Mirrored", Duration = 4f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MirrorWardData data = WardSettings;
            DemonMirror.Raise(Owner, EffectSettings.Duration, data.ReflectPercent, data.AbsorbPercent, data.WardVisual, data.ReflectEffect);
            EffectSettings.ApplyTo(Owner, Owner);
            DemonFx.Sound(data.RaiseSounds, Owner.transform.position);
        }
    }

    [Serializable]
    public class MirrorWardData
    {
        [Tooltip("Percent of each hit sent back to the attacker")]
        [Range(0f, 200f)] public float ReflectPercent = 60f;
        [Tooltip("Percent of each hit the AI ignores")]
        [Range(0f, 100f)] public float AbsorbPercent = 50f;
        [Tooltip("Attached to the AI while the ward is up")]
        public GameObject WardVisual;
        [Tooltip("Spawned on the attacker when damage is reflected")]
        public GameObject ReflectEffect;
        public List<AudioClip> RaiseSounds = new List<AudioClip>();
    }
}
