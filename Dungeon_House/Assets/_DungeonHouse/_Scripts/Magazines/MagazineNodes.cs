// DEMON INCURSION: Game Creator nodes for physical magazines (reload plan, phase 1).
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using GameCreator.Runtime.Shooter;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;
using Event = GameCreator.Runtime.VisualScripting.Event;

namespace DemonIncursion
{
    // EJECT MAGAZINE: ----------------------------------------------------------------------------

    [Title("Eject Magazine")]
    [Description("Takes the magazine out of a gun as an item with its rounds (to the bag, or the floor " +
                 "when the bag is full). Guns without a mag-type number unload their rounds back to " +
                 "the ammo instead, like Unload Weapon")]
    [Category("Shooter/Reload/Eject Magazine")]
    [Parameter("Character", "Who owns the gun")]
    [Parameter("Gun", "Equipped Gun = the gun in the character's hands. Last Item Used = the gun item that was right-clicked / used in the bag")]
    [Keywords("Magazine", "Eject", "Unload", "Mag", "Clip", "Ammo")]
    [Image(typeof(IconPistol), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionEjectMagazine : Instruction
    {
        private enum GunSource { EquippedGun, LastItemUsed }

        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private GunSource m_Gun = GunSource.LastItemUsed;

        public override string Title => $"Eject magazine of {this.m_Gun} ({this.m_Character})";

        protected override Task Run(Args args)
        {
            Character character = this.m_Character.Get<Character>(args);
            if (character == null) return DefaultResult;

            RuntimeItem gun = this.m_Gun == GunSource.EquippedGun
                ? MagazineInventory.EquippedGun(character)
                : RuntimeItem.Bag_LastItemUsed;

            if (MagazineInventory.UsesMagazines(gun))
            {
                MagazineInventory.EjectFromGun(character, gun);
                return DefaultResult;
            }

            // old behaviour for guns that don't use magazine items
            ShooterWeapon weapon = character.Combat.GetActiveWeapon<ShooterWeapon>();
            if (weapon == null) return DefaultResult;

            bool isEquipped = gun == null || GunMagazineStore.IsEquipped(character, gun);
            if (isEquipped)
            {
                ShooterMunition munition = character.Combat.RequestMunition(weapon) as ShooterMunition;
                weapon.Magazine.Unload(munition, character.Args);
            }
            else
            {
                weapon.Magazine.ReturnRounds(GunMagazineStore.Take(gun), character.Args);
            }

            return DefaultResult;
        }
    }

    // EVENTS: ------------------------------------------------------------------------------------

    [Title("On Reload Refused")]
    [Description("Reload was pressed but no spare magazine is fuller than the one in the gun. " +
                 "Play a click or show \"Hold R to pack magazines\" here")]
    [Category("Shooter/Magazines/On Reload Refused")]
    [Parameter("Character", "Only for this character, usually the Player")]
    [Keywords("Reload", "Magazine", "Empty", "No Ammo", "Refused", "Click")]
    [Image(typeof(IconPistol), ColorTheme.Type.Red)]
    [Serializable]
    public class EventMagazineReloadRefused : Event
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();

        protected override void OnEnable(Trigger trigger)
        {
            base.OnEnable(trigger);
            MagazineInventory.EventRefused -= this.OnRefused;
            MagazineInventory.EventRefused += this.OnRefused;
        }

        protected override void OnDisable(Trigger trigger)
        {
            base.OnDisable(trigger);
            MagazineInventory.EventRefused -= this.OnRefused;
        }

        private void OnRefused(Character character)
        {
            if (this.m_Trigger == null || character == null) return;
            GameObject wanted = this.m_Character.Get(this.m_Trigger.gameObject);
            if (wanted != null && wanted != character.gameObject) return;

            _ = this.m_Trigger.Execute(new Args(character.gameObject));
        }
    }

    [Title("On Magazine Ejected")]
    [Description("A magazine left the gun during a reload or Eject Magazine (to the bag or the floor)")]
    [Category("Shooter/Magazines/On Magazine Ejected")]
    [Parameter("Character", "Only for this character, usually the Player")]
    [Parameter("When", "Any, only when it went into the bag, or only when it dropped on the floor")]
    [Keywords("Reload", "Magazine", "Eject", "Drop", "Floor")]
    [Image(typeof(IconPistol), ColorTheme.Type.Yellow)]
    [Serializable]
    public class EventMagazineEjected : Event
    {
        private enum Whens { Any, IntoBag, OnFloor }

        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private Whens m_When = Whens.Any;

        protected override void OnEnable(Trigger trigger)
        {
            base.OnEnable(trigger);
            MagazineInventory.EventEjected -= this.OnEjected;
            MagazineInventory.EventEjected += this.OnEjected;
        }

        protected override void OnDisable(Trigger trigger)
        {
            base.OnDisable(trigger);
            MagazineInventory.EventEjected -= this.OnEjected;
        }

        private void OnEjected(Character character, int rounds, bool onFloor)
        {
            if (this.m_Trigger == null || character == null) return;
            if (this.m_When == Whens.IntoBag && onFloor) return;
            if (this.m_When == Whens.OnFloor && !onFloor) return;

            GameObject wanted = this.m_Character.Get(this.m_Trigger.gameObject);
            if (wanted != null && wanted != character.gameObject) return;

            _ = this.m_Trigger.Execute(new Args(character.gameObject));
        }
    }

    // CONDITIONS: --------------------------------------------------------------------------------

    [Title("Has Fuller Magazine")]
    [Description("True when the bag holds a spare magazine for the equipped gun with more rounds than the one loaded")]
    [Category("Shooter/Magazines/Has Fuller Magazine")]
    [Parameter("Character", "Who holds the gun")]
    [Keywords("Magazine", "Reload", "Spare", "Ammo")]
    [Image(typeof(IconPistol), ColorTheme.Type.Green)]
    [Serializable]
    public class ConditionHasFullerMagazine : Condition
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();

        protected override string Summary => $"{this.m_Character} has a fuller magazine";

        protected override bool Run(Args args)
        {
            Character character = this.m_Character.Get<Character>(args);
            RuntimeItem gun = MagazineInventory.EquippedGun(character);
            if (!MagazineInventory.UsesMagazines(gun)) return false;

            ShooterWeapon weapon = character.Combat.GetActiveWeapon<ShooterWeapon>();
            int loaded = weapon != null && character.Combat.RequestMunition(weapon) is ShooterMunition m ? m.InMagazine : 0;

            return MagazineInventory.FindFullest(MagazineInventory.BagOf(character), MagazineInventory.MagType(gun), loaded) != null;
        }
    }

    // NUMBERS: -----------------------------------------------------------------------------------

    [Title("Loaded Magazine Capacity")]
    [Description("Capacity of the magazine in the character's equipped gun. Put this in the weapon's " +
                 "Magazine Size so a gun can take magazines of different sizes")]
    [Category("Shooter/Magazines/Loaded Magazine Capacity")]
    [Parameter("Character", "Who holds the gun. Self works inside the weapon's own fields")]
    [Parameter("If No Magazine", "Size used when no magazine is in the gun")]
    [Keywords("Magazine", "Capacity", "Size", "Rounds")]
    [Image(typeof(IconPistol), ColorTheme.Type.Blue)]
    [Serializable]
    public class GetDecimalLoadedMagazineCapacity : PropertyTypeGetDecimal
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectSelf.Create();
        [SerializeField] private int m_IfNoMagazine = 30;

        public override double Get(Args args)
        {
            Character character = this.m_Character.Get<Character>(args);
            RuntimeItem gun = MagazineInventory.EquippedGun(character);
            if (gun == null) return this.m_IfNoMagazine;

            ShooterWeapon weapon = character.Combat.GetActiveWeapon<ShooterWeapon>();
            int loaded = weapon != null && character.Combat.RequestMunition(weapon) is ShooterMunition m ? m.InMagazine : 0;

            int capacity = MagazineInventory.GetCapacity(MagazineInventory.LoadedMagazineID(gun, loaded));
            return capacity > 0 ? capacity : this.m_IfNoMagazine;
        }

        public static PropertyGetDecimal Create => new PropertyGetDecimal(new GetDecimalLoadedMagazineCapacity());

        public override string String => $"{this.m_Character} Loaded Magazine Capacity";
    }

    [Title("Spare Magazine Rounds")]
    [Description("Rounds in the spare magazines in the bag that fit the equipped gun (for the HUD's reserve number)")]
    [Category("Shooter/Magazines/Spare Magazine Rounds")]
    [Parameter("Character", "Who holds the gun")]
    [Parameter("Count", "Rounds = all rounds in the spares. Magazines = how many spare magazines")]
    [Keywords("Magazine", "Spare", "Reserve", "Rounds", "Ammo", "HUD")]
    [Image(typeof(IconPistol), ColorTheme.Type.Blue)]
    [Serializable]
    public class GetDecimalSpareMagazineRounds : PropertyTypeGetDecimal
    {
        private enum Counts { Rounds, Magazines }

        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private Counts m_Count = Counts.Rounds;

        public override double Get(Args args)
        {
            Character character = this.m_Character.Get<Character>(args);
            RuntimeItem gun = MagazineInventory.EquippedGun(character);
            if (!MagazineInventory.UsesMagazines(gun)) return 0;

            int total = 0;
            foreach (RuntimeItem magazine in MagazineInventory.Spares(MagazineInventory.BagOf(character), MagazineInventory.MagType(gun)))
            {
                total += this.m_Count == Counts.Rounds ? MagazineInventory.GetRounds(magazine) : 1;
            }

            return total;
        }

        public static PropertyGetDecimal Create => new PropertyGetDecimal(new GetDecimalSpareMagazineRounds());

        public override string String => $"{this.m_Character} Spare Magazine {this.m_Count}";
    }

    // CHEST RIG: ---------------------------------------------------------------------------------

    [Title("Add Runtime Item (Rig First)")]
    [Description("Like Add Runtime Item, but magazines go into a free chest rig pocket when there is one. " +
                 "Everything else (and magazines with no free pocket) goes into the bag")]
    [Category("Inventory/Chest Rig/Add Runtime Item (Rig First)")]
    [Parameter("Runtime Item", "The item to add, e.g. the pickup's RuntimeItem local variable")]
    [Parameter("Bag", "The bag that gets it, usually the Player. Its owner's chest rig is tried first")]
    [Keywords("Pickup", "Add", "Magazine", "Rig", "Vest", "Pocket", "Loot")]
    [Image(typeof(IconBagSolid), ColorTheme.Type.Green)]
    [Serializable]
    public class InstructionAddRuntimeItemRigFirst : Instruction
    {
        [SerializeField] private PropertyGetRuntimeItem m_RuntimeItem = new PropertyGetRuntimeItem();
        [SerializeField] private PropertyGetGameObject m_Bag = GetGameObjectPlayer.Create();

        public override string Title => $"Add {this.m_RuntimeItem} to {this.m_Bag} (rig first)";

        protected override Task Run(Args args)
        {
            RuntimeItem item = this.m_RuntimeItem.Get(args);
            if (item == null)
            {
                Debug.LogWarning("[Magazines] Add Runtime Item (Rig First): no Runtime Item (check the variable it reads).");
                return DefaultResult;
            }

            GameObject owner = this.m_Bag.Get(args);
            Bag bag = RigFirst.BagOf(owner);
            if (bag == null)
            {
                Debug.LogWarning($"[Magazines] Add Runtime Item (Rig First): no Bag on '{(owner != null ? owner.name : "nothing")}'.");
                return DefaultResult;
            }

            ChestRig rig = RigFirst.RigOf(owner, bag);
            if (rig != null && rig.TryAddToPocket(item)) return DefaultResult;

            if (bag.Content.Add(item, !MagazineInventory.IsMagazine(item)) == TBagContent.INVALID)
            {
                Debug.LogWarning($"[Magazines] Add Runtime Item (Rig First): no room for '{item.Item.name}' in " +
                                 $"{(rig != null && rig.HasRig ? "the rig or " : "")}'{bag.name}'.");
            }

            return DefaultResult;
        }
    }

    [Title("Can Add Runtime Item (Rig First)")]
    [Description("True when the item fits in a free chest rig pocket (magazines) or in the bag")]
    [Category("Inventory/Chest Rig/Can Add Runtime Item (Rig First)")]
    [Parameter("Runtime Item", "The item to check")]
    [Parameter("Bag", "The bag that would get it, usually the Player")]
    [Keywords("Pickup", "Add", "Magazine", "Rig", "Space", "Room", "Fit")]
    [Image(typeof(IconBagSolid), ColorTheme.Type.Green)]
    [Serializable]
    public class ConditionCanAddRuntimeItemRigFirst : Condition
    {
        [SerializeField] private PropertyGetRuntimeItem m_RuntimeItem = new PropertyGetRuntimeItem();
        [SerializeField] private PropertyGetGameObject m_Bag = GetGameObjectPlayer.Create();

        protected override string Summary => $"can add {this.m_RuntimeItem} to {this.m_Bag} (rig first)";

        protected override bool Run(Args args)
        {
            RuntimeItem item = this.m_RuntimeItem.Get(args);
            GameObject owner = this.m_Bag.Get(args);
            Bag bag = RigFirst.BagOf(owner);
            if (item == null || bag == null) return false;

            ChestRig rig = RigFirst.RigOf(owner, bag);
            if (rig != null && rig.HasRig && rig.FreePockets() > 0 && MagazineInventory.IsMagazine(item)) return true;

            return bag.Content.CanAdd(item, true);
        }
    }

    [Title("Move Content (Rig First)")]
    [Description("Moves everything from one bag (e.g. a pickup's own bag) to another, like Move Content To " +
                 "Bag, but magazines go into free chest rig pockets first. Every item stays its own item")]
    [Category("Inventory/Chest Rig/Move Content (Rig First)")]
    [Parameter("From Bag", "The bag to empty, usually Self (the pickup)")]
    [Parameter("To Bag", "The bag that gets the items, usually the Player")]
    [Parameter("Destroy When Empty", "Destroys the From Bag's object when everything moved (picked up)")]
    [Keywords("Pickup", "Move", "Content", "Magazine", "Rig", "Loot", "Take All")]
    [Image(typeof(IconBagSolid), ColorTheme.Type.Green)]
    [Serializable]
    public class InstructionMoveContentRigFirst : Instruction
    {
        [SerializeField] private PropertyGetGameObject m_FromBag = GetGameObjectSelf.Create();
        [SerializeField] private PropertyGetGameObject m_ToBag = GetGameObjectPlayer.Create();
        [SerializeField] private bool m_DestroyWhenEmpty = false;

        public override string Title => $"Move content of {this.m_FromBag} to {this.m_ToBag} (rig first)";

        protected override Task Run(Args args)
        {
            GameObject fromOwner = this.m_FromBag.Get(args);
            GameObject toOwner = this.m_ToBag.Get(args);
            Bag from = fromOwner != null ? fromOwner.GetComponent<Bag>() : null;
            Bag to = RigFirst.BagOf(toOwner);
            if (from == null || to == null || from == to) return DefaultResult;

            ChestRig rig = RigFirst.RigOf(toOwner, to);
            bool allMoved = true;

            List<RuntimeItem> items = new List<RuntimeItem>();
            foreach (Cell cell in from.Content.CellList)
            {
                if (cell == null || cell.Available) continue;
                foreach (IdString id in cell.List)
                {
                    RuntimeItem item = cell.Get(id);
                    if (item != null) items.Add(item);
                }
            }

            foreach (RuntimeItem item in items)
            {
                if (from.Equipment.IsEquipped(item)) continue;
                if (from.Content.Remove(item) == null) continue;

                bool placed = rig != null && rig.TryAddToPocket(item);
                // magazines keep their own rounds, so they never stack
                if (!placed) placed = to.Content.Add(item, !MagazineInventory.IsMagazine(item)) != TBagContent.INVALID;

                if (!placed)
                {
                    from.Content.Add(item, true);
                    allMoved = false;
                }
            }

            if (!allMoved) MagazineInventory.Log($"[Magazines] Move Content (Rig First): no room for everything in '{to.name}'.");
            if (allMoved && this.m_DestroyWhenEmpty && fromOwner != null) UnityEngine.Object.Destroy(fromOwner);
            return DefaultResult;
        }
    }

    [Title("Randomize Magazine Rounds")]
    [Description("Gives the magazines in a bag a random number of rounds (for loot: crates, enemy drops). " +
                 "Run it after the loot is added, e.g. in the container's On Start")]
    [Category("Inventory/Chest Rig/Randomize Magazine Rounds")]
    [Parameter("Bag", "The bag whose magazines get rounds, e.g. Self (a loot crate)")]
    [Parameter("Min Percent", "Fewest rounds, as a percent of the magazine's capacity")]
    [Parameter("Max Percent", "Most rounds, as a percent of the magazine's capacity")]
    [Parameter("Only Empty", "Leaves magazines that already have rounds alone")]
    [Keywords("Loot", "Random", "Magazine", "Rounds", "Ammo", "Crate", "Drop")]
    [Image(typeof(IconBagSolid), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionRandomizeMagazineRounds : Instruction
    {
        [SerializeField] private PropertyGetGameObject m_Bag = GetGameObjectSelf.Create();
        [SerializeField] private PropertyGetDecimal m_MinPercent = GetDecimalDecimal.Create(0f);
        [SerializeField] private PropertyGetDecimal m_MaxPercent = GetDecimalDecimal.Create(100f);
        [SerializeField] private bool m_OnlyEmpty = true;

        public override string Title => $"Random rounds in magazines of {this.m_Bag} ({this.m_MinPercent}-{this.m_MaxPercent}%)";

        protected override Task Run(Args args)
        {
            Bag bag = RigFirst.BagOf(this.m_Bag.Get(args));
            if (bag == null) return DefaultResult;

            float min = Mathf.Clamp((float) this.m_MinPercent.Get(args), 0f, 100f) / 100f;
            float max = Mathf.Clamp((float) this.m_MaxPercent.Get(args), 0f, 100f) / 100f;
            if (max < min) (min, max) = (max, min);

            foreach (Cell cell in bag.Content.CellList)
            {
                if (cell == null || cell.Available) continue;
                foreach (IdString id in cell.List)
                {
                    RuntimeItem item = cell.Get(id);
                    if (!MagazineInventory.IsMagazine(item)) continue;
                    if (this.m_OnlyEmpty && MagazineInventory.GetRounds(item) > 0) continue;

                    int capacity = MagazineInventory.GetCapacity(item);
                    int rounds = Mathf.RoundToInt(capacity * UnityEngine.Random.Range(min, max));
                    MagazineInventory.SetRounds(item, Mathf.Clamp(rounds, 0, capacity));
                }

                // redraw / reweigh
                Vector2Int position = bag.Content.FindPosition(cell.RootRuntimeItemID);
                if (position != TBagContent.INVALID) bag.Content.Move(position, position, false);
            }

            return DefaultResult;
        }
    }

    internal static class RigFirst
    {
        public static Bag BagOf(GameObject owner)
        {
            if (owner == null) return null;
            Bag bag = owner.GetComponent<Bag>();
            return bag != null ? bag : WeaponDurability.GetBag(owner);
        }

        // The chest rig of whoever wears the bag (it may be on the bag's object or the character).
        public static ChestRig RigOf(GameObject owner, Bag bag)
        {
            ChestRig rig = owner != null ? owner.GetComponentInChildren<ChestRig>() : null;
            if (rig != null) return rig;

            Character character = bag.Wearer != null ? bag.Wearer.GetComponent<Character>() : null;
            if (character == null) character = bag.GetComponentInParent<Character>();
            rig = ChestRig.Of(character);
            return rig != null ? rig : null;
        }
    }

    [Title("Move Magazine")]
    [Description("Moves a magazine between the backpack and the chest rig pockets (for the item menu: " +
                 "Move to Rig / Move to Backpack)")]
    [Category("Inventory/Chest Rig/Move Magazine")]
    [Parameter("Magazine", "The magazine, e.g. the last item used or selected")]
    [Parameter("Character", "Whose rig and backpack, usually the Player")]
    [Parameter("To", "Rig, Backpack, or Other Bag (whichever it isn't in now)")]
    [Keywords("Magazine", "Rig", "Vest", "Pocket", "Backpack", "Move", "Swap")]
    [Image(typeof(IconBagSolid), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionMoveMagazine : Instruction
    {
        private enum Destination { Rig, Backpack, OtherBag }

        [SerializeField] private PropertyGetRuntimeItem m_Magazine = new PropertyGetRuntimeItem();
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private Destination m_To = Destination.OtherBag;

        public override string Title => $"Move {this.m_Magazine} to {this.m_To}";

        protected override Task Run(Args args)
        {
            RuntimeItem magazine = this.m_Magazine.Get(args);
            Character character = this.m_Character.Get<Character>(args);
            ChestRig rig = ChestRig.Of(character);
            if (magazine == null || rig == null || rig.RigBag == null || !MagazineInventory.IsMagazine(magazine)) return DefaultResult;

            Bag backpack = rig.Backpack;
            Bag from = magazine.Bag;
            if (from != rig.RigBag && from != backpack) return DefaultResult;

            Bag to = this.m_To switch
            {
                Destination.Rig => rig.RigBag,
                Destination.Backpack => backpack,
                _ => from == rig.RigBag ? backpack : rig.RigBag
            };

            if (to == from) return DefaultResult;
            if (to == rig.RigBag && rig.FreePockets() <= 0) return DefaultResult;
            if (!to.Content.CanAdd(magazine, false)) return DefaultResult;

            if (from.Content.Remove(magazine) == null) return DefaultResult;
            if (to.Content.Add(magazine, false) == TBagContent.INVALID) from.Content.Add(magazine, false);

            return DefaultResult;
        }
    }

    [Title("Refresh Chest Rig")]
    [Description("Re-reads the equipped rig and resizes its pockets (normally automatic on equip / unequip)")]
    [Category("Inventory/Chest Rig/Refresh Chest Rig")]
    [Parameter("Character", "Whose rig, usually the Player")]
    [Parameter("Move Out Extra Magazines", "Magazines in pockets the rig doesn't have go to the backpack (or the floor)")]
    [Keywords("Rig", "Vest", "Pockets", "Refresh", "Update")]
    [Image(typeof(IconBagSolid), ColorTheme.Type.Blue)]
    [Serializable]
    public class InstructionRefreshChestRig : Instruction
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private bool m_MoveOutExtraMagazines = true;

        public override string Title => $"Refresh chest rig of {this.m_Character}";

        protected override Task Run(Args args)
        {
            ChestRig rig = ChestRig.Of(this.m_Character.Get<Character>(args));
            if (rig != null) rig.Refresh(this.m_MoveOutExtraMagazines);
            return DefaultResult;
        }
    }

    [Title("Has Chest Rig")]
    [Description("True while the character wears a rig with at least one magazine pocket")]
    [Category("Inventory/Chest Rig/Has Chest Rig")]
    [Parameter("Character", "Who to check, usually the Player")]
    [Keywords("Rig", "Vest", "Pockets", "Equipped")]
    [Image(typeof(IconBagSolid), ColorTheme.Type.Green)]
    [Serializable]
    public class ConditionHasChestRig : Condition
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();

        protected override string Summary => $"{this.m_Character} has a chest rig";

        protected override bool Run(Args args)
        {
            ChestRig rig = ChestRig.Of(this.m_Character.Get<Character>(args));
            return rig != null && rig.HasRig;
        }
    }

    [Title("Rig Pockets")]
    [Description("Magazine pockets on the character's chest rig: all of them, the free ones, or the used ones")]
    [Category("Inventory/Chest Rig/Rig Pockets")]
    [Parameter("Character", "Whose rig, usually the Player")]
    [Parameter("Count", "Total, Free or Used pockets")]
    [Keywords("Rig", "Vest", "Pockets", "Magazine", "HUD")]
    [Image(typeof(IconBagSolid), ColorTheme.Type.Blue)]
    [Serializable]
    public class GetDecimalRigPockets : PropertyTypeGetDecimal
    {
        private enum Counts { Total, Free, Used }

        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private Counts m_Count = Counts.Total;

        public override double Get(Args args)
        {
            ChestRig rig = ChestRig.Of(this.m_Character.Get<Character>(args));
            if (rig == null) return 0;

            return this.m_Count switch
            {
                Counts.Free => rig.FreePockets(),
                Counts.Used => rig.UsedPockets(),
                _ => rig.Pockets
            };
        }

        public static PropertyGetDecimal Create => new PropertyGetDecimal(new GetDecimalRigPockets());

        public override string String => $"{this.m_Character} Rig Pockets ({this.m_Count})";
    }

    [Title("On Magazine Reload Start")]
    [Description("A magazine reload started. From Backpack = the rig had nothing fuller, so it's the slow " +
                 "reload: show \"from backpack\" on the HUD here")]
    [Category("Shooter/Magazines/On Magazine Reload Start")]
    [Parameter("Character", "Only for this character, usually the Player")]
    [Parameter("From", "Any, only from the rig, or only from the backpack")]
    [Keywords("Reload", "Magazine", "Rig", "Backpack", "Slow")]
    [Image(typeof(IconPistol), ColorTheme.Type.Blue)]
    [Serializable]
    public class EventMagazineReloadStart : Event
    {
        private enum Froms { Any, Rig, Backpack }

        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private Froms m_From = Froms.Any;

        protected override void OnEnable(Trigger trigger)
        {
            base.OnEnable(trigger);
            MagazineInventory.EventReloadStart -= this.OnStart;
            MagazineInventory.EventReloadStart += this.OnStart;
        }

        protected override void OnDisable(Trigger trigger)
        {
            base.OnDisable(trigger);
            MagazineInventory.EventReloadStart -= this.OnStart;
        }

        private void OnStart(Character character, bool fromBackpack)
        {
            if (this.m_Trigger == null || character == null) return;
            if (this.m_From == Froms.Rig && fromBackpack) return;
            if (this.m_From == Froms.Backpack && !fromBackpack) return;

            GameObject wanted = this.m_Character.Get(this.m_Trigger.gameObject);
            if (wanted != null && wanted != character.gameObject) return;

            _ = this.m_Trigger.Execute(new Args(character.gameObject));
        }
    }

    [Title("On Chest Rig Change")]
    [Description("A rig was put on, taken off or swapped (its pockets were resized)")]
    [Category("Inventory/Chest Rig/On Chest Rig Change")]
    [Parameter("Character", "Only for this character, usually the Player")]
    [Keywords("Rig", "Vest", "Pockets", "Equip", "Unequip")]
    [Image(typeof(IconBagSolid), ColorTheme.Type.Yellow)]
    [Serializable]
    public class EventChestRigChange : Event
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();

        protected override void OnEnable(Trigger trigger)
        {
            base.OnEnable(trigger);
            ChestRig.EventChange -= this.OnChange;
            ChestRig.EventChange += this.OnChange;
        }

        protected override void OnDisable(Trigger trigger)
        {
            base.OnDisable(trigger);
            ChestRig.EventChange -= this.OnChange;
        }

        private void OnChange(ChestRig rig)
        {
            if (this.m_Trigger == null || rig == null) return;
            Character character = rig.GetComponentInParent<Character>();
            GameObject wanted = this.m_Character.Get(this.m_Trigger.gameObject);
            if (wanted != null && (character == null || wanted != character.gameObject)) return;

            _ = this.m_Trigger.Execute(new Args(rig.gameObject));
        }
    }

    // FAST RELOAD: -------------------------------------------------------------------------------

    [Title("Reload Magazine (Double Tap Fast)")]
    [Description("Use instead of Shooter Reload in the reload input trigger. One tap reloads as normal. " +
                 "A second tap soon after turns it into a fast reload: quicker, and the old magazine is " +
                 "dropped on the floor (with its rounds) instead of kept. Guns without magazine items " +
                 "just reload")]
    [Category("Shooter/Magazines/Reload Magazine (Double Tap Fast)")]
    [Parameter("Character", "Who reloads, usually the Player")]
    [Parameter("Double Tap Window", "Seconds after the first tap in which a second tap makes it fast")]
    [Parameter("Fast Speed", "Reload speed multiplier for a fast reload (1.6 = 60% faster)")]
    [Keywords("Reload", "Magazine", "Fast", "Quick", "Double", "Tap", "Drop")]
    [Image(typeof(IconReload), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionReloadMagazineDoubleTap : Instruction
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private PropertyGetDecimal m_DoubleTapWindow = GetDecimalDecimal.Create(0.3f);
        [SerializeField] private PropertyGetDecimal m_FastSpeed = GetDecimalDecimal.Create(1.6f);

        public override string Title => $"Reload {this.m_Character} (double tap = fast)";

        protected override Task Run(Args args)
        {
            // not awaited, so the trigger can catch the second tap
            MagazineReloadControl.Tap(this.m_Character.Get<Character>(args),
                (float) this.m_DoubleTapWindow.Get(args),
                (float) this.m_FastSpeed.Get(args));
            return DefaultResult;
        }
    }

    // PACKING: -----------------------------------------------------------------------------------

    [Title("Pack Magazines")]
    [Description("Fills the spare magazines (rig and backpack, not the one in the gun) from loose rounds " +
                 "and evens out partial ones, round by round. The player can't walk meanwhile; moving, " +
                 "sprinting, shooting or getting hit stops it. The Magazine Reload Input component does " +
                 "this on hold R; use this for a menu button")]
    [Category("Shooter/Magazines/Pack Magazines")]
    [Parameter("Character", "Who packs, usually the Player")]
    [Parameter("Settings", "Time per round, gesture, what interrupts it")]
    [Parameter("Wait To Finish", "The next instructions wait until packing ends")]
    [Keywords("Pack", "Load", "Fill", "Magazine", "Rounds", "Ammo", "Consolidate")]
    [Image(typeof(IconPistol), ColorTheme.Type.Green)]
    [Serializable]
    public class InstructionPackMagazines : Instruction
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private MagazinePackSettings m_Settings = new MagazinePackSettings();
        [SerializeField] private bool m_WaitToFinish = false;

        public override string Title => $"Pack magazines of {this.m_Character}";

        protected override async Task Run(Args args)
        {
            Task<bool> pack = MagazinePacking.Pack(this.m_Character.Get<Character>(args), this.m_Settings, args);
            if (this.m_WaitToFinish) await pack;
        }
    }

    [Title("Interrupt Magazine Packing")]
    [Description("Stops packing (the rounds already moved stay where they are)")]
    [Category("Shooter/Magazines/Interrupt Magazine Packing")]
    [Parameter("Character", "Who is packing, usually the Player")]
    [Keywords("Pack", "Stop", "Cancel", "Interrupt", "Magazine")]
    [Image(typeof(IconPistol), ColorTheme.Type.Red)]
    [Serializable]
    public class InstructionInterruptMagazinePacking : Instruction
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();

        public override string Title => $"Interrupt packing of {this.m_Character}";

        protected override Task Run(Args args)
        {
            MagazinePacking.Interrupt(this.m_Character.Get<Character>(args));
            return DefaultResult;
        }
    }

    [Title("Is Packing Magazines")]
    [Description("True while the character is packing magazines")]
    [Category("Shooter/Magazines/Is Packing Magazines")]
    [Parameter("Character", "Who to check, usually the Player")]
    [Keywords("Pack", "Magazine", "Busy")]
    [Image(typeof(IconPistol), ColorTheme.Type.Green)]
    [Serializable]
    public class ConditionIsPackingMagazines : Condition
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();

        protected override string Summary => $"{this.m_Character} is packing magazines";

        protected override bool Run(Args args) => MagazinePacking.IsPacking(this.m_Character.Get<Character>(args));
    }

    [Title("Magazine Packing")]
    [Description("Progress = 0 to 1 while packing (for the progress bar). Rounds To Pack = how many rounds " +
                 "a pack would move now (above 0: show \"Hold R: pack\")")]
    [Category("Shooter/Magazines/Magazine Packing")]
    [Parameter("Character", "Who packs, usually the Player")]
    [Parameter("Value", "Progress or Rounds To Pack")]
    [Parameter("Only Equipped Gun", "Rounds To Pack: only magazines for the gun in hand")]
    [Keywords("Pack", "Magazine", "Progress", "Bar", "HUD", "Hint")]
    [Image(typeof(IconPistol), ColorTheme.Type.Blue)]
    [Serializable]
    public class GetDecimalMagazinePacking : PropertyTypeGetDecimal
    {
        private enum Values { Progress, RoundsToPack }

        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private Values m_Value = Values.Progress;
        [SerializeField] private bool m_OnlyEquippedGun = true;

        public override double Get(Args args)
        {
            Character character = this.m_Character.Get<Character>(args);
            return this.m_Value == Values.Progress
                ? MagazinePacking.Progress(character)
                : MagazinePacking.RoundsToMove(character, this.m_OnlyEquippedGun);
        }

        public static PropertyGetDecimal Create => new PropertyGetDecimal(new GetDecimalMagazinePacking());

        public override string String => $"{this.m_Character} Magazine {this.m_Value}";
    }

    [Title("On Magazine Packing")]
    [Description("Packing started, finished or was interrupted. Play sounds or show the progress bar here")]
    [Category("Shooter/Magazines/On Magazine Packing")]
    [Parameter("Character", "Only for this character, usually the Player")]
    [Parameter("When", "Start, Finish or Interrupted")]
    [Keywords("Pack", "Magazine", "Start", "Finish", "Interrupt")]
    [Image(typeof(IconPistol), ColorTheme.Type.Green)]
    [Serializable]
    public class EventMagazinePacking : Event
    {
        private enum Whens { Start, Finish, Interrupted }

        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private Whens m_When = Whens.Start;

        protected override void OnEnable(Trigger trigger)
        {
            base.OnEnable(trigger);
            MagazinePacking.EventStart -= this.OnStart;
            MagazinePacking.EventFinish -= this.OnFinish;
            MagazinePacking.EventInterrupted -= this.OnInterrupted;
            MagazinePacking.EventStart += this.OnStart;
            MagazinePacking.EventFinish += this.OnFinish;
            MagazinePacking.EventInterrupted += this.OnInterrupted;
        }

        protected override void OnDisable(Trigger trigger)
        {
            base.OnDisable(trigger);
            MagazinePacking.EventStart -= this.OnStart;
            MagazinePacking.EventFinish -= this.OnFinish;
            MagazinePacking.EventInterrupted -= this.OnInterrupted;
        }

        private void OnStart(Character character) => this.Fire(character, Whens.Start);
        private void OnFinish(Character character) => this.Fire(character, Whens.Finish);
        private void OnInterrupted(Character character) => this.Fire(character, Whens.Interrupted);

        private void Fire(Character character, Whens when)
        {
            if (when != this.m_When || this.m_Trigger == null || character == null) return;
            GameObject wanted = this.m_Character.Get(this.m_Trigger.gameObject);
            if (wanted != null && wanted != character.gameObject) return;

            _ = this.m_Trigger.Execute(new Args(character.gameObject));
        }
    }
}
