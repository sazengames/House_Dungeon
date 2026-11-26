// DEMON INCURSION: Durability Rot (Emerald AI ability).
// A hitscan rot bolt. Hitting a character wears down its active weapon's durability (the
// project's "durability" / "max-durability" item properties). Damage module optional.
// Create: Assets > Create > Emerald AI > Ability > Demon > Durability Rot
using System;
using DemonIncursion;
using EmeraldAI;
using GameCreator.Runtime.Inventory;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Durability Rot Ability", menuName = "Emerald AI/Ability/Demon/Durability Rot")]
    public class DurabilityRotAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public HitscanData BoltSettings = new HitscanData
        {
            MaxDistance = 15f, HitChance = 65f, Color = new Color(0.4f, 0.6f, 0.1f, 1f), Width = 0.08f
        };
        public DurabilityRotData RotSettings = new DurabilityRotData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Rotting", Duration = 2f };
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);
            HitscanData.ShotResult result = BoltSettings.FireShot(this, Owner, AttackTransform, target, 0,
                new DemonHitModules(null, null, null, DamageSettings));

            foreach (Transform hit in result.Hit)
            {
                if (Rot(hit.gameObject, RotSettings)) EffectSettings.ApplyTo(hit.gameObject, Owner);
            }
        }

        public static bool Rot(GameObject character, DurabilityRotData data)
        {
            Bag bag = WeaponDurability.GetBag(character);
            RuntimeItem weapon = WeaponDurability.ActiveWeapon(bag, data.DurabilityProperty, data.WeaponProperty, null);
            if (!WeaponDurability.TryGetProperty(weapon, data.DurabilityProperty, out RuntimeProperty durability)) return false;

            float amount = data.Amount;
            if (data.PercentOfMax && WeaponDurability.TryGetProperty(weapon, data.MaxDurabilityProperty, out RuntimeProperty max))
            {
                amount = max.Number * data.Amount / 100f;
            }

            durability.Number = Mathf.Max(0f, durability.Number - Mathf.Abs(amount));
            return true;
        }
    }

    [Serializable]
    public class DurabilityRotData
    {
        [Tooltip("Durability removed per hit")]
        public float Amount = 5f;
        [Tooltip("Amount is a percent of max durability instead of points")]
        public bool PercentOfMax = false;
        public string DurabilityProperty = "durability";
        public string MaxDurabilityProperty = "max-durability";
        [Tooltip("Only items with this property count as weapons (same as Active Weapon)")]
        public string WeaponProperty = "damage";
    }
}
