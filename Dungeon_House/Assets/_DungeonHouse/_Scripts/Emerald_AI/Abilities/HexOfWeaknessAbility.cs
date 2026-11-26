// DEMON INCURSION: Hex of Weakness (Emerald AI ability).
// Curses the target: for a while it deals less damage and takes more. Works on the player
// too: it gets an Emerald Combat Modifiers component, which every hit it deals to an AI uses.
// Create: Assets > Create > Emerald AI > Ability > Demon > Hex of Weakness
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Hex of Weakness Ability", menuName = "Emerald AI/Ability/Demon/Hex of Weakness")]
    public class HexOfWeaknessAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public HexData HexSettings = new HexData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Hexed", Duration = 8f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            HexData data = HexSettings;
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) return;
            if ((target.position - Owner.transform.position).magnitude > data.Range) return;

            Vector3 origin = DemonHit.Muzzle(Owner, AttackTransform);
            if (!DemonHit.HasLineOfSight(origin, target, data.SightBlockers, Owner)) return;

            Transform root = EmeraldBridge.TargetRoot(target.gameObject);
            if (root == null) return;

            CombatModifierValues curse = new CombatModifierValues
            {
                DamageMultiplier = data.DamageDealtMultiplier,
                DamageTakenMultiplier = data.DamageTakenMultiplier
            };

            EmeraldCombatModifiers.Get(root.gameObject, true).AddTimed(curse, EffectSettings.Duration, "Hex of Weakness");
            EffectSettings.ApplyTo(root.gameObject, Owner);

            DemonFx.Spawn(data.HexEffect, root.position, Quaternion.identity, EffectSettings.Duration, root);
            DemonFx.Sound(data.HexSounds, root.position);
        }
    }

    [Serializable]
    public class HexData
    {
        public float Range = 15f;
        public LayerMask SightBlockers = 1;
        [Tooltip("Damage the hexed target deals (0.6 = 60%)")]
        public float DamageDealtMultiplier = 0.6f;
        [Tooltip("Damage the hexed target takes (1.25 = 25% more)")]
        public float DamageTakenMultiplier = 1.25f;
        [Tooltip("Attached to the target while hexed")]
        public GameObject HexEffect;
        public List<AudioClip> HexSounds = new List<AudioClip>();
    }
}
