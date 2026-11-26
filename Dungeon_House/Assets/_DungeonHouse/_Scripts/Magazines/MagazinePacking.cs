// DEMON INCURSION: packing magazines (reload plan, phase 4) and the R key (tap / double tap / hold).
// Packing fills the SPARE magazines (rig and backpack, never the one in the gun) from loose rounds
// of the same caliber, then evens out partial spares so there are as many full ones as possible,
// fullest first. It goes round by round: each round takes Time Per Round. The player can't walk
// while packing; moving, sprinting, shooting or getting hit stops it, and the rounds already
// moved stay where they are. When it finishes, the fullest magazines move into the chest rig.
//
// Loose rounds: items with a "caliber" number property that aren't magazines (each item in a
// stack is one round). Magazines: give them the same "caliber" number as their rounds.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EmeraldGC2;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using GameCreator.Runtime.Shooter;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DemonIncursion
{
    [Serializable]
    public class MagazinePackSettings
    {
        [Tooltip("Seconds per round moved (a Global/Local variable can drive it)")]
        public PropertyGetDecimal TimePerRound = GetDecimalDecimal.Create(0.15f);

        [Tooltip("Seconds before the first round (getting the magazines out)")]
        public PropertyGetDecimal StartTime = GetDecimalDecimal.Create(0.3f);

        [Tooltip("Only the magazines that fit the gun in hand. Off = every magazine")]
        public bool OnlyEquippedGun = true;

        [Tooltip("When packing finishes, the fullest magazines move into the chest rig")]
        public bool FillRigWithFullest = true;

        [Header("Gesture")]
        [Tooltip("Played (and repeated) while packing. Empty = none")]
        public AnimationClip Gesture;
        public AvatarMask Mask;
        public float GestureSpeed = 1f;
        public float TransitionIn = 0.15f;
        public float TransitionOut = 0.2f;

        [Header("Interrupted By (Input Actions from InputSystem_Actions_ZZ)")]
        public InputActionReference Move;
        public InputActionReference Sprint;
        public InputActionReference Fire;
        [Tooltip("Getting hit stops packing")]
        public bool InterruptOnHit = true;
    }

    public static class MagazinePacking
    {
        public const string CALIBER = "caliber";

        public static event Action<Character> EventStart;
        public static event Action<Character> EventFinish;
        public static event Action<Character> EventInterrupted;

        private class Run
        {
            public int Total;
            public int Done;
            public bool Interrupted;
            public bool HitInterrupts;
            public float NextGesture;
        }

        private static readonly Dictionary<Character, Run> Runs = new Dictionary<Character, Run>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            Runs.Clear();
            EventStart = null;
            EventFinish = null;
            EventInterrupted = null;

            EmeraldGC2Player.EventDamageIncoming -= OnPlayerHit;
            EmeraldGC2Player.EventDamageIncoming += OnPlayerHit;
        }

        private static void OnPlayerHit(EmeraldGC2Player player, GameObject attacker)
        {
            if (player == null) return;
            Character character = player.GetComponent<Character>();
            if (character != null && Runs.TryGetValue(character, out Run run) && run.HitInterrupts) run.Interrupted = true;
        }

        // STATE: ---------------------------------------------------------------------------------

        public static bool IsPacking(Character character) => character != null && Runs.ContainsKey(character);

        /// <summary>0 to 1 while packing, 0 when not.</summary>
        public static float Progress(Character character) =>
            character != null && Runs.TryGetValue(character, out Run run) && run.Total > 0
                ? Mathf.Clamp01(run.Done / (float) run.Total)
                : 0f;

        public static void Interrupt(Character character)
        {
            if (character != null && Runs.TryGetValue(character, out Run run)) run.Interrupted = true;
        }

        // HELPERS: -------------------------------------------------------------------------------

        public static int Caliber(RuntimeItem item) =>
            MagazineInventory.AssetProp(item, CALIBER, out RuntimeProperty p) ? Mathf.RoundToInt(p.Number) : 0;

        public static bool IsLooseRound(RuntimeItem item) =>
            item != null && !MagazineInventory.IsMagazine(item) && Caliber(item) > 0;

        /// <summary>Loose rounds of each caliber in the bag.</summary>
        public static Dictionary<int, int> LooseRounds(Bag bag)
        {
            Dictionary<int, int> result = new Dictionary<int, int>();
            if (bag == null) return result;

            foreach (Cell cell in bag.Content.CellList)
            {
                if (cell == null || cell.Available || !IsLooseRound(cell.RootRuntimeItem)) continue;
                if (bag.Equipment.IsEquipped(cell.RootRuntimeItem)) continue;

                int caliber = Caliber(cell.RootRuntimeItem);
                result.TryGetValue(caliber, out int count);
                result[caliber] = count + cell.Count;
            }

            return result;
        }

        private static bool TakeLooseRound(Bag bag, int caliber)
        {
            foreach (Cell cell in bag.Content.CellList)
            {
                if (cell == null || cell.Available || !IsLooseRound(cell.RootRuntimeItem)) continue;
                if (Caliber(cell.RootRuntimeItem) != caliber) continue;
                if (bag.Equipment.IsEquipped(cell.RootRuntimeItem)) continue;

                return bag.Content.Remove(cell.Peek()) != null;
            }

            return false;
        }

        /// <summary>The spare magazines packing works on (rig and backpack).</summary>
        public static List<RuntimeItem> Magazines(Character character, bool onlyEquippedGun)
        {
            List<RuntimeItem> result = new List<RuntimeItem>();
            string magType = null;

            if (onlyEquippedGun)
            {
                RuntimeItem gun = MagazineInventory.EquippedGun(character);
                if (!MagazineInventory.UsesMagazines(gun)) return result;
                magType = MagazineInventory.MagType(gun);
            }

            foreach (Bag bag in new[] { MagazineInventory.RigBagOf(character), MagazineInventory.BagOf(character) })
            {
                if (bag == null) continue;
                foreach (Cell cell in bag.Content.CellList)
                {
                    if (cell == null || cell.Available) continue;
                    RuntimeItem item = cell.RootRuntimeItem;
                    if (!MagazineInventory.IsMagazine(item)) continue;
                    if (magType != null && MagazineInventory.MagType(item) != magType) continue;
                    result.Add(item);
                }
            }

            return result;
        }

        // PLAN: one step = one round moved -------------------------------------------------------

        private struct Step
        {
            public int Target;  // magazine index that gets a round
            public int Donor;   // magazine index that gives it, or -1 for a loose round
        }

        // Fullest magazine that still has room (and, for loose rounds, whose caliber has some left).
        private static bool NextStep(int[] rounds, int[] capacity, int[] caliber, Dictionary<int, int> loose, out Step step)
        {
            step = default;

            // 1. loose rounds first
            int best = -1;
            for (int i = 0; i < rounds.Length; i++)
            {
                if (rounds[i] >= capacity[i]) continue;
                if (caliber[i] <= 0 || !loose.TryGetValue(caliber[i], out int left) || left <= 0) continue;
                if (best < 0 || rounds[i] > rounds[best]) best = i;
            }

            if (best >= 0)
            {
                step = new Step { Target = best, Donor = -1 };
                return true;
            }

            // 2. then even out: the fullest partial magazine takes from the emptiest one
            int target = -1;
            for (int i = 0; i < rounds.Length; i++)
            {
                if (rounds[i] >= capacity[i] || rounds[i] <= 0) continue;
                if (target < 0 || rounds[i] > rounds[target]) target = i;
            }

            if (target < 0) return false;

            int donor = -1;
            for (int i = 0; i < rounds.Length; i++)
            {
                if (i == target || rounds[i] <= 0) continue;
                if (caliber[i] != caliber[target]) continue;
                if (rounds[i] > rounds[target]) continue;
                if (rounds[i] == rounds[target] && i < target) continue; // ties: the later one gives
                if (donor < 0 || rounds[i] < rounds[donor]) donor = i;
            }

            if (donor < 0) return false;

            step = new Step { Target = target, Donor = donor };
            return true;
        }

        private static void Apply(int[] rounds, Dictionary<int, int> loose, int[] caliber, Step step)
        {
            rounds[step.Target]++;
            if (step.Donor >= 0) rounds[step.Donor]--;
            else loose[caliber[step.Target]]--;
        }

        /// <summary>How many rounds a pack would move right now (0 = nothing to do).</summary>
        public static int RoundsToMove(Character character, bool onlyEquippedGun)
        {
            List<RuntimeItem> magazines = Magazines(character, onlyEquippedGun);
            if (magazines.Count == 0) return 0;

            Snapshot(magazines, out int[] rounds, out int[] capacity, out int[] caliber);
            Dictionary<int, int> loose = LooseRounds(MagazineInventory.BagOf(character));

            int count = 0;
            while (count < 10000 && NextStep(rounds, capacity, caliber, loose, out Step step))
            {
                Apply(rounds, loose, caliber, step);
                count++;
            }

            return count;
        }

        private static void Snapshot(List<RuntimeItem> magazines, out int[] rounds, out int[] capacity, out int[] caliber)
        {
            rounds = new int[magazines.Count];
            capacity = new int[magazines.Count];
            caliber = new int[magazines.Count];

            for (int i = 0; i < magazines.Count; i++)
            {
                rounds[i] = MagazineInventory.GetRounds(magazines[i]);
                capacity[i] = MagazineInventory.GetCapacity(magazines[i]);
                caliber[i] = Caliber(magazines[i]);
            }
        }

        /// <summary>What packing sees: the gun, the spare magazines and the loose rounds (for the log).</summary>
        public static string Describe(Character character, bool onlyEquippedGun)
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();

            RuntimeItem gun = MagazineInventory.EquippedGun(character);
            text.Append(gun == null
                ? "Gun: none recorded (Restore Gun Magazine must run when the gun is equipped). "
                : $"Gun: {gun.Item.name}, mag-type {MagazineInventory.MagType(gun) ?? "0 (no magazines)"}. ");

            Bag backpack = MagazineInventory.BagOf(character);
            Bag rig = MagazineInventory.RigBagOf(character);
            text.Append($"Backpack: {(backpack != null ? backpack.name : "none")}, rig bag: {(rig != null ? rig.name : "none")}. ");

            List<RuntimeItem> magazines = Magazines(character, onlyEquippedGun);
            text.Append($"Spare magazines{(onlyEquippedGun ? " for this gun" : "")}: {magazines.Count}");
            foreach (RuntimeItem magazine in magazines)
            {
                text.Append($" [{magazine.Item.name} {MagazineInventory.GetRounds(magazine)}/{MagazineInventory.GetCapacity(magazine)}" +
                            $" caliber {Caliber(magazine)} mag-type {MagazineInventory.MagType(magazine)}]");
            }

            text.Append(". Loose rounds:");
            Dictionary<int, int> loose = LooseRounds(backpack);
            if (loose.Count == 0) text.Append(" none");
            foreach (KeyValuePair<int, int> entry in loose) text.Append($" caliber {entry.Key} x{entry.Value}");

            if (backpack != null)
            {
                text.Append(". Other items in the backpack:");
                foreach (Cell cell in backpack.Content.CellList)
                {
                    if (cell == null || cell.Available) continue;
                    RuntimeItem item = cell.RootRuntimeItem;
                    if (MagazineInventory.IsMagazine(item) || IsLooseRound(item)) continue;
                    text.Append($" {item.Item.name} x{cell.Count} (caliber {Caliber(item)})");
                }
            }

            return text.ToString();
        }

        // PACK: ----------------------------------------------------------------------------------

        /// <summary>Packs the character's spare magazines. Returns true if it finished (not interrupted).</summary>
        public static async Task<bool> Pack(Character character, MagazinePackSettings settings, Args args)
        {
            if (character == null || settings == null || IsPacking(character)) return false;
            if (character.IsDead) return false;

            ShooterStance stance = character.Combat.RequestStance<ShooterStance>();
            if (stance != null && stance.Reloading.IsReloading) return false;

            int total = RoundsToMove(character, settings.OnlyEquippedGun);
            if (total <= 0)
            {
                MagazineInventory.Log("[Magazines] Nothing to pack. " + Describe(character, settings.OnlyEquippedGun));
                if (settings.FillRigWithFullest) FillRig(character, settings.OnlyEquippedGun);
                return true;
            }

            Run run = new Run { Total = total, HitInterrupts = settings.InterruptOnHit };
            Runs[character] = run;

            bool wasControllable = character.Player.IsControllable;
            character.Player.IsControllable = false;

            HashSet<RuntimeItem> touched = new HashSet<RuntimeItem>();
            int fromLoose = 0;
            EventStart?.Invoke(character);

            try
            {
                if (!await Wait(character, settings, (float) settings.StartTime.Get(args), run)) return false;

                Bag backpack = MagazineInventory.BagOf(character);

                while (run.Done < run.Total)
                {
                    // re-read the bags every round: things may have changed
                    List<RuntimeItem> magazines = Magazines(character, settings.OnlyEquippedGun);
                    Snapshot(magazines, out int[] rounds, out int[] capacity, out int[] caliber);
                    Dictionary<int, int> loose = LooseRounds(backpack);

                    if (!NextStep(rounds, capacity, caliber, loose, out Step step)) break;

                    if (!await Wait(character, settings, (float) settings.TimePerRound.Get(args), run)) return false;

                    RuntimeItem target = magazines[step.Target];
                    if (step.Donor >= 0)
                    {
                        RuntimeItem donor = magazines[step.Donor];
                        MagazineInventory.SetRounds(donor, MagazineInventory.GetRounds(donor) - 1);
                        touched.Add(donor);
                    }
                    else if (!TakeLooseRound(backpack, caliber[step.Target]))
                    {
                        break;
                    }
                    else
                    {
                        fromLoose++;
                    }

                    MagazineInventory.SetRounds(target, MagazineInventory.GetRounds(target) + 1);
                    touched.Add(target);
                    run.Done++;
                }

                if (settings.FillRigWithFullest) FillRig(character, settings.OnlyEquippedGun);
                MagazineInventory.Log($"[Magazines] Packed {run.Done} rounds ({fromLoose} from loose rounds, the rest moved " +
                          $"between magazines). Magazines with caliber 0 can't take loose rounds.");
                return true;
            }
            finally
            {
                Runs.Remove(character);
                if (character != null)
                {
                    if (settings.Gesture != null) character.Gestures.Stop(settings.Gesture, 0f, settings.TransitionOut);
                    if (wasControllable && !character.IsDead) character.Player.IsControllable = true;
                    Refresh(touched);

                    if (run.Interrupted) EventInterrupted?.Invoke(character);
                    else EventFinish?.Invoke(character);
                }
            }
        }

        // Waits, keeping the gesture going and watching for interruptions. False = interrupted.
        private static async Task<bool> Wait(Character character, MagazinePackSettings settings, float seconds, Run run)
        {
            float end = Time.time + Mathf.Max(0f, seconds);

            do
            {
                if (character == null || character.IsDead || ApplicationManager.IsExiting) run.Interrupted = true;
                if (Pressed(settings.Fire) || Pressed(settings.Sprint) || Moving(settings.Move)) run.Interrupted = true;
                if (run.Interrupted) return false;

                if (settings.Gesture != null && Time.time >= run.NextGesture)
                {
                    float speed = Mathf.Max(0.05f, settings.GestureSpeed);
                    ConfigGesture config = new ConfigGesture(0f, settings.Gesture.length, speed, false,
                        settings.TransitionIn, settings.TransitionOut);
                    _ = character.Gestures.CrossFade(settings.Gesture, settings.Mask, BlendMode.Blend, config, true);
                    run.NextGesture = Time.time + Mathf.Max(0.1f, settings.Gesture.length / speed - settings.TransitionOut);
                }

                await Task.Yield();
            }
            while (Time.time < end);

            return true;
        }

        private static bool Pressed(InputActionReference reference) =>
            reference != null && reference.action != null && reference.action.IsPressed();

        private static bool Moving(InputActionReference reference)
        {
            if (reference == null || reference.action == null) return false;
            try
            {
                return reference.action.ReadValue<Vector2>().sqrMagnitude > 0.04f;
            }
            catch (InvalidOperationException)
            {
                return reference.action.IsPressed();
            }
        }

        // Rounds changed inside items: nudge each bag so its UI and weight update.
        private static void Refresh(HashSet<RuntimeItem> items)
        {
            foreach (RuntimeItem item in items)
            {
                Bag bag = item?.Bag;
                if (bag == null) continue;
                Vector2Int position = bag.Content.FindPosition(item.RuntimeID);
                if (position != TBagContent.INVALID) bag.Content.Move(position, position, false);
            }
        }

        // RIG: -----------------------------------------------------------------------------------

        /// <summary>Moves the fullest spare magazines into the chest rig (free pockets first, then swaps).</summary>
        public static void FillRig(Character character, bool onlyEquippedGun)
        {
            ChestRig rig = ChestRig.Of(character);
            if (rig == null || !rig.HasRig || rig.RigBag == null) return;

            Bag rigBag = rig.RigBag;
            Bag backpack = rig.Backpack;
            if (backpack == null) return;

            for (int guard = 0; guard < 64; guard++)
            {
                List<RuntimeItem> magazines = Magazines(character, onlyEquippedGun);
                RuntimeItem bestOut = null;
                RuntimeItem worstIn = null;

                foreach (RuntimeItem item in magazines)
                {
                    int rounds = MagazineInventory.GetRounds(item);
                    if (item.Bag == rigBag)
                    {
                        if (worstIn == null || rounds < MagazineInventory.GetRounds(worstIn)) worstIn = item;
                    }
                    else if (item.Bag == backpack)
                    {
                        if (bestOut == null || rounds > MagazineInventory.GetRounds(bestOut)) bestOut = item;
                    }
                }

                if (bestOut == null || MagazineInventory.GetRounds(bestOut) <= 0) return;

                if (rig.FreePockets() > 0)
                {
                    if (backpack.Content.Remove(bestOut) == null) return;
                    if (rigBag.Content.Add(bestOut, false) == TBagContent.INVALID)
                    {
                        backpack.Content.Add(bestOut, false);
                        return;
                    }

                    continue;
                }

                if (worstIn == null || MagazineInventory.GetRounds(bestOut) <= MagazineInventory.GetRounds(worstIn)) return;

                // swap them
                Vector2Int rigSpot = rigBag.Content.FindPosition(worstIn.RuntimeID);
                Vector2Int packSpot = backpack.Content.FindPosition(bestOut.RuntimeID);

                if (rigBag.Content.Remove(worstIn) == null) return;
                if (backpack.Content.Remove(bestOut) == null)
                {
                    rigBag.Content.Add(worstIn, rigSpot, false);
                    return;
                }

                bool inRig = rigBag.Content.Add(bestOut, rigSpot, false) ||
                             rigBag.Content.Add(bestOut, false) != TBagContent.INVALID;
                bool inPack = backpack.Content.Add(worstIn, packSpot, false) ||
                              backpack.Content.Add(worstIn, false) != TBagContent.INVALID;

                if (!inRig || !inPack)
                {
                    // undo whatever didn't work
                    if (inRig) rigBag.Content.Remove(bestOut);
                    if (inPack) backpack.Content.Remove(worstIn);
                    rigBag.Content.Add(worstIn, rigSpot, false);
                    backpack.Content.Add(bestOut, packSpot, false);
                    return;
                }
            }
        }
    }

    // R KEY: -------------------------------------------------------------------------------------

    /// <summary>Tap / double tap reload logic, shared by the input component and the instruction.</summary>
    public static class MagazineReloadControl
    {
        private class State
        {
            public float FirstTap = -999f;
            public bool Upgraded;
        }

        private static readonly Dictionary<Character, State> States = new Dictionary<Character, State>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => States.Clear();

        public static void Tap(Character character, float window, float fastSpeed)
        {
            if (character == null) return;
            if (MagazinePacking.IsPacking(character))
            {
                MagazineInventory.Log("[Magazines] Tap ignored: packing.");
                return;
            }

            ShooterStance stance = character.Combat.RequestStance<ShooterStance>();
            ShooterWeapon weapon = character.Combat.GetActiveWeapon<ShooterWeapon>();
            if (stance == null || weapon == null)
            {
                MagazineInventory.Log("[Magazines] Tap ignored: no shooter weapon in hand.");
                return;
            }

            if (!States.TryGetValue(character, out State state))
            {
                state = new State();
                States[character] = state;
            }

            float now = Time.time;
            bool secondTap = stance.Reloading.IsReloading
                             && !state.Upgraded
                             && now - state.FirstTap <= window
                             && MagazineInventory.UsesMagazines(MagazineInventory.EquippedGun(character));

            if (secondTap)
            {
                MagazineInventory.Log("[Magazines] Second tap: fast reload.");
                state.Upgraded = true;
                _ = Fast(character, stance, weapon, fastSpeed);
            }
            else if (!stance.Reloading.IsReloading)
            {
                MagazineInventory.Log("[Magazines] Tap: reload.");
                state.FirstTap = now;
                state.Upgraded = false;
                _ = stance.Reload(weapon);
            }
            else
            {
                MagazineInventory.Log("[Magazines] Tap ignored: already reloading.");
            }
        }

        // Stops the normal reload (before it swapped anything) and starts it again, fast.
        private static async Task Fast(Character character, ShooterStance stance, ShooterWeapon weapon, float speed)
        {
            stance.StopReload(weapon, CancelReason.ForceStop);

            float timeout = Time.time + 2f;
            while (stance.Reloading.IsReloading && Time.time < timeout) await Task.Yield();
            if (character == null || stance.Reloading.IsReloading) return;

            // the old magazine falls out now, not at the end of the reload
            MagazineInventory.DropLoadedMagazine(character);

            MagazineInventory.SetFast(character, speed);
            try
            {
                await stance.Reload(weapon);
            }
            finally
            {
                MagazineInventory.ClearFast(character);
            }
        }
    }
}
