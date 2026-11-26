// DEMON INCURSION: Ammo Curse (Emerald AI ability).
// A hitscan curse bolt. If it hits a GC2 character holding a Shooter gun, it empties the
// magazine, jams the gun, and/or burns reserve ammo. Damage module optional.
// Create: Assets > Create > Emerald AI > Ability > Demon > Ammo Curse
using System;
using EmeraldAI;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Shooter;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Ammo Curse Ability", menuName = "Emerald AI/Ability/Demon/Ammo Curse")]
    public class AmmoCurseAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public HitscanData BoltSettings = new HitscanData
        {
            MaxDistance = 15f, HitChance = 60f, Color = new Color(0.5f, 0.1f, 0.9f, 1f), Width = 0.08f
        };
        public AmmoCurseData CurseSettings = new AmmoCurseData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "AmmoCursed", Duration = 2f };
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
                Character character = hit.GetComponent<Character>();
                if (character == null) continue;
                if (!DemonHit.Roll(CurseSettings.CurseChance)) continue;

                if (Curse(character, CurseSettings)) EffectSettings.ApplyTo(hit.gameObject, Owner);
            }
        }

        public static bool Curse(Character character, AmmoCurseData data)
        {
            ShooterWeapon weapon = character.Combat.GetActiveWeapon<ShooterWeapon>();
            if (weapon == null) return false;

            bool cursed = false;
            if (character.Combat.RequestMunition(weapon) is ShooterMunition munition)
            {
                if (data.EmptyMagazine && munition.InMagazine > 0)
                {
                    munition.InMagazine = 0;
                    cursed = true;
                }

                if (data.BurnReserve > 0 && munition.Total > 0)
                {
                    munition.Total = Mathf.Max(0, munition.Total - data.BurnReserve);
                    cursed = true;
                }
            }

            if (data.Jam)
            {
                ShooterStance stance = character.Combat.RequestStance<ShooterStance>();
                if (stance != null)
                {
                    stance.Jam(weapon);
                    cursed = true;
                }
            }

            return cursed;
        }
    }

    [Serializable]
    public class AmmoCurseData
    {
        [Tooltip("Chance (0-100%) a hit curses the gun")]
        [Range(0f, 100f)] public float CurseChance = 100f;
        [Tooltip("Empty the loaded magazine")]
        public bool EmptyMagazine = true;
        [Tooltip("Jam the gun (the player has to clear it)")]
        public bool Jam = false;
        [Tooltip("Reserve rounds destroyed. 0 = none")]
        public int BurnReserve = 0;
    }
}
