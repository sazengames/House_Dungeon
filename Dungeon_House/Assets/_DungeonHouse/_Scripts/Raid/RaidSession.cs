using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DemonIncursion.Raid
{
    public enum RaidResult
    {
        None,
        Extracted,
        Killed,
        MissingInAction
    }

    /// <summary>
    /// What survives between the hub and a raid: the bags marked with Raid Bag Persistence
    /// (player inventory, secure pouch, stash) and how the last raid ended.
    ///  - Deploy: remembers every bag and loads the raid scene.
    ///  - Extracted: remembers every bag (with the loot) and loads the hub.
    ///  - Killed / MIA: bags marked "Lose On Death" come back empty; the rest (pouch, stash) are kept.
    /// Lives for the whole play session (not written to save files).
    /// </summary>
    public static class RaidSession
    {
        private static readonly Dictionary<string, BagSnapshot> SNAPSHOTS = new Dictionary<string, BagSnapshot>();
        private static readonly HashSet<string> WIPE = new HashSet<string>();
        private static readonly List<RaidBagPersistence> BAGS = new List<RaidBagPersistence>();

        // PROPERTIES: ----------------------------------------------------------------------------

        public static bool InRaid { get; private set; }

        public static RaidResult LastResult { get; private set; } = RaidResult.None;
        public static string LastExit { get; private set; } = string.Empty;
        public static float LastDuration { get; private set; }

        /// <summary>True from the end of a raid until the hub has shown the result once.</summary>
        public static bool ResultPending { get; set; }

        public static event Action EventRaidStart;
        public static event Action<RaidResult> EventRaidEnd;

        // REGISTRY: ------------------------------------------------------------------------------

        internal static void Register(RaidBagPersistence bag)
        {
            if (bag != null && !BAGS.Contains(bag)) BAGS.Add(bag);
        }

        internal static void Unregister(RaidBagPersistence bag) => BAGS.Remove(bag);

        /// <summary>Remembers this bag's contents under its key.</summary>
        internal static void Capture(string key, Bag bag)
        {
            if (string.IsNullOrEmpty(key) || bag == null) return;
            SNAPSHOTS[key] = BagSnapshot.Capture(bag);
        }

        /// <summary>Puts the remembered contents back (or empties it after a death).</summary>
        internal static void Restore(string key, Bag bag)
        {
            if (string.IsNullOrEmpty(key) || bag == null) return;

            if (WIPE.Remove(key))
            {
                _ = WipeAndRemember(key, bag);
                return;
            }

            if (SNAPSHOTS.TryGetValue(key, out BagSnapshot snapshot)) snapshot?.Restore(bag);
        }

        public static void CaptureAll()
        {
            // The equipped gun's loaded rounds live on the character, not the item: copy them
            // onto the item first, or the magazine comes back empty in the next scene.
            GunMagazineStore.SaveEquipped();

            foreach (RaidBagPersistence bag in BAGS)
            {
                if (bag != null) Capture(bag.Key, bag.Bag);
            }
        }

        // RAID FLOW: -----------------------------------------------------------------------------

        /// <summary>Leaves the hub: remembers every bag and loads the raid scene.</summary>
        public static void Deploy(string raidScene)
        {
            CaptureAll();
            WIPE.Clear();
            ResultPending = false;
            Load(raidScene);
        }

        /// <summary>Called by the Raid Director when the raid scene starts.</summary>
        public static void BeginRaid()
        {
            InRaid = true;
            LastResult = RaidResult.None;
            LastExit = string.Empty;
            EventRaidStart?.Invoke();
        }

        /// <summary>
        /// Death / missing in action: right away, unequips everything on the bags marked
        /// Lose On Death (the gun leaves the player's hands, the ammo HUD clears) and empties
        /// them. The hub empties them again on arrival, in case anything was missed.
        /// </summary>
        public static void LoseGear()
        {
            foreach (RaidBagPersistence bag in BAGS.ToArray())
            {
                if (bag != null && bag.LoseOnDeath && bag.Bag != null) _ = Wipe(bag.Bag);
            }
        }

        /// <summary>Ends the raid and goes back to the hub (empty hub scene = stay).</summary>
        public static void EndRaid(RaidResult result, string exitName, float duration, string hubScene)
        {
            CaptureAll();

            if (result != RaidResult.Extracted)
            {
                foreach (RaidBagPersistence bag in BAGS)
                {
                    if (bag != null && bag.LoseOnDeath) WIPE.Add(bag.Key);
                }
            }

            InRaid = false;
            LastResult = result;
            LastExit = exitName ?? string.Empty;
            LastDuration = duration;
            ResultPending = true;

            EventRaidEnd?.Invoke(result);
            Load(hubScene);
        }

        /// <summary>Forgets everything (new game).</summary>
        public static void Reset()
        {
            SNAPSHOTS.Clear();
            WIPE.Clear();
            InRaid = false;
            LastResult = RaidResult.None;
            LastExit = string.Empty;
            ResultPending = false;
        }

        // HELPERS: -------------------------------------------------------------------------------

        private static void Load(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogError($"[Raid] Scene '{scene}' isn't in File > Build Profiles > Scene List");
                return;
            }

            SceneManager.LoadScene(scene);
        }

        private static async Task WipeAndRemember(string key, Bag bag)
        {
            await Wipe(bag);
            if (bag != null) SNAPSHOTS[key] = BagSnapshot.Capture(bag);
        }

        // Unequips everything first (waiting for each unequip to finish, so the gun really
        // leaves the character's hands and the ammo HUD clears), then removes every item and
        // forgets the rounds saved in their magazines. Wealth (money) is kept.
        private static async Task Wipe(Bag bag)
        {
            if (bag == null) return;

            for (int i = 0; i < bag.Equipment.Count; ++i)
            {
                try
                {
                    await bag.Equipment.UnequipFromIndex(i);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }

                if (bag == null) return;
            }

            // Anything the character still holds (a weapon whose item is already gone)
            Character character = bag.Wearer != null ? bag.Wearer.GetComponent<Character>() : null;
            if (character != null)
            {
                foreach (Weapon weapon in character.Combat.Weapons)
                {
                    if (weapon?.Asset != null) await character.Combat.Unequip(weapon.Asset, new Args(character.gameObject));
                }

                GunMagazineStore.SetEquipped(character, null);
            }

            if (bag == null) return;
            int removed = 0;
            foreach (Cell cell in bag.Content.CellList)
            {
                int guard = 0;
                while (cell != null && !cell.Available && guard++ < 999)
                {
                    RuntimeItem item = cell.Peek();
                    GunMagazineStore.Forget(item);
                    if (bag.Content.Remove(item) == null) break;
                    removed++;
                }
            }

            int held = character != null ? character.Combat.Weapons.Length : 0;
            Debug.Log($"[Raid] Gear lost from '{bag.name}': {removed} items removed, weapons still held: {held}", bag);
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnEnterPlayMode]
        private static void ResetStatics()
        {
            Reset();
            BAGS.Clear();
            EventRaidStart = null;
            EventRaidEnd = null;
        }
#endif
    }
}
