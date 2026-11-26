// DEMON INCURSION: Enrage (Emerald AI ability).
// The AI flies into a rage: more damage, faster attacks and movement, sometimes tougher, with
// a glow. Use the ability's Condition module (Self Low Health, e.g. below 30%) so it triggers
// when hurt, and Once Per Life so it only happens one time.
// Create: Assets > Create > Emerald AI > Ability > Demon > Enrage
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Enrage Ability", menuName = "Emerald AI/Ability/Demon/Enrage")]
    public class EnrageAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public EnrageData EnrageSettings = new EnrageData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Enraged", Duration = 0f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            EnrageData data = EnrageSettings;
            EnrageMarker marker = Owner.GetComponent<EnrageMarker>();
            if (marker == null) marker = Owner.AddComponent<EnrageMarker>();
            if (data.OncePerLife && marker.Used) return;
            marker.Used = true;

            string source = "Enrage";
            float seconds = data.Duration; // 0 = rest of its life

            EmeraldCombatModifiers.Get(Owner, true).AddTimed(data.Buff, seconds, source);
            DemonSpeedBoost.Apply(Owner, data.SpeedMultiplier, seconds, source);

            DemonFx.Spawn(data.GlowEffect, Owner.transform.position, Owner.transform.rotation,
                seconds > 0f ? seconds : 600f, Owner.transform);
            DemonFx.Sound(data.RoarSounds, Owner.transform.position);

            if (!string.IsNullOrEmpty(EffectSettings.EffectName))
            {
                DemonEffects.Apply(Owner, EffectSettings.EffectName, seconds > 0f ? seconds : 600f, Owner);
            }
        }
    }

    [Serializable]
    public class EnrageData
    {
        [Tooltip("Seconds the rage lasts. 0 = for the rest of its life")]
        public float Duration = 0f;
        [Tooltip("Only once until the AI dies / respawns")]
        public bool OncePerLife = true;
        public CombatModifierValues Buff = new CombatModifierValues
        {
            DamageMultiplier = 1.5f, TimeBetweenShotsMultiplier = 0.7f, DamageTakenMultiplier = 0.85f, HitChanceBonus = 10f
        };
        public float SpeedMultiplier = 1.3f;
        [Tooltip("Attached to the AI while enraged (red glow, steam)")]
        public GameObject GlowEffect;
        public List<AudioClip> RoarSounds = new List<AudioClip>();
    }

    [AddComponentMenu("")]
    public class EnrageMarker : MonoBehaviour
    {
        public bool Used;

        private void OnEnable() => this.Used = false; // respawned / pooled AIs can rage again

        private void OnDisable()
        {
            // a respawned AI starts calm
            EmeraldCombatModifiers modifiers = EmeraldCombatModifiers.Get(this.gameObject);
            if (modifiers != null) modifiers.RemoveTimed("Enrage");
            DemonSpeedBoost.Remove(this.gameObject, "Enrage");
        }
    }
}
