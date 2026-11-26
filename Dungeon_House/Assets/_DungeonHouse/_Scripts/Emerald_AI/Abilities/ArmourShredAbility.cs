// DEMON INCURSION: Armour Shred (Emerald AI ability).
// Close-range claw (or set Strike Range high for a ranged one). Each hit wears down the
// durability of the target's equipped armour: equipped items with durability that are NOT
// weapons (no "damage" property). Damage module optional.
// Create: Assets > Create > Emerald AI > Ability > Demon > Armour Shred
using System;
using System.Collections.Generic;
using DemonIncursion;
using EmeraldAI;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Armour Shred Ability", menuName = "Emerald AI/Ability/Demon/Armour Shred")]
    public class ArmourShredAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public ArmourShredData ShredSettings = new ArmourShredData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Shredded", Duration = 2f };
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ArmourShredData data = ShredSettings;
            DemonHitModules modules = new DemonHitModules(KnockbackSettings, null, null, DamageSettings);

            foreach (Transform root in DemonMelee.InFront(Owner, data.StrikeRange, data.StrikeAngle))
            {
                if (!DemonHit.Apply(this, Owner, root.gameObject, root.position - Owner.transform.position, modules, null, 1f, null, false)) continue;

                DemonFx.Spawn(data.ShredEffect, DemonHit.AimPoint(root), Quaternion.identity, 1.5f);
                if (Shred(root.gameObject, data) > 0) EffectSettings.ApplyTo(root.gameObject, Owner);
            }
        }

        /// <summary>Wears down equipped armour. Returns how many pieces were damaged.</summary>
        public static int Shred(GameObject character, ArmourShredData data)
        {
            Bag bag = WeaponDurability.GetBag(character);
            if (bag == null || bag.Equipment == null) return 0;

            List<RuntimeProperty> pieces = new List<RuntimeProperty>();
            List<RuntimeProperty> maxes = new List<RuntimeProperty>();

            for (int i = 0; i < bag.Equipment.Count; i++)
            {
                RuntimeItem item;
                try { item = bag.Content.GetRuntimeItem(bag.Equipment.GetSlotRootRuntimeItemID(i)); }
                catch { continue; }

                if (item == null) continue;
                if (!WeaponDurability.TryGetProperty(item, data.DurabilityProperty, out RuntimeProperty durability)) continue;
                if (!string.IsNullOrEmpty(data.WeaponProperty) && WeaponDurability.TryGetProperty(item, data.WeaponProperty, out _)) continue;

                WeaponDurability.TryGetProperty(item, data.MaxDurabilityProperty, out RuntimeProperty max);
                pieces.Add(durability);
                maxes.Add(max);
            }

            if (pieces.Count == 0) return 0;

            int start = data.AllPieces ? 0 : UnityEngine.Random.Range(0, pieces.Count);
            int end = data.AllPieces ? pieces.Count : start + 1;

            for (int i = start; i < end; i++)
            {
                float amount = data.PercentOfMax && maxes[i] != null ? maxes[i].Number * data.Amount / 100f : data.Amount;
                pieces[i].Number = Mathf.Max(0f, pieces[i].Number - Mathf.Abs(amount));
            }

            return end - start;
        }
    }

    [Serializable]
    public class ArmourShredData
    {
        public float StrikeRange = 2.2f;
        public float StrikeAngle = 100f;
        [Tooltip("Durability removed per hit")]
        public float Amount = 8f;
        public bool PercentOfMax = false;
        [Tooltip("Damage every equipped armour piece, not just one at random")]
        public bool AllPieces = false;
        public string DurabilityProperty = "durability";
        public string MaxDurabilityProperty = "max-durability";
        [Tooltip("Items with this property are weapons and are left alone")]
        public string WeaponProperty = "damage";
        public GameObject ShredEffect;
    }
}
