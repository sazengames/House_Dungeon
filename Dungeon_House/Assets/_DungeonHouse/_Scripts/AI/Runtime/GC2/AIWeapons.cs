// DEMON INCURSION AI: the AI's view of its GC2 Shooter guns: what's equipped, ammo, reloading,
// and an event each time it fires. Added automatically to characters the AI looks at.
// Equipping is done the GC2 way (Inventory equip or GC2's Equip Weapon instruction).
using System;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Shooter;
using UnityEngine;

namespace DemonIncursion.AI
{
    /// <summary>One GC2 Shooter weapon as held by one character.</summary>
    public sealed class AIWeapon
    {
        public ShooterWeapon Asset { get; }
        public Character Owner { get; }

        public AIWeapon(Character owner, ShooterWeapon asset)
        {
            Owner = owner;
            Asset = asset;
        }

        public string WeaponName => Asset != null ? Asset.name : string.Empty;

        public ShooterStance Stance => Owner != null ? Owner.Combat.RequestStance<ShooterStance>() : null;

        public WeaponData Data
        {
            get
            {
                ShooterStance stance = Stance;
                return stance != null && Asset != null ? stance.Get(Asset) : null;
            }
        }

        private Args Args
        {
            get
            {
                WeaponData data = Data;
                if (data != null && data.WeaponArgs != null)
                    return data.WeaponArgs;
                return new Args(Owner != null ? Owner.gameObject : null);
            }
        }

        public ShooterMunition Munition =>
            Owner != null && Asset != null ? Owner.Combat.RequestMunition(Asset) as ShooterMunition : null;

        public bool UsesMagazine => Asset != null && Asset.Magazine.GetHasMagazine(Args);
        public int MagazineSize => Asset != null ? Asset.Magazine.GetMagazineSize(Args) : 0;
        public int AmmoInMagazine => Munition != null ? Munition.InMagazine : 0;

        /// <summary>Rounds available for reloading (from the gun's Ammo, often the inventory).</summary>
        public int ReserveAmmo => Asset != null ? Asset.Magazine.GetTotalAmmo(Args) : 0;
        public bool InfiniteReserve => ReserveAmmo < 0;

        public bool HasAmmoForShot => Asset != null && (!UsesMagazine || AmmoInMagazine > 0);

        public bool IsReloading
        {
            get
            {
                ShooterStance stance = Stance;
                return stance != null && stance.Reloading != null && stance.Reloading.IsReloading;
            }
        }

        public bool CanReload => UsesMagazine && !IsReloading && AmmoInMagazine < MagazineSize && ReserveAmmo != 0;

        public TriggerMode Mode =>
            Asset != null && Asset.Fire.Mode == ShootMode.Single ? TriggerMode.SemiAuto : TriggerMode.Automatic;

        /// <summary>World position of the muzzle (or the character's chest if the prop isn't out).</summary>
        public Vector3 MuzzlePosition
        {
            get
            {
                WeaponData data = Data;
                if (data != null && data.Prop != null && Owner != null)
                    return Asset.Muzzle.GetPosition(new Args(Owner.gameObject, data.Prop));
                return Owner != null ? Owner.transform.position + Vector3.up * 1.4f : Vector3.zero;
            }
        }

        /// <summary>Adds rounds straight into the magazine (up to its size).</summary>
        public void AddAmmo(int amount)
        {
            ShooterMunition munition = Munition;
            if (munition == null || amount <= 0)
                return;
            int size = UsesMagazine ? MagazineSize : int.MaxValue;
            munition.InMagazine = Mathf.Min(size, munition.InMagazine + amount);
        }

        /// <summary>Fills the magazine.</summary>
        public void RefillAll()
        {
            ShooterMunition munition = Munition;
            if (munition != null && UsesMagazine)
                munition.InMagazine = MagazineSize;
        }
    }

    [DisallowMultipleComponent]
    [AddComponentMenu("Demon Incursion/AI/AI Weapons (GC2 Shooter)")]
    public class AIWeapons : MonoBehaviour
    {
        [NonSerialized] private Character _character;
        [NonSerialized] private readonly Dictionary<ShooterWeapon, AIWeapon> _wrappers = new Dictionary<ShooterWeapon, AIWeapon>();
        [NonSerialized] private ShooterWeapon _lastWeapon;
        [NonSerialized] private int _lastShotFrame = int.MinValue;

        /// <summary>Raised once per shot of the equipped GC2 Shooter weapon.</summary>
        public event Action<AIWeapon> WeaponFired;

        public Character Character => _character;

        /// <summary>The equipped GC2 Shooter weapon, or null.</summary>
        public AIWeapon CurrentWeapon
        {
            get
            {
                if (_character == null)
                    return null;
                ShooterWeapon asset = _character.Combat.GetActiveWeapon<ShooterWeapon>();
                return Wrap(asset);
            }
        }

        public AIWeapon Wrap(ShooterWeapon asset)
        {
            if (asset == null)
                return null;
            if (!_wrappers.TryGetValue(asset, out AIWeapon weapon))
            {
                weapon = new AIWeapon(_character, asset);
                _wrappers[asset] = weapon;
            }

            return weapon;
        }

        /// <summary>The AI Weapons of this object's character; added if missing (play mode only).</summary>
        public static AIWeapons Of(Component component)
        {
            if (component == null)
                return null;

            AIWeapons weapons = component.GetComponentInParent<AIWeapons>();
            if (weapons != null || !Application.isPlaying)
                return weapons;

            Character character = component.GetComponentInParent<Character>();
            return character != null ? character.gameObject.AddComponent<AIWeapons>() : null;
        }

        private void Awake() => _character = GetComponentInParent<Character>();

        private void Update()
        {
            if (WeaponFired == null || _character == null)
                return;

            ShooterWeapon asset = _character.Combat.GetActiveWeapon<ShooterWeapon>();
            if (asset == null)
            {
                _lastWeapon = null;
                return;
            }

            AIWeapon weapon = Wrap(asset);
            WeaponData data = weapon.Data;
            if (data == null)
                return;

            if (asset != _lastWeapon)
            {
                _lastWeapon = asset;
                _lastShotFrame = data.LastShotFrame;
                return;
            }

            if (data.LastShotFrame != _lastShotFrame)
            {
                _lastShotFrame = data.LastShotFrame;
                WeaponFired?.Invoke(weapon);
            }
        }
    }
}
