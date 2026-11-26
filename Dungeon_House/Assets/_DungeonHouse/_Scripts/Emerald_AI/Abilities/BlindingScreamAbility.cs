// DEMON INCURSION: Blinding Scream (Emerald AI ability).
// A scream around (or in front of) the AI. Everything hostile in range and in sight gets the
// "Blinded" effect: build what that does to the player in GC2 (shrink fog of war, darken the
// screen, lower accuracy). Emerald AI targets lose Hit Chance instead. Optional stun and damage.
// Create: Assets > Create > Emerald AI > Ability > Demon > Blinding Scream
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Blinding Scream Ability", menuName = "Emerald AI/Ability/Demon/Blinding Scream")]
    public class BlindingScreamAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public ScreamData ScreamSettings = new ScreamData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Blinded", Duration = 4f };
        public AbilityData.StunnedData StunnedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ScreamData data = ScreamSettings;
            Vector3 origin = DemonHit.Muzzle(Owner, AttackTransform);
            DemonHitModules modules = new DemonHitModules(null, StunnedSettings, null, DamageSettings);

            DemonFx.Spawn(data.ScreamEffect, origin, Owner.transform.rotation, data.ScreamEffectSeconds);
            DemonFx.Sound(data.ScreamSounds, origin);

            List<Transform> targets = DemonHit.InRadius(Owner, Owner.transform.position, data.Radius, true);
            foreach (Transform root in targets)
            {
                Vector3 flat = root.position - Owner.transform.position;
                flat.y = 0f;
                if (data.ConeAngle < 360f && Vector3.Angle(Owner.transform.forward, flat) > data.ConeAngle * 0.5f) continue;
                if (data.NeedsLineOfSight && !DemonHit.HasLineOfSight(origin, root, data.SightBlockers, Owner)) continue;

                EffectSettings.ApplyTo(root.gameObject, Owner);
                DemonHit.Apply(this, Owner, root.gameObject, flat, modules, null, 1f, null, false);

                if (data.AIHitChancePenalty != 0f && EmeraldBridge.GetAI(root.gameObject) != null)
                {
                    EmeraldCombatModifiers.Get(root.gameObject, true).AddTimed(
                        EmeraldCombatModifiers.Single(CombatModifierStat.HitChanceBonus, -Mathf.Abs(data.AIHitChancePenalty)),
                        EffectSettings.Duration, "Blinded");
                }
            }
        }
    }

    [Serializable]
    public class ScreamData
    {
        [Tooltip("Reach of the scream, in metres")]
        public float Radius = 9f;
        [Tooltip("360 = all around. Less = only in front of the AI")]
        [Range(10f, 360f)] public float ConeAngle = 360f;
        [Tooltip("Walls protect from the scream")]
        public bool NeedsLineOfSight = true;
        public LayerMask SightBlockers = 1;
        [Tooltip("Emerald AI targets lose this much Hit Chance while blinded")]
        public float AIHitChancePenalty = 40f;
        public GameObject ScreamEffect;
        public float ScreamEffectSeconds = 2f;
        public List<AudioClip> ScreamSounds = new List<AudioClip>();
    }
}
