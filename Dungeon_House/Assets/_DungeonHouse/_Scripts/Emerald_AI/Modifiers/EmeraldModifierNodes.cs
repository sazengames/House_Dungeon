// DEMON INCURSION: Game Creator 2 nodes for Emerald Combat Modifiers (change an AI's accuracy,
// damage, toughness, fire rate and status odds during play).
using System;
using System.Threading.Tasks;
using EmeraldAI;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;

namespace EmeraldGC2
{
    [Title("Set Emerald AI Hit Chance")]
    [Description("Changes how often an Emerald AI's Demon abilities (Hitscan, Sniper, Suppressive " +
                 "Fire...) hit. Override replaces the ability's Hit Chance; Bonus adds to it")]
    [Category("Emerald AI/Modifiers/Set Emerald AI Hit Chance")]

    [Parameter("AI", "The AI or anything inside it")]
    [Parameter("Mode", "Override: use this Hit Chance instead of the ability's. Bonus: add this many percent points (negative = worse)")]
    [Parameter("Value", "Hit chance (0-100) or bonus points")]
    [Parameter("Duration", "Seconds. 0 = permanent. Only used by Bonus")]
    [Parameter("Source", "Name for a timed bonus. Same name = refresh instead of stacking")]

    [Keywords("Accuracy", "Aim", "Hit", "Chance", "Miss", "Emerald", "Modifier")]
    [Image(typeof(IconBullsEye), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionEmeraldSetHitChance : TInstructionEmerald
    {
        public enum Modes { Override, Bonus, ClearOverride }

        [SerializeField] private Modes m_Mode = Modes.Override;
        [SerializeField] private PropertyGetDecimal m_Value = GetDecimalDecimal.Create(50);
        [SerializeField] private PropertyGetDecimal m_Duration = GetDecimalDecimal.Create(0);
        [SerializeField] private PropertyGetString m_Source = new PropertyGetString("hit-chance");

        public override string Title => this.m_Mode switch
        {
            Modes.Override => $"{this.m_AI} Hit Chance = {this.m_Value}",
            Modes.Bonus => $"{this.m_AI} Hit Chance + {this.m_Value}",
            _ => $"{this.m_AI} clear Hit Chance override"
        };

        protected override Task Run(Args args)
        {
            EmeraldSystem ai = this.GetAI(args);
            if (ai == null) return DefaultResult;

            EmeraldCombatModifiers modifiers = EmeraldCombatModifiers.Get(ai.gameObject, true);
            float value = (float) this.m_Value.Get(args);

            switch (this.m_Mode)
            {
                case Modes.Override:
                    modifiers.HitChance = value;
                    modifiers.OverrideHitChance = true;
                    break;

                case Modes.Bonus:
                    float duration = (float) this.m_Duration.Get(args);
                    if (duration > 0f)
                    {
                        modifiers.AddTimed(
                            EmeraldCombatModifiers.Single(CombatModifierStat.HitChanceBonus, value),
                            duration, this.m_Source.Get(args));
                    }
                    else
                    {
                        modifiers.SetBase(CombatModifierStat.HitChanceBonus,
                            modifiers.GetBase(CombatModifierStat.HitChanceBonus) + value);
                    }
                    break;

                case Modes.ClearOverride:
                    modifiers.OverrideHitChance = false;
                    break;
            }

            return DefaultResult;
        }
    }

    [Title("Set Emerald AI Combat Modifier")]
    [Description("Changes one of an Emerald AI's combat modifiers: damage dealt or taken, crit, " +
                 "miss distance, fire rate, knockback/stun/slow odds. Timed changes wear off")]
    [Category("Emerald AI/Modifiers/Set Emerald AI Combat Modifier")]

    [Parameter("AI", "The AI or anything inside it")]
    [Parameter("Stat", "Which modifier to change")]
    [Parameter("Value", "Bonuses are points (e.g. Crit +10). Multipliers: 1 = normal, 2 = double, 0.5 = half")]
    [Parameter("Duration", "Seconds. 0 = permanent (sets the base value). More = a timed change on top")]
    [Parameter("Source", "Name for a timed change. Same name = refresh instead of stacking")]

    [Keywords("Damage", "Armor", "Tough", "Crit", "Fire Rate", "Buff", "Debuff", "Emerald", "Modifier")]
    [Image(typeof(IconSkull), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionEmeraldSetCombatModifier : TInstructionEmerald
    {
        [SerializeField] private CombatModifierStat m_Stat = CombatModifierStat.DamageMultiplier;
        [SerializeField] private PropertyGetDecimal m_Value = GetDecimalDecimal.Create(1.5f);
        [SerializeField] private PropertyGetDecimal m_Duration = GetDecimalDecimal.Create(0);
        [SerializeField] private PropertyGetString m_Source = new PropertyGetString("modifier");

        public override string Title => $"{this.m_AI} {this.m_Stat} = {this.m_Value}";

        protected override Task Run(Args args)
        {
            EmeraldSystem ai = this.GetAI(args);
            if (ai == null) return DefaultResult;

            EmeraldCombatModifiers modifiers = EmeraldCombatModifiers.Get(ai.gameObject, true);
            float value = (float) this.m_Value.Get(args);
            float duration = (float) this.m_Duration.Get(args);

            if (duration > 0f)
            {
                modifiers.AddTimed(EmeraldCombatModifiers.Single(this.m_Stat, value), duration, this.m_Source.Get(args));
            }
            else
            {
                modifiers.SetBase(this.m_Stat, value);
            }

            return DefaultResult;
        }
    }

    [Title("Reset Emerald AI Combat Modifiers")]
    [Description("Removes timed modifiers (buffs, debuffs) from an Emerald AI, and optionally " +
                 "resets its base modifiers and hit chance override too")]
    [Category("Emerald AI/Modifiers/Reset Emerald AI Combat Modifiers")]

    [Parameter("AI", "The AI or anything inside it")]
    [Parameter("Reset", "Timed Only: buffs and debuffs. Everything: also base values and the hit chance override")]

    [Keywords("Clear", "Reset", "Buff", "Debuff", "Emerald", "Modifier")]
    [Image(typeof(IconSkull), ColorTheme.Type.Blue)]
    [Serializable]
    public class InstructionEmeraldResetCombatModifiers : TInstructionEmerald
    {
        public enum Scopes { TimedOnly, Everything }

        [SerializeField] private Scopes m_Reset = Scopes.TimedOnly;

        public override string Title => $"Reset {this.m_AI} modifiers ({this.m_Reset})";

        protected override Task Run(Args args)
        {
            EmeraldSystem ai = this.GetAI(args);
            EmeraldCombatModifiers modifiers = ai != null ? EmeraldCombatModifiers.Get(ai.gameObject) : null;
            if (modifiers == null) return DefaultResult;

            modifiers.ClearTimed();
            if (this.m_Reset == Scopes.Everything) modifiers.ResetBase();
            return DefaultResult;
        }
    }

    [Title("Emerald AI Combat Modifier")]
    [Category("Emerald AI/Emerald AI Combat Modifier")]
    [Description("An Emerald AI's current combat modifier, with timed buffs and debuffs included")]
    [Keywords("Damage", "Crit", "Hit", "Modifier", "Buff", "Emerald")]
    [Image(typeof(IconSkull), ColorTheme.Type.Yellow)]
    [Serializable]
    public class GetDecimalEmeraldCombatModifier : PropertyTypeGetDecimal
    {
        [SerializeField] private PropertyGetGameObject m_AI = GetGameObjectSelf.Create();
        [SerializeField] private CombatModifierStat m_Stat = CombatModifierStat.DamageMultiplier;

        public override double Get(Args args)
        {
            GameObject ai = this.m_AI.Get(args);
            return EmeraldCombatModifiers.Read(EmeraldCombatModifiers.ValuesOf(ai), this.m_Stat);
        }

        public override string String => $"{this.m_AI} {this.m_Stat}";
    }
}
