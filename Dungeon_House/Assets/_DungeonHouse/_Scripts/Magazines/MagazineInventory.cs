// DEMON INCURSION: physical magazines (reload plan, phase 1).
// Magazines are real items with their own round count. Tapping reload swaps the fullest spare
// magazine in the player's bag into the gun; the old one goes back to the bag with its rounds,
// or drops at the player's feet when the bag is full. No fuller spare = no reload.
//
// A gun uses magazine items when its Item has a "mag-type" number property above 0.
// A magazine is an Item with "mag-type" (number, same as the gun) and "capacity" (number),
// plus "rounds" (number, how many are in it) and optionally "round-weight" (number, weight
// added per round; 1 = 0.01 kg).
using System;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using GameCreator.Runtime.Shooter;
using GameCreator.Runtime.Variables;
using UnityEngine;

namespace DemonIncursion
{
    public static class MagazineInventory
    {
        /// <summary>Routine "[Magazines]" Console lines (taps, swaps, packing). Warnings always show.</summary>
        public static bool Verbose;

        public static void Log(string message)
        {
            if (Verbose) Debug.Log(message);
        }

        public const string ROUNDS = "rounds";
        public const string CAPACITY = "capacity";
        public const string MAG_TYPE = "mag-type";
        public const string ROUND_WEIGHT = "round-weight";

        /// <summary>Reload pressed but no spare magazine is fuller than the loaded one.</summary>
        public static event Action<Character> EventRefused;

        /// <summary>A magazine was swapped in (character, rounds now loaded).</summary>
        public static event Action<Character, int> EventSwapped;

        /// <summary>A magazine reload started (character, true when the magazine comes from the backpack).</summary>
        public static event Action<Character, bool> EventReloadStart;

        /// <summary>A magazine left the gun (character, rounds in it, true when it dropped on the floor).</summary>
        public static event Action<Character, int, bool> EventEjected;

        private static readonly Dictionary<string, string> DefaultMagazines = new Dictionary<string, string>();
        private static readonly Dictionary<Character, float> FastReloads = new Dictionary<Character, float>();
        private static readonly Dictionary<string, RuntimeItem> Probes = new Dictionary<string, RuntimeItem>();
        private static readonly Dictionary<string, int> Capacities = new Dictionary<string, int>();

        // HOOKS: ---------------------------------------------------------------------------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            EventRefused = null;
            EventSwapped = null;
            EventEjected = null;
            EventReloadStart = null;
            DefaultMagazines.Clear();
            Capacities.Clear();
            FastReloads.Clear();
            Probes.Clear();

            Reloading.DemonMagazineFeed = new Feed();
            RuntimeItem.DemonExtraWeight = ExtraWeight;
            BagContentGrid.DemonCutOff = (bag, item) => DropAtFeet(null, bag, item);
        }

        private static int ExtraWeight(RuntimeItem item)
        {
            if (!IsMagazine(item)) return 0;
            if (!Prop(item, ROUNDS, out RuntimeProperty rounds)) return 0;
            if (!AssetProp(item, ROUND_WEIGHT, out RuntimeProperty perRound)) return 0;
            return Mathf.RoundToInt(Mathf.Max(0f, rounds.Number) * Mathf.Max(0f, perRound.Number));
        }

        // PROPERTIES: ----------------------------------------------------------------------------

        /// <summary>
        /// Reads a property of an item. Items made before a property was added to the Item asset
        /// (e.g. magazines picked up before "caliber" existed) don't have it: it's copied in from
        /// the asset's value, so old items keep working.
        /// </summary>
        public static bool Prop(RuntimeItem item, string id, out RuntimeProperty property)
        {
            property = null;
            if (item == null || string.IsNullOrEmpty(id)) return false;

            IdString key = new IdString(id);
            if (item.Properties.TryGetValue(key, out property) && property != null) return true;

            Item asset = item.Item;
            if (asset == null) return false;

            string assetID = asset.ID.String;
            if (!Probes.TryGetValue(assetID, out RuntimeItem probe))
            {
                probe = new RuntimeItem(asset);
                Probes[assetID] = probe;
            }

            if (!probe.Properties.TryGetValue(key, out RuntimeProperty original) || original == null) return false;

            property = new RuntimeProperty(item, original);
            item.Properties[key] = property;
            return true;
        }

        /// <summary>
        /// Reads a property's value from the Item asset, not from this copy of the item. For fixed
        /// settings (mag-type, capacity, caliber, round-weight, mag-pockets): changing them on the
        /// Item then also changes the items already in bags.
        /// </summary>
        public static bool AssetProp(RuntimeItem item, string id, out RuntimeProperty property)
        {
            property = null;
            Item asset = item?.Item;
            if (asset == null || string.IsNullOrEmpty(id)) return false;

            string assetID = asset.ID.String;
            if (!Probes.TryGetValue(assetID, out RuntimeItem probe))
            {
                probe = new RuntimeItem(asset);
                Probes[assetID] = probe;
            }

            return probe.Properties.TryGetValue(new IdString(id), out property) && property != null;
        }

        // FAST RELOAD: ---------------------------------------------------------------------------

        /// <summary>The next magazine reload is a fast one: quicker, and the old magazine drops on the floor.</summary>
        public static void SetFast(Character character, float speed)
        {
            if (character != null) FastReloads[character] = Mathf.Max(0.05f, speed);
        }

        public static void ClearFast(Character character)
        {
            if (character != null) FastReloads.Remove(character);
        }

        public static bool IsFast(Character character) => character != null && FastReloads.ContainsKey(character);

        /// <summary>
        /// Fast reload: the magazine in the gun falls on the floor right away (with its rounds),
        /// as long as there is a fuller one to put in. Returns true if one was dropped.
        /// </summary>
        public static bool DropLoadedMagazine(Character character)
        {
            RuntimeItem gun = EquippedGun(character);
            if (!UsesMagazines(gun)) return false;

            ShooterWeapon weapon = character.Combat.GetActiveWeapon<ShooterWeapon>();
            ShooterMunition munition = weapon != null ? character.Combat.RequestMunition(weapon) as ShooterMunition : null;
            if (munition == null) return false;

            int rounds = munition.InMagazine;
            RuntimeItem best = FindBest(character, MagType(gun), rounds, out _);
            if (best == null) return false;

            string magazineID = LoadedMagazineID(gun, rounds, best.ItemID.String);
            if (magazineID == null) return false;

            munition.InMagazine = 0;
            GunMagazineStore.Save(gun, 0);
            GunMagazineStore.SetLoaded(gun, null);

            Eject(character, magazineID, rounds, null, null, null, null, true);
            return true;
        }

        // ITEM HELPERS: --------------------------------------------------------------------------

        /// <summary>
        /// The mag-type number (1 = AR magazine, 2 = pistol magazine...) as a key, or null when the
        /// item has no mag-type or it's 0.
        /// </summary>
        public static string MagType(RuntimeItem item)
        {
            if (!AssetProp(item, MAG_TYPE, out RuntimeProperty property)) return null;
            int type = Mathf.RoundToInt(property.Number);
            return type > 0 ? type.ToString() : null;
        }

        public static bool IsMagazine(RuntimeItem item) =>
            item != null && MagType(item) != null && AssetProp(item, CAPACITY, out RuntimeProperty capacity) && capacity.Number > 0f; // rounds can inherit mag-type, but have no capacity

        public static bool UsesMagazines(RuntimeItem gun) => gun != null && !IsMagazine(gun) && MagType(gun) != null;

        public static int GetRounds(RuntimeItem magazine) =>
            Prop(magazine, ROUNDS, out RuntimeProperty p) ? Mathf.Max(0, Mathf.RoundToInt(p.Number)) : 0;

        public static void SetRounds(RuntimeItem magazine, int rounds)
        {
            if (Prop(magazine, ROUNDS, out RuntimeProperty p)) p.Number = Mathf.Max(0, rounds);
        }

        public static int GetCapacity(RuntimeItem magazine) =>
            AssetProp(magazine, CAPACITY, out RuntimeProperty p) ? Mathf.Max(0, Mathf.RoundToInt(p.Number)) : 0;

        /// <summary>Capacity of a magazine Item asset (read once, then cached).</summary>
        public static int GetCapacity(string magazineItemID)
        {
            if (string.IsNullOrEmpty(magazineItemID)) return 0;
            if (Capacities.TryGetValue(magazineItemID, out int capacity)) return capacity;

            Item item = FindItem(magazineItemID);
            capacity = item != null ? GetCapacity(new RuntimeItem(item)) : 0;
            Capacities[magazineItemID] = capacity;
            return capacity;
        }

        public static Item FindItem(string itemID)
        {
            if (string.IsNullOrEmpty(itemID)) return null;
            return Settings.From<InventoryRepository>().Items.Get(new IdString(itemID));
        }

        /// <summary>
        /// The magazine Item used when a gun has rounds but no magazine on record (guns saved
        /// before magazines existed, or preloaded with Preload Gun Magazine): the first magazine
        /// in the Inventory catalogue with the same mag-type.
        /// </summary>
        public static string DefaultMagazineID(string magType)
        {
            if (string.IsNullOrEmpty(magType)) return null;
            if (DefaultMagazines.TryGetValue(magType, out string id)) return id;

            id = null;
            foreach (Item item in Settings.From<InventoryRepository>().Items.List)
            {
                if (item == null) continue;
                try
                {
                    RuntimeItem probe = new RuntimeItem(item);
                    if (IsMagazine(probe) && MagType(probe) == magType)
                    {
                        id = item.ID.String;
                        break;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[Magazines] Couldn't read Item '{item.name}': {exception.Message}");
                }
            }

            if (id == null) Debug.LogWarning($"[Magazines] No magazine Item with mag-type '{magType}' in the Inventory catalogue.");
            DefaultMagazines[magType] = id;
            return id;
        }

        // GUN HELPERS: ---------------------------------------------------------------------------

        /// <summary>The character's main bag (backpack). With a Chest Rig, the one it names.</summary>
        public static Bag BagOf(Character character)
        {
            if (character == null) return null;
            ChestRig rig = ChestRig.Of(character);
            return rig != null && rig.Backpack != null ? rig.Backpack : WeaponDurability.GetBag(character.gameObject);
        }

        /// <summary>The character's chest rig pockets, or null without a Chest Rig component.</summary>
        public static Bag RigBagOf(Character character)
        {
            ChestRig rig = ChestRig.Of(character);
            return rig != null ? rig.RigBag : null;
        }

        /// <summary>
        /// The fullest magazine that fits and holds more than 'moreThan': from the rig first, and
        /// from the backpack only when the rig has nothing fuller.
        /// </summary>
        public static RuntimeItem FindBest(Character character, string magType, int moreThan, out Bag source)
        {
            Bag rig = RigBagOf(character);
            RuntimeItem best = FindFullest(rig, magType, moreThan);
            if (best != null)
            {
                source = rig;
                return best;
            }

            source = BagOf(character);
            best = FindFullest(source, magType, moreThan);
            if (best == null) source = null;
            return best;
        }

        /// <summary>The gun item the character has equipped (recorded by Restore Gun Magazine).</summary>
        public static RuntimeItem EquippedGun(Character character)
        {
            string id = GunMagazineStore.EquippedID(character);
            if (string.IsNullOrEmpty(id)) return null;

            Bag bag = BagOf(character);
            return bag != null ? bag.Content.GetRuntimeItem(new IdString(id)) : null;
        }

        /// <summary>Item ID of the magazine in a gun, or null when the gun is empty with no magazine.</summary>
        public static string LoadedMagazineID(RuntimeItem gun, int roundsInGun, string fallbackID = null)
        {
            string id = GunMagazineStore.GetLoaded(gun);
            if (id != null) return id;
            if (roundsInGun <= 0) return null;

            // no magazine on record (rounds from before magazines): same kind as the fallback
            return !string.IsNullOrEmpty(fallbackID) ? fallbackID : DefaultMagazineID(MagType(gun));
        }

        /// <summary>The fullest spare magazine in the bag that fits the gun and holds more than 'moreThan'.</summary>
        public static RuntimeItem FindFullest(Bag bag, string magType, int moreThan)
        {
            if (bag == null || string.IsNullOrEmpty(magType)) return null;

            RuntimeItem best = null;
            int bestRounds = moreThan;

            foreach (Cell cell in bag.Content.CellList)
            {
                if (cell == null || cell.Available) continue;
                RuntimeItem item = cell.RootRuntimeItem;
                if (!IsMagazine(item) || MagType(item) != magType) continue;

                int rounds = GetRounds(item);
                if (rounds <= bestRounds) continue;

                best = item;
                bestRounds = rounds;
            }

            return best;
        }

        /// <summary>All spare magazines in the bag that fit this mag-type.</summary>
        public static List<RuntimeItem> Spares(Bag bag, string magType)
        {
            List<RuntimeItem> result = new List<RuntimeItem>();
            if (bag == null || string.IsNullOrEmpty(magType)) return result;

            foreach (Cell cell in bag.Content.CellList)
            {
                if (cell == null || cell.Available) continue;
                if (IsMagazine(cell.RootRuntimeItem) && MagType(cell.RootRuntimeItem) == magType)
                {
                    result.Add(cell.RootRuntimeItem);
                }
            }

            return result;
        }

        // EJECT: ---------------------------------------------------------------------------------

        /// <summary>
        /// Makes a magazine item holding 'rounds' and stores it: in 'first' (at 'at' when given),
        /// else 'second', else 'third', else on the floor at the character's feet. Returns the
        /// new item (null if it couldn't be made).
        /// </summary>
        public static RuntimeItem Eject(Character character, string magazineItemID, int rounds,
            Bag first, Vector2Int? at = null, Bag second = null, Bag third = null, bool forceDrop = false)
        {
            Item item = FindItem(magazineItemID);
            if (item == null)
            {
                Debug.LogWarning($"[Magazines] Magazine Item '{magazineItemID}' not found, its {rounds} rounds are lost.");
                return null;
            }

            Bag any = first ?? second ?? third;
            RuntimeItem magazine = item.CreateRuntimeItem(any != null ? any.Args : new Args(character != null ? character.gameObject : null));
            SetRounds(magazine, rounds);

            bool stored = !forceDrop && Store(magazine, first, at, second, third);
            if (!stored) DropAtFeet(character, any, magazine);

            EventEjected?.Invoke(character, rounds, !stored);
            return magazine;
        }

        /// <summary>Puts an item in the first bag that takes it ('at' is tried first in 'first').</summary>
        public static bool Store(RuntimeItem item, Bag first, Vector2Int? at, Bag second = null, Bag third = null)
        {
            if (item == null) return false;
            if (first != null && at.HasValue && at.Value != TBagContent.INVALID && first.Content.Add(item, at.Value, false)) return true;

            foreach (Bag bag in new[] { first, second, third })
            {
                if (bag != null && bag.Content.Add(item, false) != TBagContent.INVALID) return true;
            }

            return false;
        }

        public static GameObject DropAtFeet(Character character, Bag bag, RuntimeItem item)
        {
            Transform origin = character != null ? character.transform : bag != null && bag.Wearer != null ? bag.Wearer.transform : null;
            if (origin == null) return null;

            Vector2 offset = UnityEngine.Random.insideUnitCircle * 0.4f;
            Vector3 point = origin.position + origin.forward * 0.3f + new Vector3(offset.x, 0.1f, offset.y);
            Quaternion rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);

            // same as a drop from the bag: the pickup prefab reads Bags > Last Dropped when it spawns,
            // and the player's "my-last-dropped" Local Name Variable (set by the bags' drop triggers)
            Item.LastItemDropped = item;
            SetLastDropped(origin.gameObject, item);
            GameObject instance = Item.Drop(item, point, rotation);

            // a pickup with its own Bag holds the magazine itself: several drops in one frame
            // can't mix up "Last Dropped" then
            Bag pickupBag = instance != null ? instance.GetComponentInChildren<Bag>() : null;
            if (pickupBag != null && pickupBag.Content.Add(item, false) == TBagContent.INVALID)
            {
                Debug.LogWarning($"[Magazines] The pickup '{instance.name}' has a Bag with no room for '{item.Item.name}'.");
            }

            if (instance == null)
            {
                Debug.LogWarning($"[Magazines] '{item.Item.name}' can't be dropped (no Prefab, or Can Drop is off): " +
                                 $"it's lost. Give the magazine Item a prefab so it can land on the floor.");
            }

            return instance;
        }

        /// <summary>Local Name Variable (on the player) that the bags' drop triggers fill. Empty = don't set it.</summary>
        public static string LastDroppedVariable = "my-last-dropped";

        private static void SetLastDropped(GameObject owner, RuntimeItem item)
        {
            if (owner == null || string.IsNullOrEmpty(LastDroppedVariable)) return;

            foreach (LocalNameVariables variables in owner.GetComponentsInChildren<LocalNameVariables>(true))
            {
                if (!variables.Exists(LastDroppedVariable)) continue;
                variables.Set(LastDroppedVariable, item);
                return;
            }
        }

        /// <summary>
        /// Takes the magazine out of a gun as an item (Eject Magazine). Works for the equipped
        /// gun and for gun items sitting in the bag. Returns the rounds that were in it.
        /// </summary>
        public static int EjectFromGun(Character character, RuntimeItem gun)
        {
            if (!UsesMagazines(gun)) return 0;

            Bag bag = gun.Bag != null ? gun.Bag : BagOf(character);
            bool equipped = GunMagazineStore.IsEquipped(character, gun);

            ShooterWeapon weapon = equipped && character != null ? character.Combat.GetActiveWeapon<ShooterWeapon>() : null;
            ShooterMunition munition = weapon != null ? character.Combat.RequestMunition(weapon) as ShooterMunition : null;

            int rounds = munition != null ? munition.InMagazine : GunMagazineStore.Get(gun);
            string magazineID = LoadedMagazineID(gun, rounds);
            if (magazineID == null) return 0;

            if (munition != null)
            {
                munition.InMagazine = 0;
                GameObject model = character.Combat.RequestStance<ShooterStance>().Reloading.CurrentMagazine;
                if (model != null) UnityEngine.Object.Destroy(model);
            }

            GunMagazineStore.Save(gun, 0);
            GunMagazineStore.SetLoaded(gun, null);

            // a magazine goes to a free rig pocket first, then the bag the gun is in
            Bag rig = RigBagOf(character);
            Eject(character, magazineID, rounds, rig, null, bag, rig == null ? null : BagOf(character));
            return rounds;
        }

        // RELOAD FEED: ---------------------------------------------------------------------------

        private class Feed : IDemonMagazineFeed
        {
            public bool Handles(Character character, ShooterWeapon weapon, Args args) =>
                UsesMagazines(EquippedGun(character));

            public bool CanReload(Character character, ShooterWeapon weapon, int inMagazine, Args args)
            {
                RuntimeItem gun = EquippedGun(character);
                return FindBest(character, MagType(gun), inMagazine, out _) != null;
            }

            public float SpeedMultiplier(Character character, ShooterWeapon weapon, int inMagazine, Args args)
            {
                RuntimeItem gun = EquippedGun(character);
                FindBest(character, MagType(gun), inMagazine, out Bag source);

                ChestRig rig = ChestRig.Of(character);
                bool fromBackpack = rig != null && source != null && source != rig.RigBag;

                EventReloadStart?.Invoke(character, fromBackpack);
                float speed = fromBackpack ? rig.BackpackReloadSpeed(args) : 1f;
                return FastReloads.TryGetValue(character, out float fast) ? speed * fast : speed;
            }

            public void OnRefused(Character character, ShooterWeapon weapon, Args args)
            {
                ShooterMunition munition = character.Combat.RequestMunition(weapon) as ShooterMunition;
                Log($"[Magazines] Reload refused: no spare magazine has more than the {munition?.InMagazine} rounds in the gun.");
                EventRefused?.Invoke(character);
            }

            public int Swap(Character character, ShooterWeapon weapon, int inMagazine, Args args)
            {
                try
                {
                    return this.DoSwap(character, inMagazine);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    return inMagazine;
                }
            }

            private int DoSwap(Character character, int inMagazine)
            {
                RuntimeItem gun = EquippedGun(character);
                string magType = MagType(gun);

                // picked now, not when the reload started: the bags may have changed meanwhile
                RuntimeItem best = FindBest(character, magType, inMagazine, out Bag source);
                if (best == null)
                {
                    Log($"[Magazines] Swap: no fuller magazine any more (gun has {inMagazine}).");
                    return inMagazine;
                }

                int newRounds = GetRounds(best);
                string newID = best.ItemID.String;
                string oldID = LoadedMagazineID(gun, inMagazine, newID);

                Vector2Int freed = source.Content.FindPosition(best.RuntimeID);
                bool removed = source.Content.Remove(best) != null;
                if (!removed && source.Content is BagContentGrid grid)
                {
                    grid.RehomeCutOffItems(); // the magazine had lost its square in an earlier resize
                    if (best.Bag != source) return inMagazine;
                    freed = source.Content.FindPosition(best.RuntimeID);
                    removed = source.Content.Remove(best) != null;
                }

                if (!removed)
                {
                    Debug.LogWarning($"[Magazines] Swap: couldn't take the magazine out of {source.name}.");
                    return inMagazine;
                }

                // the old magazine goes into the space the new one left, else the other bag,
                // else the floor
                if (oldID != null)
                {
                    Bag rig = RigBagOf(character);
                    Bag backpack = BagOf(character);
                    Bag other = source == rig ? backpack : rig;
                    // fast reload: the old magazine is dropped on the floor
                    Eject(character, oldID, inMagazine, source, freed, other, null, IsFast(character));
                }

                GunMagazineStore.SetLoaded(gun, newID);
                GunMagazineStore.Save(gun, newRounds);

                Log($"[Magazines] Swap: {inMagazine} out, {newRounds} in (from {source.name}).");
                EventSwapped?.Invoke(character, newRounds);
                return newRounds;
            }
        }
    }
}
