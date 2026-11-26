// DEMON INCURSION: magazines in the UI Toolkit inventory (reload plan, phase 5).
//  - Drag loose rounds onto a magazine to load it; drag a magazine onto loose rounds of the same
//    caliber to unload it; drag a magazine onto another to pour rounds across.
//  - Item menu: Load Rounds, Unload Rounds, Pack All Magazines, Move to Rig / Move to Backpack.
//    Guns that use magazines read "Eject Magazine" instead of "Unload Ammo".
//  - Tooltip: "Rounds 28 / 40 · 5.56×45mm" on magazines, the loaded magazine on guns.
//  - Magazine pictures show their round count and a fill bar.
//  - The chest rig column shows one square per pocket.
using System.Collections.Generic;
using DemonIncursion.UI.Toolkit;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using GameCreator.Runtime.Shooter;
using UnityEngine;

namespace DemonIncursion
{
    public static class MagazineInventoryUI
    {
        private static readonly Dictionary<int, Item> LooseItems = new Dictionary<int, Item>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            LooseItems.Clear();

            InventoryExtensions.MenuEntries.Add(new InventoryExtensions.MenuEntry
            {
                Name = "menuLoadRounds",
                Label = (bag, item) => $"Load Rounds ({Mathf.Min(Space(item), LooseFor(bag, item))})",
                Visible = (bag, item) => MagazineInventory.IsMagazine(item) && Space(item) > 0 && LooseFor(bag, item) > 0,
                Run = (bag, item) => LoadFromBackpack(bag, item),
            });

            InventoryExtensions.MenuEntries.Add(new InventoryExtensions.MenuEntry
            {
                Name = "menuUnloadRounds",
                Label = (bag, item) => $"Unload Rounds ({MagazineInventory.GetRounds(item)})",
                Visible = (bag, item) => MagazineInventory.IsMagazine(item) && MagazineInventory.GetRounds(item) > 0 &&
                                         LooseItem(MagazinePacking.Caliber(item)) != null,
                Run = (bag, item) => Unload(bag, item, null),
            });

            InventoryExtensions.MenuEntries.Add(new InventoryExtensions.MenuEntry
            {
                Name = "menuPackMagazines",
                Label = (bag, item) => "Pack All Magazines",
                Visible = (bag, item) => MagazineInventory.IsMagazine(item) && CharacterOf(bag) != null &&
                                         MagazinePacking.RoundsToMove(CharacterOf(bag), false) > 0,
                Run = (bag, item) => Pack(bag),
            });

            InventoryExtensions.MenuEntries.Add(new InventoryExtensions.MenuEntry
            {
                Name = "menuMoveToRig",
                Label = (bag, item) => "Move to Rig",
                Visible = (bag, item) =>
                {
                    ChestRig rig = ChestRig.Of(CharacterOf(bag));
                    return MagazineInventory.IsMagazine(item) && rig != null && rig.HasRig &&
                           item.Bag == rig.Backpack && rig.FreePockets() > 0;
                },
                Run = (bag, item) => Move(bag, item, true),
            });

            InventoryExtensions.MenuEntries.Add(new InventoryExtensions.MenuEntry
            {
                Name = "menuMoveToBackpack",
                Label = (bag, item) => "Move to Backpack",
                Visible = (bag, item) =>
                {
                    ChestRig rig = ChestRig.Of(CharacterOf(bag));
                    return MagazineInventory.IsMagazine(item) && rig != null && item.Bag == rig.RigBag;
                },
                Run = (bag, item) => Move(bag, item, false),
            });

            InventoryExtensions.UseText = (bag, item) => MagazineInventory.UsesMagazines(item) ? "Eject Magazine" : null;
            InventoryExtensions.TooltipLines = Tooltip;
            InventoryExtensions.CanCombine = CanCombine;
            InventoryExtensions.Combine = Combine;

            InventoryExtensions.FillBar = item =>
            {
                if (!MagazineInventory.IsMagazine(item)) return -1f;
                int capacity = MagazineInventory.GetCapacity(item);
                return capacity > 0 ? MagazineInventory.GetRounds(item) / (float) capacity : -1f;
            };

            InventoryExtensions.CountText = item =>
                MagazineInventory.IsMagazine(item) ? MagazineInventory.GetRounds(item).ToString() : null;

            InventoryExtensions.ColumnSlots = rigBag =>
            {
                ChestRig rig = ChestRig.OfRigBag(rigBag);
                return rig != null ? rig.Pockets : -1;
            };
        }

        // HELPERS: -------------------------------------------------------------------------------

        private static Character CharacterOf(Bag bag)
        {
            if (bag == null) return null;
            if (bag.Wearer != null)
            {
                Character wearer = bag.Wearer.GetComponent<Character>();
                if (wearer != null) return wearer;
            }

            Character parent = bag.GetComponentInParent<Character>();
            return parent != null ? parent : null;
        }

        private static int Space(RuntimeItem magazine) =>
            Mathf.Max(0, MagazineInventory.GetCapacity(magazine) - MagazineInventory.GetRounds(magazine));

        // Loose rounds of the magazine's caliber in the character's backpack.
        private static int LooseFor(Bag bag, RuntimeItem magazine)
        {
            int caliber = MagazinePacking.Caliber(magazine);
            if (caliber <= 0) return 0;

            Bag backpack = BackpackOf(bag);
            return MagazinePacking.LooseRounds(backpack).TryGetValue(caliber, out int count) ? count : 0;
        }

        private static Bag BackpackOf(Bag bag)
        {
            Character character = CharacterOf(bag);
            Bag backpack = character != null ? MagazineInventory.BagOf(character) : null;
            return backpack != null ? backpack : bag;
        }

        /// <summary>The loose-round Item with this caliber (first one in the catalogue).</summary>
        public static Item LooseItem(int caliber)
        {
            if (caliber <= 0) return null;
            if (LooseItems.TryGetValue(caliber, out Item cached)) return cached;

            Item found = null;
            foreach (Item item in Settings.From<InventoryRepository>().Items.List)
            {
                if (item == null) continue;
                try
                {
                    RuntimeItem probe = new RuntimeItem(item);
                    if (MagazinePacking.IsLooseRound(probe) && MagazinePacking.Caliber(probe) == caliber)
                    {
                        found = item;
                        break;
                    }
                }
                catch
                {
                    // an item that can't be read isn't a round
                }
            }

            LooseItems[caliber] = found;
            return found;
        }

        private static string CaliberName(int caliber)
        {
            Item item = LooseItem(caliber);
            return item != null ? item.Info.Name(null) : $"caliber {caliber}";
        }

        // Rounds changed inside an item: nudge its bag so the window redraws (and weight updates).
        private static void Touch(RuntimeItem item)
        {
            Bag bag = item?.Bag;
            if (bag == null) return;
            Vector2Int position = bag.Content.FindPosition(item.RuntimeID);
            if (position != TBagContent.INVALID) bag.Content.Move(position, position, false);
        }

        // LOAD / UNLOAD: -------------------------------------------------------------------------

        /// <summary>Loads loose rounds from a stack in a bag into a magazine. Returns how many.</summary>
        private static int LoadFromStack(Bag fromBag, RuntimeItem stackRoot, RuntimeItem magazine, int max)
        {
            if (fromBag == null || stackRoot == null) return 0;
            Vector2Int position = fromBag.Content.FindPosition(stackRoot.RuntimeID);
            if (position == TBagContent.INVALID) return 0;

            int loaded = 0;
            while (loaded < max)
            {
                Cell cell = fromBag.Content.GetContent(position);
                if (cell == null || cell.Available || !MagazinePacking.IsLooseRound(cell.RootRuntimeItem)) break;
                if (fromBag.Content.Remove(cell.Peek()) == null) break;
                loaded++;
            }

            if (loaded > 0)
            {
                MagazineInventory.SetRounds(magazine, MagazineInventory.GetRounds(magazine) + loaded);
                Touch(magazine);
            }

            return loaded;
        }

        private static void LoadFromBackpack(Bag bag, RuntimeItem magazine)
        {
            Bag backpack = BackpackOf(bag);
            int caliber = MagazinePacking.Caliber(magazine);
            if (backpack == null || caliber <= 0) return;

            int space = Space(magazine);
            foreach (Cell cell in backpack.Content.CellList)
            {
                if (space <= 0) break;
                if (cell == null || cell.Available) continue;

                RuntimeItem root = cell.RootRuntimeItem;
                if (!MagazinePacking.IsLooseRound(root) || MagazinePacking.Caliber(root) != caliber) continue;
                if (backpack.Equipment.IsEquipped(root)) continue;

                space -= LoadFromStack(backpack, root, magazine, space);
            }
        }

        /// <summary>
        /// Takes rounds out of a magazine as loose rounds: onto 'onto' first (a stack it was dropped
        /// on), then anywhere in the backpack. Rounds with no room stay in the magazine.
        /// </summary>
        private static int Unload(Bag bag, RuntimeItem magazine, RuntimeItem onto)
        {
            int caliber = MagazinePacking.Caliber(magazine);
            Item loose = LooseItem(caliber);
            if (loose == null) return 0;

            Bag backpack = BackpackOf(bag);
            Bag target = onto != null && onto.Bag != null ? onto.Bag : backpack;
            if (target == null) return 0;

            int rounds = MagazineInventory.GetRounds(magazine);
            int moved = 0;

            for (int i = 0; i < rounds; i++)
            {
                RuntimeItem round = loose.CreateRuntimeItem(target.Args);
                bool added = false;

                if (onto != null && onto.Bag == target)
                {
                    Vector2Int position = target.Content.FindPosition(onto.RuntimeID);
                    added = position != TBagContent.INVALID && target.Content.Add(round, position, true);
                }

                if (!added) added = target.Content.Add(round, true) != TBagContent.INVALID;
                if (!added && target != backpack && backpack != null) added = backpack.Content.Add(round, true) != TBagContent.INVALID;
                if (!added) break;

                moved++;
            }

            if (moved > 0)
            {
                MagazineInventory.SetRounds(magazine, rounds - moved);
                Touch(magazine);
            }

            if (moved < rounds) Debug.Log($"[Magazines] No room for {rounds - moved} rounds: they stay in the magazine.");
            return moved;
        }

        private static void Pack(Bag bag)
        {
            Character character = CharacterOf(bag);
            if (character == null) return;

            MagazineReloadInput input = character.GetComponentInChildren<MagazineReloadInput>();
            MagazinePackSettings source = input != null ? input.Packing : new MagazinePackSettings();

            // same settings as hold R, but every magazine (not just the gun in hand)
            MagazinePackSettings settings = new MagazinePackSettings
            {
                TimePerRound = source.TimePerRound,
                StartTime = source.StartTime,
                OnlyEquippedGun = false,
                FillRigWithFullest = source.FillRigWithFullest,
                Gesture = source.Gesture,
                Mask = source.Mask,
                GestureSpeed = source.GestureSpeed,
                TransitionIn = source.TransitionIn,
                TransitionOut = source.TransitionOut,
                Move = source.Move,
                Sprint = source.Sprint,
                Fire = source.Fire,
                InterruptOnHit = source.InterruptOnHit,
            };

            _ = MagazinePacking.Pack(character, settings, new Args(character.gameObject));
        }

        private static void Move(Bag bag, RuntimeItem magazine, bool toRig)
        {
            ChestRig rig = ChestRig.Of(CharacterOf(bag));
            if (rig == null || rig.RigBag == null || rig.Backpack == null) return;

            Bag from = magazine.Bag;
            Bag to = toRig ? rig.RigBag : rig.Backpack;
            if (from == null || from == to) return;
            if (toRig && rig.FreePockets() <= 0) return;
            if (!to.Content.CanAdd(magazine, false)) return;

            if (from.Content.Remove(magazine) == null) return;
            if (to.Content.Add(magazine, false) == TBagContent.INVALID) from.Content.Add(magazine, false);
        }

        // DRAG ONTO: -----------------------------------------------------------------------------

        private static bool CanCombine(Bag fromBag, RuntimeItem dragged, Bag toBag, RuntimeItem target)
        {
            bool draggedMag = MagazineInventory.IsMagazine(dragged);
            bool targetMag = MagazineInventory.IsMagazine(target);

            // loose rounds onto a magazine with room
            if (!draggedMag && targetMag)
            {
                return MagazinePacking.IsLooseRound(dragged) && Space(target) > 0 &&
                       MagazinePacking.Caliber(dragged) == MagazinePacking.Caliber(target);
            }

            if (!draggedMag || MagazineInventory.GetRounds(dragged) <= 0) return false;

            // a magazine onto loose rounds of its caliber: unload onto that stack
            if (!targetMag)
            {
                return MagazinePacking.IsLooseRound(target) &&
                       MagazinePacking.Caliber(target) == MagazinePacking.Caliber(dragged);
            }

            // a magazine onto another with room: pour rounds across
            return Space(target) > 0 && MagazinePacking.Caliber(target) == MagazinePacking.Caliber(dragged);
        }

        private static bool Combine(Bag fromBag, RuntimeItem dragged, Bag toBag, RuntimeItem target)
        {
            bool draggedMag = MagazineInventory.IsMagazine(dragged);
            bool targetMag = MagazineInventory.IsMagazine(target);

            if (!draggedMag && targetMag)
            {
                return LoadFromStack(fromBag, dragged, target, Space(target)) > 0;
            }

            if (!targetMag) return Unload(fromBag, dragged, target) > 0;

            int amount = Mathf.Min(Space(target), MagazineInventory.GetRounds(dragged));
            if (amount <= 0) return false;

            MagazineInventory.SetRounds(dragged, MagazineInventory.GetRounds(dragged) - amount);
            MagazineInventory.SetRounds(target, MagazineInventory.GetRounds(target) + amount);
            Touch(dragged);
            Touch(target);
            return true;
        }

        // TOOLTIP: -------------------------------------------------------------------------------

        private static string Tooltip(Bag bag, RuntimeItem item)
        {
            if (MagazineInventory.IsMagazine(item))
            {
                int caliber = MagazinePacking.Caliber(item);
                string kind = caliber > 0 ? $" · {CaliberName(caliber)}" : string.Empty;
                return $"Rounds {MagazineInventory.GetRounds(item)} / {MagazineInventory.GetCapacity(item)}{kind}";
            }

            if (MagazineInventory.UsesMagazines(item))
            {
                Character character = CharacterOf(bag);
                int rounds = GunMagazineStore.Get(item);

                if (character != null && GunMagazineStore.IsEquipped(character, item))
                {
                    ShooterWeapon weapon = character.Combat.GetActiveWeapon<ShooterWeapon>();
                    if (weapon != null && character.Combat.RequestMunition(weapon) is ShooterMunition munition)
                    {
                        rounds = munition.InMagazine;
                    }
                }

                string magazineID = MagazineInventory.LoadedMagazineID(item, rounds);
                if (magazineID == null) return "No magazine";

                Item magazine = MagazineInventory.FindItem(magazineID);
                int capacity = MagazineInventory.GetCapacity(magazineID);
                return $"Magazine {rounds} / {capacity}{(magazine != null ? $" ({magazine.Info.Name(null)})" : string.Empty)}";
            }

            if (MagazinePacking.IsLooseRound(item)) return "Drag onto a magazine to load it";
            return null;
        }
    }
}
