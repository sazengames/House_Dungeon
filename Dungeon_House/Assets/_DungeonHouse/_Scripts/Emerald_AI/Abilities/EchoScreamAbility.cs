// DEMON INCURSION: Echo Scream (Emerald AI ability).
// A scream that tells every ally in a big radius where the target is: idle ones come running
// and attack it, even without seeing it. Puts "Revealed" on the target for GC2 (warning icon).
// Create: Assets > Create > Emerald AI > Ability > Demon > Echo Scream
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Echo Scream Ability", menuName = "Emerald AI/Ability/Demon/Echo Scream")]
    public class EchoScreamAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public EchoScreamData EchoSettings = new EchoScreamData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Revealed", Duration = 6f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            EchoScreamData data = EchoSettings;
            EmeraldSystem caster = Owner.GetComponent<EmeraldSystem>();
            Transform target = caster != null ? caster.CombatTarget : null;
            if (target == null) return;

            DemonFx.Spawn(data.ScreamEffect, Owner.transform.position, Owner.transform.rotation, 2f);
            DemonFx.Sound(data.ScreamSounds, Owner.transform.position);
            EffectSettings.ApplyTo(target.gameObject, Owner);

            float radius = data.Radius;
            foreach (EmeraldSystem ai in UnityEngine.Object.FindObjectsByType<EmeraldSystem>(FindObjectsSortMode.None))
            {
                if (ai == null || ai == caster || EmeraldBridge.IsDead(ai)) continue;
                if ((ai.transform.position - Owner.transform.position).sqrMagnitude > radius * radius) continue;
                if (!DemonHit.IsFriendly(Owner, ai.transform)) continue;
                if (data.OnlyIdle && ai.CombatComponent.CombatState) continue;

                EmeraldAPI.Combat.OverrideCombatTarget(ai, target);
            }
        }
    }

    [Serializable]
    public class EchoScreamData
    {
        [Tooltip("Allies within this many metres hear it (walls don't matter)")]
        public float Radius = 40f;
        [Tooltip("Only allies not already fighting respond")]
        public bool OnlyIdle = true;
        public GameObject ScreamEffect;
        public List<AudioClip> ScreamSounds = new List<AudioClip>();
    }
}
