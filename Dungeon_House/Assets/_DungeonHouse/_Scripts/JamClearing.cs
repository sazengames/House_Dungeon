using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using GameCreator.Runtime.Shooter;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;

namespace DemonIncursion
{
    /// <summary>
    /// Who is clearing a jam right now (the ammo HUD shows CLEARING JAM...), and the short-lived
    /// "just cleared" bonus that lowers a gun's jam chance. The bonus is read by the gun's Jam
    /// Chance when it's wrapped in "Scaled by Weapon Condition" with Apply Jam Relief on.
    /// </summary>
    public static class JamRelief
    {
        private struct Entry
        {
            public float Multiplier;
            public float Until;
        }

        private static readonly Dictionary<(Character, ShooterWeapon), Entry> RELIEF = new Dictionary<(Character, ShooterWeapon), Entry>();
        private static readonly HashSet<Character> CLEARING = new HashSet<Character>();

        public static bool IsClearing(Character character) => character != null && CLEARING.Contains(character);

        public static void BeginClearing(Character character)
        {
            if (character != null) CLEARING.Add(character);
        }

        public static void EndClearing(Character character)
        {
            if (character != null) CLEARING.Remove(character);
        }

        /// <summary>Jam chance x multiplier for this gun for the next seconds. Doesn't stack: a new one replaces the old.</summary>
        public static void Grant(Character character, ShooterWeapon weapon, float multiplier, float seconds)
        {
            if (character == null || weapon == null || seconds <= 0f) return;
            RELIEF[(character, weapon)] = new Entry
            {
                Multiplier = Mathf.Max(0f, multiplier),
                Until = Time.time + seconds
            };
        }

        /// <summary>Current jam multiplier (1 = no bonus).</summary>
        public static float Multiplier(Character character, ShooterWeapon weapon)
        {
            if (character == null || weapon == null) return 1f;
            if (!RELIEF.TryGetValue((character, weapon), out Entry entry)) return 1f;
            if (Time.time < entry.Until) return entry.Multiplier;

            RELIEF.Remove((character, weapon));
            return 1f;
        }

        /// <summary>Seconds of bonus left for this gun (0 = none).</summary>
        public static float TimeLeft(Character character, ShooterWeapon weapon)
        {
            if (character == null || weapon == null) return 0f;
            return RELIEF.TryGetValue((character, weapon), out Entry entry) ? Mathf.Max(0f, entry.Until - Time.time) : 0f;
        }

        /// <summary>
        /// Jam multiplier for the character in args.Self and its equipped Shooter weapon:
        /// 0 while the magazine is empty (dry fire can't jam), else the Clear Jam bonus (1 = none).
        /// </summary>
        public static float Multiplier(Args args)
        {
            GameObject self = args?.Self;
            Character character = self != null ? self.GetComponentInParent<Character>() : null;
            if (character == null) return 1f;

            ShooterWeapon weapon = character.Combat.GetActiveWeapon<ShooterWeapon>();
            if (weapon == null) return 1f;
            if (IsMagazineEmpty(character, weapon, args)) return 0f;

            return Multiplier(character, weapon);
        }

        /// <summary>The gun uses a magazine and it has no rounds (GC2 rolls the jam before it checks ammo).</summary>
        public static bool IsMagazineEmpty(Character character, ShooterWeapon weapon, Args args)
        {
            if (character == null || weapon == null) return false;
            if (!weapon.Magazine.GetHasMagazine(args)) return false;

            ShooterMunition munition = character.Combat.RequestMunition(weapon) as ShooterMunition;
            return munition != null && munition.InMagazine <= 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            RELIEF.Clear();
            CLEARING.Clear();
        }
    }

    // CLEAR JAM: ---------------------------------------------------------------------------------

    [Title("Clear Jam")]
    [Category("Shooter/Weapons/Clear Jam")]
    [Description("Clears the jam of the character's gun. The ammo HUD shows CLEARING JAM... while it " +
                 "happens (Clear Time, then the gun's Jam animation if it has one). Afterwards the gun " +
                 "jams less for a while")]
    [Parameter("Character", "Who clears the jam, usually the Player")]
    [Parameter("Clear Time", "Seconds spent clearing before the gun's Jam animation plays. 0 = only the animation")]
    [Parameter("Jam Reduction", "Percent off the jam chance afterwards. 25 = a quarter less (10% becomes 7.5%)")]
    [Parameter("Reduction Duration", "Seconds the lower jam chance lasts. Clearing again restarts it (doesn't stack)")]
    [Parameter("Wait To Complete", "Wait until the jam is cleared before the next instruction")]
    [Keywords("Jam", "Unjam", "Fix", "Clear", "Malfunction", "Shooter", "Gun", "Durability")]
    [Image(typeof(IconPistol), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionShooterClearJam : Instruction
    {
        [SerializeField] private PropertyGetGameObject m_Character = GetGameObjectPlayer.Create();
        [SerializeField] private PropertyGetDecimal m_ClearTime = GetDecimalDecimal.Create(1);
        [SerializeField] [Range(0f, 100f)] private float m_JamReduction = 25f;
        [SerializeField] private PropertyGetDecimal m_ReductionDuration = GetDecimalDecimal.Create(30);
        [SerializeField] private bool m_WaitToComplete = true;
        [Tooltip("Write the gun's real jam chance to the Console after each clear (for tuning)")]
        [SerializeField] private bool m_LogJamChance = true;

        public override string Title => $"Clear jam of {this.m_Character} (-{this.m_JamReduction:0.#}% jams for {this.m_ReductionDuration}s)";

        protected override async Task Run(Args args)
        {
            Character character = this.m_Character.Get<Character>(args);
            if (character == null) return;

            ShooterWeapon weapon = character.Combat.GetActiveWeapon<ShooterWeapon>();
            if (weapon == null) return;

            ShooterStance stance = character.Combat.RequestStance<ShooterStance>();
            WeaponData data = stance?.Get(weapon);
            if (data == null || !data.IsJammed || JamRelief.IsClearing(character)) return;

            float clearTime = Mathf.Max(0f, (float) this.m_ClearTime.Get(args));
            float multiplier = 1f - Mathf.Clamp01(this.m_JamReduction / 100f);
            float duration = Mathf.Max(0f, (float) this.m_ReductionDuration.Get(args));

            Task clearing = Clear(character, stance, weapon, clearTime, multiplier, duration, this.m_LogJamChance);
            if (this.m_WaitToComplete) await clearing;
        }

        private static readonly FieldInfo JAM_CHANCE = typeof(Jam).GetField("m_Chance", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>The chance GC2 will roll on the next shot, with what it's made of.</summary>
        private static void LogJamChance(Character character, ShooterWeapon weapon, WeaponData data)
        {
            float chance = -1f;
            if (JAM_CHANCE?.GetValue(weapon.Jam) is PropertyGetDecimal property)
                chance = (float) property.Get(data.WeaponArgs);

            Bag bag = WeaponDurability.GetBag(character.gameObject);
            RuntimeItem item = WeaponDurability.ActiveWeapon(bag, "durability", "damage", null);
            float condition = WeaponDurability.Condition(item, "durability", "max-durability");
            string itemJam = WeaponDurability.TryGetProperty(item, "jam-chance", out RuntimeProperty jam) ? jam.Number.ToString("0.###") : "none";

            string warning = chance >= 1f ? "  <-- 100% or more: every shot jams. Jam Chance is 0-1 (0.05 = 5%)." : "";
            Debug.Log($"[Clear Jam] {weapon.name}: next shot jams {chance * 100f:0.##}% of the time " +
                      $"(gun item: {(item != null ? item.Item.name : "not found")}, condition {condition * 100f:0}%, " +
                      $"item jam-chance {itemJam}, clear bonus x{JamRelief.Multiplier(character, weapon):0.##}){warning}", character);
        }

        private static async Task Clear(Character character, ShooterStance stance, ShooterWeapon weapon,
            float clearTime, float multiplier, float duration, bool log)
        {
            JamRelief.BeginClearing(character);
            try
            {
                float end = UnityEngine.Time.time + clearTime;
                while (UnityEngine.Time.time < end)
                {
                    if (character == null || !Application.isPlaying) return;
                    await Task.Yield();
                }

                if (character == null) return;
                await stance.Jamming.Fix(weapon);

                WeaponData data = stance.Get(weapon);
                if (data != null && !data.IsJammed)
                {
                    JamRelief.Grant(character, weapon, multiplier, duration);
                    if (log) LogJamChance(character, weapon, data);
                }
            }
            finally
            {
                JamRelief.EndClearing(character);
            }
        }
    }
}
