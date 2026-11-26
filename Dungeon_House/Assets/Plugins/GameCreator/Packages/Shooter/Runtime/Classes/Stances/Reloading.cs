using System;
using System.Threading.Tasks;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using UnityEngine;

namespace GameCreator.Runtime.Shooter
{
    // DEMON INCURSION: magazine items. Implemented by DemonIncursion.MagazineInventory
    // (_Scripts/Magazines). When it handles a gun, a reload swaps in the fullest spare
    // magazine item instead of topping up from the Ammo pool.
    public interface IDemonMagazineFeed
    {
        bool Handles(Character character, ShooterWeapon weapon, Args args);
        bool CanReload(Character character, ShooterWeapon weapon, int inMagazine, Args args);
        void OnRefused(Character character, ShooterWeapon weapon, Args args);
        int Swap(Character character, ShooterWeapon weapon, int inMagazine, Args args);
        float SpeedMultiplier(Character character, ShooterWeapon weapon, int inMagazine, Args args);
    }

    public class Reloading
    {
        public static IDemonMagazineFeed DemonMagazineFeed; // DEMON INCURSION

        // MEMBERS: -------------------------------------------------------------------------------
        
        [NonSerialized] private CancelReloadSequence m_CancelReload;

        [NonSerialized] private float m_StartTime;
        
        // PROPERTIES: ----------------------------------------------------------------------------
        
        [field: NonSerialized] private Character Character { get; set; }

        [field: NonSerialized] public ShooterWeapon WeaponReloading { get; private set; }
        [field: NonSerialized] public Reload ReloadReloading { get; private set; }
        [field: NonSerialized] public float ReloadSpeed { get; private set; }
        
        public bool IsReloading => this.WeaponReloading != null;
        [field: NonSerialized] public bool TriedQuickReload { get; private set; }
        [field: NonSerialized] public bool CanPartialReload { get; private set; }
        
        public bool CanQuickReload
        {
            get
            {
                if (this.ReloadReloading == null) return false;

                float t = this.Ratio;
                return this.ReloadReloading.CanQuickReload(t);
            }
        }

        public float Ratio
        {
            get
            {
                if (this.IsReloading == false) return -1f;
                
                float time = this.Character.Time.Time - this.m_StartTime;
                float duration = this.ReloadReloading.Duration / this.ReloadSpeed;
                
                return duration > 0f ? time / duration : 1f;
            }
        }
        
        public GameObject PreviousMagazine { get; internal set; }
        public GameObject CurrentMagazine { get; internal set; }

        public Vector2 QuickReloadRange => this.ReloadReloading != null 
            ? this.ReloadReloading.GetQuickReload()
            : Vector2.zero;

        // CONSTRUCTOR: ---------------------------------------------------------------------------

        public Reloading(Character character)
        {
            this.Character = character;
        }

        // PUBLIC METHODS: ------------------------------------------------------------------------
        
        public async Task Reload(ShooterWeapon weapon)
        {
            if (weapon == null) return;
            if (this.IsReloading) return;
            
            ShooterStance stance = this.Character.Combat.RequestStance<ShooterStance>();
            WeaponData weaponData = stance.Get(weapon);
            
            if (weaponData == null) return;
            if (weaponData.IsJammed) return;
            
            Args args = weaponData.WeaponArgs;
            ShooterMunition munition = (ShooterMunition) this.Character.Combat.RequestMunition(weapon);
            bool isFull = munition.InMagazine >= weapon.Magazine.GetMagazineSize(args);

            // DEMON INCURSION: magazine items. No fuller spare magazine = no reload at all.
            IDemonMagazineFeed feed = DemonMagazineFeed;
            bool useFeed = feed != null && feed.Handles(this.Character, weapon, args);
            if (useFeed && !feed.CanReload(this.Character, weapon, munition.InMagazine, args))
            {
                feed.OnRefused(this.Character, weapon, args);
                return;
            }
            if (useFeed) isFull = false; // DEMON INCURSION: a magazine swap is never "full" (a fuller magazine exists)
            
            Reload reload = weapon.GetReload(this.Character, isFull);
            if (reload == null)
            {
                // DEMON INCURSION: say why nothing happened
                if (useFeed) Debug.LogWarning($"[Magazines] Reload skipped: no entry in '{weapon.name}' > Reloads passed its conditions (or Skip When Full). With magazine items, a condition like 'has ammo' fails once the loose rounds run out.");
                return;
            }

            GameObject prop = this.Character.Combat.GetProp(weapon);
            if (prop == null)
            {
                if (useFeed) Debug.LogWarning("[Magazines] Reload skipped: the weapon has no prop."); // DEMON INCURSION
                return;
            }
            
            this.m_CancelReload = new CancelReloadSequence();

            this.WeaponReloading = weapon;
            this.ReloadReloading = reload;
            
            this.CanPartialReload = false;
            this.ReloadSpeed = reload.GetSpeed(args);
            if (useFeed) this.ReloadSpeed *= Mathf.Max(0.05f, feed.SpeedMultiplier(this.Character, weapon, munition.InMagazine, args)); // DEMON INCURSION: slower from the backpack

            await weapon.RunOnEnterReload(this.Character, this.ReloadSpeed, args);
            
            if (!useFeed && reload.GetDiscardMagazineAmmo(args)) // DEMON INCURSION: magazines keep their rounds
            {
                //int remaining = munition.InMagazine;
                //if (remaining != 0) weapon.Magazine.DiscardMagazine(remaining, args);


                // old rounds are thrown away; they already left the pool when they were loaded
                munition.InMagazine = 0;
            }

            bool isComplete = false;
            
            while (isComplete == false)
            {
                this.TriedQuickReload = false;
                this.CanPartialReload = true;
                
                this.m_StartTime = this.Character.Time.Time;
                
                bool correct = await reload.Play(
                    this.Character,
                    this.ReloadSpeed,
                    this.m_CancelReload,
                    args
                );

                
                if (correct == false || this.m_CancelReload.CancelReason == CancelReason.ForceStop)
                {
                    isComplete = true;
                    continue;
                }

                if (!weapon.Magazine.GetHasMagazine(args))
                {
                    isComplete = true;
                    continue;
                }

                // DEMON INCURSION: magazine items. Swap the whole magazine once, at the end.
                if (useFeed)
                {
                    munition.InMagazine = feed.Swap(this.Character, weapon, munition.InMagazine, args);
                    isComplete = true;
                    continue;
                }

                //int reloadAmount = reload.GetReloadAmount(args);
                //int maxMagazine = Mathf.Min(
                //    weapon.Magazine.GetMagazineSize(args),
                //    weapon.Magazine.GetTotalAmmo(args)
                //);

                //munition.InMagazine = Mathf.Min(munition.InMagazine + reloadAmount, maxMagazine);
                //bool partialReload = this.m_CancelReload.CancelReason == CancelReason.PartialReload;

                //isComplete = partialReload || munition.InMagazine >= maxMagazine;

                int size = weapon.Magazine.GetMagazineSize(args);
                int space = size - munition.InMagazine;
                int reserve = weapon.Magazine.GetTotalAmmo(args);

                int loaded = Mathf.Max(0, Mathf.Min(
                    Mathf.Min(reload.GetReloadAmount(args), space),
                    reserve
                ));

                munition.InMagazine += loaded;
                weapon.Magazine.OnLoad(loaded, args);   // removes the loaded rounds from the shared total

                bool partialReload = this.m_CancelReload.CancelReason == CancelReason.PartialReload;
                isComplete = partialReload
                    || munition.InMagazine >= size
                    || weapon.Magazine.GetTotalAmmo(args) <= 0;
            }
            
            this.CanPartialReload = false;
            
            await weapon.RunOnExitReload(
                this.Character,
                this.ReloadSpeed,
                this.m_CancelReload,
                args
            );
            
            this.WeaponReloading = null;
            this.ReloadReloading = null;
        }
        
        public void Stop(ShooterWeapon weapon, CancelReason cancelReason)
        {
            if (weapon == null) return;
            
            if (this.IsReloading == false) return;
            if (this.ReloadReloading == null) return;
            
            WeaponData weaponData = this.Character.Combat.RequestStance<ShooterStance>().Get(weapon);
            if (weaponData == null) return;
            
            this.ReloadReloading.Stop(
                this.Character,
                this.m_CancelReload,
                weaponData.WeaponArgs,
                cancelReason
            );
        }

        public bool TryQuickReload(ShooterWeapon weapon)
        {
            if (weapon == null) return false;
            if (this.IsReloading == false) return false;
            if (this.TriedQuickReload) return false;
            
            if (this.ReloadReloading == null) return false;
            
            if (this.CanQuickReload)
            {
                WeaponData weaponData = this.Character.Combat
                    .RequestStance<ShooterStance>()
                    .Get(weapon);
                
                if (weaponData == null) return false;
                
                this.ReloadReloading.Stop(
                    this.Character,
                    this.m_CancelReload,
                    weaponData.WeaponArgs,
                    CancelReason.QuickReload
                );
                
                return true;
            }

            this.TriedQuickReload = true;
            return false;
        }
    }
}