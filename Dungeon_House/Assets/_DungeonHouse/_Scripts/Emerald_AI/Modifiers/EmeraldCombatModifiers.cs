// DEMON INCURSION: per-AI combat modifiers for Emerald AI.
// Put it on an Emerald AI to give that AI its own accuracy, damage, toughness, fire rate and
// status-effect odds, even when it shares ability assets with other AIs. Values can be changed
// during play (GC2 instructions under "Emerald AI/Modifiers", or abilities like War Cry), and
// timed changes stack and wear off by themselves.
//
// What reads it:
//  - Damage Multiplier / Damage Taken Multiplier (and Bone Shield / Sacrificial Link): EVERY hit, from every ability (Emerald's own
//    included), through the patch in EmeraldHealth.Damage and EmeraldGC2Player.
//  - Hit Chance, Miss Distance, Extra Shots, Time Between Shots: Hitscan, Suppressive Fire,
//    Sniper Lock-On and the other Demon abilities.
//  - Crit Chance and Knockback / Stun / Slow chances: the Demon abilities (Emerald's built-in
//    abilities roll these on their own).
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    /// <summary>A set of combat changes. Bonuses add up, multipliers multiply.</summary>
    [Serializable]
    public class CombatModifierValues
    {
        [Tooltip("Added to the ability's Hit Chance, in percent points (e.g. -30 = 30 points worse)")]
        [Range(-100f, 100f)] public float HitChanceBonus = 0f;
        [Tooltip("Multiplies how far misses go. Above 1 = wilder misses")]
        public float MissDistanceMultiplier = 1f;

        [Tooltip("Multiplies all damage this AI deals")]
        public float DamageMultiplier = 1f;
        [Tooltip("Multiplies all damage this AI takes (0.5 = takes half damage)")]
        public float DamageTakenMultiplier = 1f;
        [Tooltip("Added to the crit chance of the Demon abilities, in percent points")]
        [Range(-100f, 100f)] public float CritChanceBonus = 0f;

        [Tooltip("Extra shots per attack for Hitscan-type abilities")]
        public int ExtraShots = 0;
        [Tooltip("Multiplies the time between shots (0.5 = fires twice as fast)")]
        public float TimeBetweenShotsMultiplier = 1f;

        [Tooltip("Multiplies the ability's Knockback odds")]
        public float KnockbackChanceMultiplier = 1f;
        [Tooltip("Multiplies the ability's Stun odds")]
        public float StunChanceMultiplier = 1f;
        [Tooltip("Multiplies the ability's Slow odds")]
        public float SlowChanceMultiplier = 1f;

        public static CombatModifierValues Neutral => new CombatModifierValues();

        public CombatModifierValues Clone() => (CombatModifierValues) this.MemberwiseClone();

        public void Stack(CombatModifierValues other)
        {
            if (other == null) return;
            this.HitChanceBonus += other.HitChanceBonus;
            this.MissDistanceMultiplier *= other.MissDistanceMultiplier;
            this.DamageMultiplier *= other.DamageMultiplier;
            this.DamageTakenMultiplier *= other.DamageTakenMultiplier;
            this.CritChanceBonus += other.CritChanceBonus;
            this.ExtraShots += other.ExtraShots;
            this.TimeBetweenShotsMultiplier *= other.TimeBetweenShotsMultiplier;
            this.KnockbackChanceMultiplier *= other.KnockbackChanceMultiplier;
            this.StunChanceMultiplier *= other.StunChanceMultiplier;
            this.SlowChanceMultiplier *= other.SlowChanceMultiplier;
        }
    }

    public enum CombatModifierStat
    {
        HitChanceBonus,
        MissDistanceMultiplier,
        DamageMultiplier,
        DamageTakenMultiplier,
        CritChanceBonus,
        ExtraShots,
        TimeBetweenShotsMultiplier,
        KnockbackChanceMultiplier,
        StunChanceMultiplier,
        SlowChanceMultiplier
    }

    [AddComponentMenu("Game Creator/Emerald AI/Emerald Combat Modifiers")]
    [DisallowMultipleComponent]
    public class EmeraldCombatModifiers : MonoBehaviour
    {
        [Header("Hit Chance Override")]
        [Tooltip("Ignore the ability's Hit Chance and use the value below instead (bonuses still add)")]
        [SerializeField] private bool m_OverrideHitChance = false;
        [Range(0f, 100f)] [SerializeField] private float m_HitChance = 70f;

        [Header("Modifiers")]
        [SerializeField] private CombatModifierValues m_Base = new CombatModifierValues();

        [Header("Debug")]
        [Tooltip("Shows the timed modifiers active right now (read only)")]
        [SerializeField] private List<string> m_ActiveTimed = new List<string>();

        private class Timed
        {
            public string Source;
            public CombatModifierValues Values;
            public float Until; // < 0 = until removed
        }

        private readonly List<Timed> m_Timed = new List<Timed>();
        private CombatModifierValues m_Effective;
        private int m_EffectiveFrame = -1;

        public event Action EventChange;

        // PROPERTIES: ----------------------------------------------------------------------------

        public CombatModifierValues Base => this.m_Base;

        public bool OverrideHitChance
        {
            get => this.m_OverrideHitChance;
            set { this.m_OverrideHitChance = value; this.Changed(); }
        }

        public float HitChance
        {
            get => this.m_HitChance;
            set { this.m_HitChance = Mathf.Clamp(value, 0f, 100f); this.Changed(); }
        }

        /// <summary>Base values with every active timed modifier stacked on top.</summary>
        public CombatModifierValues Effective
        {
            get
            {
                if (this.m_EffectiveFrame == Time.frameCount && this.m_Effective != null) return this.m_Effective;
                this.Prune();

                CombatModifierValues values = this.m_Base.Clone();
                foreach (Timed timed in this.m_Timed) values.Stack(timed.Values);

                this.m_Effective = values;
                this.m_EffectiveFrame = Time.frameCount;
                return values;
            }
        }

        // TIMED MODIFIERS: -----------------------------------------------------------------------

        /// <summary>
        /// Adds a modifier for some seconds (0 or less = until removed). A modifier with the same
        /// source replaces the old one, so casting War Cry twice refreshes instead of stacking.
        /// </summary>
        public void AddTimed(CombatModifierValues values, float seconds, string source)
        {
            if (values == null) return;
            if (string.IsNullOrEmpty(source)) source = Guid.NewGuid().ToString("N");

            this.m_Timed.RemoveAll(t => t.Source == source);
            this.m_Timed.Add(new Timed
            {
                Source = source,
                Values = values.Clone(),
                Until = seconds > 0f ? Time.time + seconds : -1f
            });

            this.Changed();
        }

        public void RemoveTimed(string source)
        {
            if (this.m_Timed.RemoveAll(t => t.Source == source) > 0) this.Changed();
        }

        public void ClearTimed()
        {
            if (this.m_Timed.Count == 0) return;
            this.m_Timed.Clear();
            this.Changed();
        }

        public bool HasTimed(string source)
        {
            this.Prune();
            return this.m_Timed.Exists(t => t.Source == source);
        }

        // BASE VALUES: ---------------------------------------------------------------------------

        public float GetBase(CombatModifierStat stat) => Read(this.m_Base, stat);

        public void SetBase(CombatModifierStat stat, float value)
        {
            Write(this.m_Base, stat, value);
            this.Changed();
        }

        public void ResetBase()
        {
            this.m_Base = new CombatModifierValues();
            this.m_OverrideHitChance = false;
            this.Changed();
        }

        public float GetEffective(CombatModifierStat stat) => Read(this.Effective, stat);

        // STATIC HELPERS: ------------------------------------------------------------------------

        /// <summary>The modifiers of the AI (or anything inside it). Null if it has none.</summary>
        public static EmeraldCombatModifiers Get(GameObject gameObject, bool create = false)
        {
            if (gameObject == null) return null;

            EmeraldSystem ai = EmeraldBridge.GetAI(gameObject);
            GameObject root = ai != null ? ai.gameObject : gameObject;

            EmeraldCombatModifiers modifiers = root.GetComponent<EmeraldCombatModifiers>();
            if (modifiers == null && create) modifiers = root.AddComponent<EmeraldCombatModifiers>();
            return modifiers;
        }

        public static CombatModifierValues ValuesOf(GameObject gameObject)
        {
            EmeraldCombatModifiers modifiers = Get(gameObject);
            return modifiers != null ? modifiers.Effective : CombatModifierValues.Neutral;
        }

        /// <summary>The ability's hit chance after this AI's override and bonuses (0-100).</summary>
        public static float HitChanceFor(GameObject owner, float abilityHitChance)
        {
            EmeraldCombatModifiers modifiers = Get(owner);
            if (modifiers == null) return Mathf.Clamp(abilityHitChance, 0f, 100f);

            float chance = modifiers.m_OverrideHitChance ? modifiers.m_HitChance : abilityHitChance;
            return Mathf.Clamp(chance + modifiers.Effective.HitChanceBonus, 0f, 100f);
        }

        /// <summary>
        /// Called for every hit an Emerald target takes (EmeraldHealth patch, EmeraldGC2Player):
        /// the attacker's Damage Multiplier times the victim's Damage Taken Multiplier.
        /// </summary>
        public static int ModifyDamage(int amount, Transform attacker, GameObject victim)
        {
            if (amount <= 0) return amount;

            float multiplier = 1f;
            if (attacker != null) multiplier *= ValuesOf(attacker.gameObject).DamageMultiplier;
            if (victim != null) multiplier *= ValuesOf(victim).DamageTakenMultiplier;

            int result = amount;
            if (multiplier <= 0f) result = 0;
            else if (!Mathf.Approximately(multiplier, 1f)) result = Mathf.Max(1, Mathf.RoundToInt(amount * multiplier));

            // Bone Shield and Sacrificial Link
            return DemonDamageGuards.Filter(result, attacker, victim);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookEmerald()
        {
            // DEMON INCURSION patch point in EmeraldHealth.Damage
            EmeraldHealth.DemonModifyDamage = ModifyDamage;
        }

        // INTERNAL: ------------------------------------------------------------------------------

        private void Prune()
        {
            float now = Time.time;
            int removed = this.m_Timed.RemoveAll(t => t.Until >= 0f && t.Until <= now);
            if (removed > 0) this.Changed(false);
        }

        private void Changed(bool notify = true)
        {
            this.m_EffectiveFrame = -1;

#if UNITY_EDITOR
            this.m_ActiveTimed.Clear();
            foreach (Timed timed in this.m_Timed)
            {
                string time = timed.Until < 0f ? "until removed" : $"{Mathf.Max(0f, timed.Until - Time.time):0.0}s";
                this.m_ActiveTimed.Add($"{timed.Source} ({time})");
            }
#endif

            if (notify) this.EventChange?.Invoke();
        }

        private void Update()
        {
            // only needed to expire timed modifiers on time (and refresh the debug list)
            if (this.m_Timed.Count > 0) this.Prune();
        }

        public static float Read(CombatModifierValues values, CombatModifierStat stat)
        {
            switch (stat)
            {
                case CombatModifierStat.HitChanceBonus: return values.HitChanceBonus;
                case CombatModifierStat.MissDistanceMultiplier: return values.MissDistanceMultiplier;
                case CombatModifierStat.DamageMultiplier: return values.DamageMultiplier;
                case CombatModifierStat.DamageTakenMultiplier: return values.DamageTakenMultiplier;
                case CombatModifierStat.CritChanceBonus: return values.CritChanceBonus;
                case CombatModifierStat.ExtraShots: return values.ExtraShots;
                case CombatModifierStat.TimeBetweenShotsMultiplier: return values.TimeBetweenShotsMultiplier;
                case CombatModifierStat.KnockbackChanceMultiplier: return values.KnockbackChanceMultiplier;
                case CombatModifierStat.StunChanceMultiplier: return values.StunChanceMultiplier;
                case CombatModifierStat.SlowChanceMultiplier: return values.SlowChanceMultiplier;
                default: return 0f;
            }
        }

        public static void Write(CombatModifierValues values, CombatModifierStat stat, float value)
        {
            switch (stat)
            {
                case CombatModifierStat.HitChanceBonus: values.HitChanceBonus = value; break;
                case CombatModifierStat.MissDistanceMultiplier: values.MissDistanceMultiplier = value; break;
                case CombatModifierStat.DamageMultiplier: values.DamageMultiplier = value; break;
                case CombatModifierStat.DamageTakenMultiplier: values.DamageTakenMultiplier = value; break;
                case CombatModifierStat.CritChanceBonus: values.CritChanceBonus = value; break;
                case CombatModifierStat.ExtraShots: values.ExtraShots = Mathf.RoundToInt(value); break;
                case CombatModifierStat.TimeBetweenShotsMultiplier: values.TimeBetweenShotsMultiplier = value; break;
                case CombatModifierStat.KnockbackChanceMultiplier: values.KnockbackChanceMultiplier = value; break;
                case CombatModifierStat.StunChanceMultiplier: values.StunChanceMultiplier = value; break;
                case CombatModifierStat.SlowChanceMultiplier: values.SlowChanceMultiplier = value; break;
            }
        }

        /// <summary>A neutral set with only one stat changed (for timed instructions).</summary>
        public static CombatModifierValues Single(CombatModifierStat stat, float value)
        {
            CombatModifierValues values = new CombatModifierValues();
            Write(values, stat, value);
            return values;
        }
    }
}
