using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Inventory;
using GameCreator.Runtime.Shooter;
using System;
using System.Collections.Generic;
using UnityEngine;


[Serializable]
public class GunMagazineSaveData
{
    public List<string> ids = new List<string>();
    public List<int> rounds = new List<int>();

    // which magazine item is in each gun (gun runtime id -> magazine Item ID)
    public List<string> loadedGuns = new List<string>();
    public List<string> loadedMagazines = new List<string>();
}
public static class GunMagazineStore
{
    private static readonly Dictionary<string, int> Saved = new Dictionary<string, int>();
    private static readonly Dictionary<Character, string> Equipped = new Dictionary<Character, string>();
    private static readonly Dictionary<string, string> Loaded = new Dictionary<string, string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Saved.Clear();
        Equipped.Clear();
        Loaded.Clear();
    }

    // LOADED MAGAZINE: which magazine item sits in a gun ---------------------------------------

    /// <summary>Item ID of the magazine in this gun, or null when no magazine is recorded.</summary>
    public static string GetLoaded(RuntimeItem gun) =>
        gun != null && Loaded.TryGetValue(gun.RuntimeID.String, out string id) && !string.IsNullOrEmpty(id) ? id : null;

    /// <summary>Records the magazine in a gun. Null or empty = no magazine.</summary>
    public static void SetLoaded(RuntimeItem gun, string magazineItemID)
    {
        if (gun == null) return;
        if (string.IsNullOrEmpty(magazineItemID)) Loaded.Remove(gun.RuntimeID.String);
        else Loaded[gun.RuntimeID.String] = magazineItemID;
    }

    /// <summary>Runtime ID of the gun item a character has equipped (set by Restore Gun Magazine).</summary>
    public static string EquippedID(Character character) =>
        character != null && Equipped.TryGetValue(character, out string id) ? id : null;

    public static void Save(RuntimeItem item, int rounds) => Saved[item.RuntimeID.String] = rounds;

    public static int Get(RuntimeItem item) =>
        Saved.TryGetValue(item.RuntimeID.String, out int rounds) ? rounds : 0;

    /// <summary>Drops the saved rounds of an item that no longer exists (lost on death).</summary>
    public static void Forget(RuntimeItem item)
    {
        if (item == null) return;
        Saved.Remove(item.RuntimeID.String);
        Loaded.Remove(item.RuntimeID.String);
    }

    public static int Take(RuntimeItem item)
    {
        int rounds = Get(item);
        Saved[item.RuntimeID.String] = 0;
        return rounds;
    }

    public static void SetEquipped(Character character, RuntimeItem item)
    {
        if (character == null) return;
        Equipped[character] = item?.RuntimeID.String;
    }

    public static bool IsEquipped(Character character, RuntimeItem item) =>
        character != null
        && item != null
        && Equipped.TryGetValue(character, out string id)
        && id == item.RuntimeID.String;

    /// <summary>
    /// Copies the rounds in every equipped gun's magazine onto its item, so they survive a
    /// scene change (extracting, deploying). Restore Gun Magazine puts them back on equip.
    /// </summary>
    public static void SaveEquipped()
    {
        foreach (KeyValuePair<Character, string> entry in Equipped)
        {
            if (entry.Key == null || string.IsNullOrEmpty(entry.Value)) continue;

            ShooterWeapon weapon = entry.Key.Combat.GetActiveWeapon<ShooterWeapon>();
            if (weapon == null) continue;

            if (entry.Key.Combat.RequestMunition(weapon) is ShooterMunition munition)
            {
                Saved[entry.Value] = munition.InMagazine;
            }
        }
    }

    public static GunMagazineSaveData Export()
    {
        Dictionary<string, int> snapshot = new Dictionary<string, int>(Saved);

        // the equipped gun's rounds live in the weapon's munition, not in Saved
        foreach (KeyValuePair<Character, string> entry in Equipped)
        {
            if (entry.Key == null || string.IsNullOrEmpty(entry.Value)) continue;

            ShooterWeapon weapon = entry.Key.Combat.GetActiveWeapon<ShooterWeapon>();
            if (weapon == null) continue;

            if (entry.Key.Combat.RequestMunition(weapon) is ShooterMunition munition)
            {
                snapshot[entry.Value] = munition.InMagazine;
            }
        }

        GunMagazineSaveData data = new GunMagazineSaveData();
        foreach (KeyValuePair<string, int> entry in snapshot)
        {
            data.ids.Add(entry.Key);
            data.rounds.Add(entry.Value);
        }

        foreach (KeyValuePair<string, string> entry in Loaded)
        {
            data.loadedGuns.Add(entry.Key);
            data.loadedMagazines.Add(entry.Value);
        }

        return data;
    }

    public static void Import(GunMagazineSaveData data)
    {
        Saved.Clear();
        Loaded.Clear();
        if (data == null) return;

        int count = Math.Min(data.ids.Count, data.rounds.Count);
        for (int i = 0; i < count; i++) Saved[data.ids[i]] = data.rounds[i];

        if (data.loadedGuns != null && data.loadedMagazines != null)
        {
            int loaded = Math.Min(data.loadedGuns.Count, data.loadedMagazines.Count);
            for (int i = 0; i < loaded; i++) Loaded[data.loadedGuns[i]] = data.loadedMagazines[i];
        }

        // a gun that is already equipped gets its loaded rounds applied right away
        foreach (KeyValuePair<Character, string> entry in Equipped)
        {
            if (entry.Key == null || string.IsNullOrEmpty(entry.Value)) continue;
            if (!Saved.TryGetValue(entry.Value, out int rounds)) continue;

            ShooterWeapon weapon = entry.Key.Combat.GetActiveWeapon<ShooterWeapon>();
            if (weapon == null) continue;

            if (entry.Key.Combat.RequestMunition(weapon) is ShooterMunition munition)
            {
                munition.InMagazine = rounds;
            }
        }
    }

}