// DEMON INCURSION: War Cry / Blood Ritual (Emerald AI ability).
// Buffs the caster and nearby allies (same faction or Friendly) for a while: better aim, more
// damage, faster fire, using each ally's Emerald Combat Modifiers. Casting again refreshes it.
// Create: Assets > Create > Emerald AI > Ability > Demon > War Cry
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "War Cry Ability", menuName = "Emerald AI/Ability/Demon/War Cry")]
    public class WarCryAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public WarCryData WarCrySettings = new WarCryData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Rallied", Duration = 8f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            WarCryData data = WarCrySettings;
            Vector3 center = Owner.transform.position;

            DemonFx.Spawn(data.CastEffect, center, Owner.transform.rotation, data.CastEffectSeconds);
            DemonFx.Sound(data.CastSounds, center);

            List<Transform> allies = DemonHit.InRadius(Owner, center, data.Radius, false, data.AffectSelf);
            allies.Sort((a, b) => (a.position - center).sqrMagnitude.CompareTo((b.position - center).sqrMagnitude));

            int buffed = 0;
            string source = string.IsNullOrEmpty(data.SourceName) ? AbilityName : data.SourceName;

            foreach (Transform ally in allies)
            {
                if (data.MaxAllies > 0 && buffed >= data.MaxAllies) break;
                if (!DemonHit.IsFriendly(Owner, ally)) continue;

                EmeraldSystem emerald = ally.GetComponent<EmeraldSystem>();
                if (emerald == null || DemonHit.IsDead(emerald)) continue;

                EmeraldCombatModifiers.Get(ally.gameObject, true).AddTimed(data.Buff, data.Duration, source);
                DemonFx.Spawn(data.BuffEffect, ally.position, ally.rotation, data.Duration, data.AttachBuffEffect ? ally : null);
                EffectSettings.ApplyTo(ally.gameObject, Owner);
                buffed++;
            }
        }
    }

    [Serializable]
    public class WarCryData
    {
        [Tooltip("Allies within this many metres are buffed")]
        public float Radius = 10f;
        [Tooltip("Buff the caster too")]
        public bool AffectSelf = true;
        [Tooltip("Most allies buffed (closest first). 0 = all")]
        public int MaxAllies = 0;
        [Tooltip("Seconds the buff lasts")]
        public float Duration = 8f;
        [Tooltip("Modifiers added to every buffed AI")]
        public CombatModifierValues Buff = new CombatModifierValues
        {
            HitChanceBonus = 20f, DamageMultiplier = 1.25f, TimeBetweenShotsMultiplier = 0.8f
        };
        [Tooltip("Buff name. The same name refreshes instead of stacking. Empty = the ability name")]
        public string SourceName = "";

        [Header("Effects")]
        public GameObject CastEffect;
        public float CastEffectSeconds = 2f;
        public List<AudioClip> CastSounds = new List<AudioClip>();
        [Tooltip("Spawned on each buffed ally for the buff's duration")]
        public GameObject BuffEffect;
        public bool AttachBuffEffect = true;
    }
}
