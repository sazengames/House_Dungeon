// DEMON INCURSION: Disarm (Emerald AI ability).
// A close-range swipe. If it lands, the target's active weapon is knocked out of its hands:
// it is unequipped and dropped on the ground a few metres away (needs the item's world
// prefab, like a normal drop). The player has to run and pick it up.
// Create: Assets > Create > Emerald AI > Ability > Demon > Disarm
using System;
using System.Collections.Generic;
using DemonIncursion;
using EmeraldAI;
using GameCreator.Runtime.Inventory;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Disarm Ability", menuName = "Emerald AI/Ability/Demon/Disarm")]
    public class DisarmAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public DisarmData DisarmSettings = new DisarmData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Disarmed", Duration = 3f };
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            DisarmData data = DisarmSettings;
            DemonHitModules modules = new DemonHitModules(KnockbackSettings, null, null, DamageSettings);

            foreach (Transform root in DemonMelee.InFront(Owner, data.StrikeRange, data.StrikeAngle))
            {
                if (!DemonHit.Apply(this, Owner, root.gameObject, root.position - Owner.transform.position, modules, null, 1f, null, false)) continue;
                if (!DemonHit.Roll(data.DisarmChance)) continue;

                Vector3 away = root.position - Owner.transform.position;
                away.y = 0f;
                away = away.sqrMagnitude > 0.01f ? away.normalized : Owner.transform.forward;

                Knock(root.gameObject, away, data, success =>
                {
                    if (!success || root == null) return;
                    EffectSettings.ApplyTo(root.gameObject, Owner);
                    DemonFx.Sound(data.DisarmSounds, root.position);
                });
            }
        }

        private static async void Knock(GameObject character, Vector3 away, DisarmData data, Action<bool> done)
        {
            try
            {
                Bag bag = WeaponDurability.GetBag(character);
                RuntimeItem weapon = WeaponDurability.ActiveWeapon(bag, data.DurabilityProperty, data.WeaponProperty, null);
                if (bag == null || weapon == null || weapon.Item == null || !weapon.Item.HasPrefab || !weapon.Item.CanDrop)
                {
                    done?.Invoke(false);
                    return;
                }

                bool unequipped = await bag.Equipment.Unequip(weapon);
                if (!unequipped || character == null)
                {
                    done?.Invoke(false);
                    return;
                }

                Vector3 point = character.transform.position + away * data.ThrowDistance;
                if (NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, NavMesh.AllAreas)) point = hit.position;

                GameObject dropped = bag.Content.Drop(weapon, point + Vector3.up * 0.3f);
                done?.Invoke(dropped != null);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Disarm] Couldn't knock the weapon away: {exception.Message}");
                done?.Invoke(false);
            }
        }
    }

    [Serializable]
    public class DisarmData
    {
        public float StrikeRange = 2f;
        public float StrikeAngle = 90f;
        [Tooltip("Chance (0-100%) a hit knocks the weapon away")]
        [Range(0f, 100f)] public float DisarmChance = 40f;
        [Tooltip("The weapon lands this far away")]
        public float ThrowDistance = 4f;
        public string DurabilityProperty = "durability";
        [Tooltip("Same as Active Weapon: items with this property are weapons")]
        public string WeaponProperty = "damage";
        public List<AudioClip> DisarmSounds = new List<AudioClip>();
    }
}
