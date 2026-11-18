using System;
using System.Threading.Tasks;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;

namespace DemonIncursion
{
    /// <summary>
    /// Shared helpers for weapon (and armor) durability stored as two Item properties:
    /// durability and max-durability.
    /// </summary>
    public static class WeaponDurability
    {
        public static bool TryGetProperty(RuntimeItem item, string id, out RuntimeProperty property)
        {
            property = null;
            if (item == null || string.IsNullOrEmpty(id)) return false;
            return item.Properties.TryGetValue(new IdString(id), out property) && property != null;
        }

        /// <summary>
        /// durability / max-durability, from 0 (broken) to 1 (mint). -1 if the item has no durability.
        /// </summary>
        public static float Condition(RuntimeItem item, string durabilityID, string maxID)
        {
            if (!TryGetProperty(item, durabilityID, out RuntimeProperty durability)) return -1f;
            if (!TryGetProperty(item, maxID, out RuntimeProperty max)) return -1f;
            if (max.Number <= 0f) return -1f;

            return Mathf.Clamp01(durability.Number / max.Number);
        }

        public static Bag GetBag(GameObject owner)
        {
            if (owner == null) return null;
            Bag bag = owner.GetComponent<Bag>();
            return bag != null ? bag : owner.GetComponentInChildren<Bag>();
        }

        /// <summary>
        /// The gun the character is using: the last equipped item that is a weapon, otherwise the
        /// first equipped weapon. A weapon is an item with the durability property that also has
        /// the Weapon Property (e.g. damage) or inherits from the Weapon Type item.
        /// </summary>
        public static RuntimeItem ActiveWeapon(Bag bag, string durabilityID, string weaponProperty, Item weaponType)
        {
            if (bag == null || bag.Equipment == null) return null;

            RuntimeItem last = RuntimeItem.Bag_LastItemEquipped;
            if (last != null && last.Bag == bag && bag.Equipment.IsEquipped(last) &&
                IsWeapon(last, durabilityID, weaponProperty, weaponType))
            {
                return last;
            }

            for (int i = 0; i < bag.Equipment.Count; ++i)
            {
                RuntimeItem item;
                try
                {
                    IdString id = bag.Equipment.GetSlotRootRuntimeItemID(i);
                    item = bag.Content.GetRuntimeItem(id);
                }
                catch
                {
                    continue;
                }

                if (IsWeapon(item, durabilityID, weaponProperty, weaponType)) return item;
            }

            return null;
        }

        private static bool IsWeapon(RuntimeItem item, string durabilityID, string weaponProperty, Item weaponType)
        {
            if (item == null || !TryGetProperty(item, durabilityID, out _)) return false;
            if (weaponType != null) return item.InheritsFrom(weaponType.ID);
            if (string.IsNullOrEmpty(weaponProperty)) return true;
            return TryGetProperty(item, weaponProperty, out _);
        }
    }

    // ACTIVE WEAPON: -----------------------------------------------------------------------------

    [Title("Active Weapon")]
    [Category("Inventory/Durability/Active Weapon")]
    [Description("The equipped weapon the character is using (the last equipped weapon, else the " +
                 "first equipped one). Weapons are items with durability and the Weapon Property")]
    [Parameter("Bag Owner", "Who holds the bag, usually the Player")]
    [Parameter("Durability Property", "Property ID that holds current durability")]
    [Parameter("Weapon Property", "Only items with this property count as weapons (e.g. damage). " +
                                  "Empty = any item with durability")]
    [Parameter("Weapon Type", "Optional. Only items that inherit from this item count as weapons")]
    [Keywords("Gun", "Weapon", "Equipped", "Hands", "Current", "Durability")]
    [Image(typeof(IconProperty), ColorTheme.Type.Teal)]
    [Serializable]
    public class GetRuntimeItemActiveWeapon : PropertyTypeGetRuntimeItem
    {
        [SerializeField] private PropertyGetGameObject m_BagOwner = GetGameObjectPlayer.Create();
        [SerializeField] private string m_DurabilityProperty = "durability";
        [SerializeField] private string m_WeaponProperty = "damage";
        [SerializeField] private Item m_WeaponType;

        public override RuntimeItem Get(Args args)
        {
            Bag bag = WeaponDurability.GetBag(this.m_BagOwner.Get(args));
            return WeaponDurability.ActiveWeapon(bag, this.m_DurabilityProperty, this.m_WeaponProperty, this.m_WeaponType);
        }

        public static PropertyGetRuntimeItem Create => new PropertyGetRuntimeItem(new GetRuntimeItemActiveWeapon());

        public override string String => $"{this.m_BagOwner} Active Weapon";
    }

    // CONDITION VALUE: ---------------------------------------------------------------------------

    [Title("Weapon Condition")]
    [Category("Inventory/Durability/Weapon Condition")]
    [Description("durability / max-durability of an item (0 = broken, 1 = mint), optionally " +
                 "turned into any number with a curve. Use it in Jam Chance, Max Spread or damage")]
    [Parameter("Runtime Item", "The item to read, usually the Active Weapon")]
    [Parameter("Output", "Condition gives 0 to 1. Curve runs the condition through the curve")]
    [Parameter("Curve", "X = condition (0 broken, 1 mint), Y = the number returned")]
    [Parameter("Scale", "The result is multiplied by this")]
    [Parameter("If No Item", "Number returned when there's no item or it has no durability")]
    [Keywords("Durability", "Condition", "Wear", "Jam", "Spread", "Accuracy", "Broken", "Repair")]
    [Image(typeof(IconHeartBeat), ColorTheme.Type.Yellow)]
    [Serializable]
    public class GetDecimalWeaponCondition : PropertyTypeGetDecimal
    {
        public enum Outputs { Condition, Curve }

        [SerializeField] private PropertyGetRuntimeItem m_RuntimeItem = GetRuntimeItemActiveWeapon.Create;
        [SerializeField] private string m_DurabilityProperty = "durability";
        [SerializeField] private string m_MaxDurabilityProperty = "max-durability";

        [SerializeField] private Outputs m_Output = Outputs.Curve;
        [SerializeField] private AnimationCurve m_Curve = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(1f, 1f)
        );
        [SerializeField] private float m_Scale = 1f;
        [SerializeField] private float m_IfNoItem = 0f;

        public override double Get(Args args)
        {
            RuntimeItem item = this.m_RuntimeItem.Get(args);
            float condition = WeaponDurability.Condition(item, this.m_DurabilityProperty, this.m_MaxDurabilityProperty);
            if (condition < 0f) return this.m_IfNoItem;

            float value = this.m_Output == Outputs.Curve ? this.m_Curve.Evaluate(condition) : condition;
            return value * this.m_Scale;
        }

        public override string String => this.m_Output == Outputs.Curve
            ? $"Condition Curve of {this.m_RuntimeItem}"
            : $"Condition of {this.m_RuntimeItem}";
    }

    // SCALED BY CONDITION: -----------------------------------------------------------------------

    [Title("Scaled by Weapon Condition")]
    [Category("Inventory/Durability/Scaled by Weapon Condition")]
    [Description("A number (e.g. the gun's own Jam Chance, Max Spread or Recoil) multiplied by a curve of " +
                 "the weapon's condition, so worn guns jam, spray and kick more")]
    [Parameter("Base", "The mint (best) value, used as is at full durability; the curve makes it worse")]
    [Parameter("Runtime Item", "The item to read, usually the Active Weapon")]
    [Parameter("Multiplier", "X = condition (0 broken, 1 mint), Y = what Base is multiplied by")]
    [Parameter("Apply Jam Relief", "Jam Chance only: 0 while the magazine is empty, and lower for a while after the Clear Jam instruction")]
    [Keywords("Durability", "Condition", "Wear", "Jam", "Spread", "Accuracy", "Recoil", "Multiply")]
    [Image(typeof(IconHeartBeat), ColorTheme.Type.Yellow)]
    [Serializable]
    public class GetDecimalScaledByCondition : PropertyTypeGetDecimal
    {
        [SerializeField] private PropertyGetDecimal m_Base = GetDecimalDecimal.Create(0);
        [SerializeField] private PropertyGetRuntimeItem m_RuntimeItem = GetRuntimeItemActiveWeapon.Create;
        [SerializeField] private string m_DurabilityProperty = "durability";
        [SerializeField] private string m_MaxDurabilityProperty = "max-durability";

        [SerializeField] private AnimationCurve m_Multiplier = new AnimationCurve(
            new Keyframe(0f, 3f), new Keyframe(1f, 1f)
        );

        [Tooltip("Jam Chance only: no jams while the magazine is empty, and the lower jam chance for a while after Clear Jam")]
        [SerializeField] private bool m_ApplyJamRelief = false;

        public bool ApplyJamRelief
        {
            get => this.m_ApplyJamRelief;
            set => this.m_ApplyJamRelief = value;
        }

        public GetDecimalScaledByCondition() { }

        public GetDecimalScaledByCondition(PropertyTypeGetDecimal baseValue, AnimationCurve multiplier)
        {
            if (baseValue != null) this.m_Base = new PropertyGetDecimal(baseValue);
            if (multiplier != null) this.m_Multiplier = multiplier;
        }

        public override double Get(Args args)
        {
            double value = this.m_Base.Get(args);

            RuntimeItem item = this.m_RuntimeItem.Get(args);
            float condition = WeaponDurability.Condition(item, this.m_DurabilityProperty, this.m_MaxDurabilityProperty);
            if (condition >= 0f) value *= this.m_Multiplier.Evaluate(condition);
            if (this.m_ApplyJamRelief) value *= JamRelief.Multiplier(args);
            return value;
        }

        public override string String => $"{this.m_Base} x Condition";
    }

    // BLEND BY CONDITION: -------------------------------------------------------------------------

    [Title("Blend by Weapon Condition")]
    [Category("Inventory/Durability/Blend by Weapon Condition")]
    [Description("Goes from the Mint value (full durability) to the Broken value (no durability) as the " +
                 "weapon wears. Made for Spread Bias: 0 = every shot dead centre, 1 = spread over the full Max Spread")]
    [Parameter("Mint", "The value at full durability (Spread Bias: 0 = perfect)")]
    [Parameter("Broken", "The value at zero durability (Spread Bias: 1 = worst)")]
    [Parameter("Curve", "X = condition (0 broken, 1 mint), Y = how far from Mint to Broken (0 = Mint, 1 = Broken)")]
    [Parameter("Runtime Item", "The item to read, usually the Active Weapon")]
    [Parameter("If No Item", "Used when the shooter has no item with durability (e.g. enemies). The setup menu puts the gun's original value here")]
    [Keywords("Durability", "Condition", "Wear", "Spread", "Bias", "Accuracy", "Blend", "Lerp")]
    [Image(typeof(IconHeartBeat), ColorTheme.Type.Yellow)]
    [Serializable]
    public class GetDecimalBlendByCondition : PropertyTypeGetDecimal
    {
        [SerializeField] private PropertyGetDecimal m_Mint = GetDecimalDecimal.Create(0f);
        [SerializeField] private PropertyGetDecimal m_Broken = GetDecimalDecimal.Create(1f);

        [SerializeField] private AnimationCurve m_Curve = new AnimationCurve(
            new Keyframe(0f, 1f, -1f, -1f), new Keyframe(1f, 0f, -1f, -1f)
        );

        [SerializeField] private PropertyGetRuntimeItem m_RuntimeItem = GetRuntimeItemActiveWeapon.Create;
        [SerializeField] private string m_DurabilityProperty = "durability";
        [SerializeField] private string m_MaxDurabilityProperty = "max-durability";
        [SerializeField] private PropertyGetDecimal m_IfNoItem = GetDecimalConstantOne.Create;

        public GetDecimalBlendByCondition() { }

        public GetDecimalBlendByCondition(PropertyTypeGetDecimal ifNoItem, float mint, float broken)
        {
            this.m_Mint = GetDecimalDecimal.Create(mint);
            this.m_Broken = GetDecimalDecimal.Create(broken);
            if (ifNoItem != null) this.m_IfNoItem = new PropertyGetDecimal(ifNoItem);
        }

        /// <summary>The value used when there's no weapon (the gun's original value after setup).</summary>
        public PropertyGetDecimal IfNoItem => this.m_IfNoItem;

        public override double Get(Args args)
        {
            RuntimeItem item = this.m_RuntimeItem.Get(args);
            float condition = WeaponDurability.Condition(item, this.m_DurabilityProperty, this.m_MaxDurabilityProperty);
            if (condition < 0f) return this.m_IfNoItem.Get(args);

            double mint = this.m_Mint.Get(args);
            double broken = this.m_Broken.Get(args);
            double t = Mathf.Clamp01(this.m_Curve.Evaluate(condition));
            return mint + (broken - mint) * t;
        }

        public override string String => $"{this.m_Mint} to {this.m_Broken} by Condition";
    }

    // CHANGE DURABILITY: -------------------------------------------------------------------------

    [Title("Change Durability")]
    [Description("Wears down or repairs an item's durability, kept between 0 and max-durability. " +
                 "Repairs can also lower max-durability, so items wear out over time")]
    [Category("Inventory/Durability/Change Durability")]
    [Parameter("Runtime Item", "The item to change, usually the Active Weapon")]
    [Parameter("Mode", "Wear removes Amount, Repair adds it, Set sets durability to Amount")]
    [Parameter("Amount", "Durability points. Can come from the ammo's wear property or a kit")]
    [Parameter("Max Loss On Repair", "Repair only: max-durability lost per repair. 0 = none")]
    [Parameter("Repair Clears Jam", "Repairing the gun in the character's hands also clears its jam")]
    [Keywords("Durability", "Wear", "Repair", "Damage", "Degrade", "Fix", "Kit")]
    [Image(typeof(IconTool), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionInventoryChangeDurability : Instruction
    {
        public enum Modes { Wear, Repair, Set }

        [SerializeField] private PropertyGetRuntimeItem m_RuntimeItem = GetRuntimeItemActiveWeapon.Create;
        [SerializeField] private Modes m_Mode = Modes.Wear;
        [SerializeField] private PropertyGetDecimal m_Amount = GetDecimalDecimal.Create(1);
        [SerializeField] private PropertyGetDecimal m_MaxLossOnRepair = GetDecimalDecimal.Create(0);

        [SerializeField] private string m_DurabilityProperty = "durability";
        [SerializeField] private string m_MaxDurabilityProperty = "max-durability";

        [Tooltip("Repairing the gun in the character's hands also clears its jam " +
                 "(Repair, or Set to a higher durability)")]
        [SerializeField] private bool m_RepairClearsJam = true;

        public override string Title => this.m_Mode switch
        {
            Modes.Wear => $"Wear {this.m_RuntimeItem} by {this.m_Amount}",
            Modes.Repair => $"Repair {this.m_RuntimeItem} by {this.m_Amount}",
            _ => $"Set durability of {this.m_RuntimeItem} to {this.m_Amount}"
        };

        protected override Task Run(Args args)
        {
            RuntimeItem item = this.m_RuntimeItem.Get(args);
            if (!WeaponDurability.TryGetProperty(item, this.m_DurabilityProperty, out RuntimeProperty durability))
            {
                return DefaultResult;
            }

            WeaponDurability.TryGetProperty(item, this.m_MaxDurabilityProperty, out RuntimeProperty max);
            float amount = (float) this.m_Amount.Get(args);

            if (this.m_Mode == Modes.Repair && max != null)
            {
                float loss = Mathf.Max(0f, (float) this.m_MaxLossOnRepair.Get(args));
                if (loss > 0f) max.Number = Mathf.Max(1f, max.Number - loss);
            }

            float value = this.m_Mode switch
            {
                Modes.Wear => durability.Number - Mathf.Abs(amount),
                Modes.Repair => durability.Number + Mathf.Abs(amount),
                _ => amount
            };

            float ceiling = max != null ? max.Number : float.MaxValue;
            float before = durability.Number;
            value = Mathf.Clamp(value, 0f, ceiling);
            // Wear like 0.1 doesn't add up exactly in floats: snap leftovers to whole points
            float rounded = Mathf.Round(value);
            if (Mathf.Abs(value - rounded) < 0.0005f) value = rounded;
            durability.Number = value;

            bool repaired = this.m_Mode != Modes.Wear && durability.Number > before;
            if (this.m_RepairClearsJam && repaired) ClearJam(item, this.m_DurabilityProperty);

            return DefaultResult;
        }

        // If the item is the gun its owner is holding and it's jammed, unjam it at once.
        private static void ClearJam(RuntimeItem item, string durabilityID)
        {
            Bag bag = item?.Bag;
            if (bag == null) return;

            Character character = bag.GetComponentInParent<Character>();
            if (character == null) return;
            if (WeaponDurability.ActiveWeapon(bag, durabilityID, "damage", null) != item) return;

            GameCreator.Runtime.Shooter.ShooterWeapon weapon =
                character.Combat.GetActiveWeapon<GameCreator.Runtime.Shooter.ShooterWeapon>();
            if (weapon == null) return;

            GameCreator.Runtime.Shooter.ShooterStance stance =
                character.Combat.RequestStance<GameCreator.Runtime.Shooter.ShooterStance>();
            GameCreator.Runtime.Shooter.WeaponData data = stance?.Get(weapon);
            if (data != null && data.IsJammed) data.IsJammed = false;
        }
    }

    // CONDITIONS: --------------------------------------------------------------------------------

    [Title("Weapon Condition Above")]
    [Description("True if the item's condition (durability / max-durability) is above the value. " +
                 "Use 0 in a weapon's Can Shoot so a broken gun won't fire")]
    [Category("Inventory/Durability/Weapon Condition Above")]
    [Parameter("Runtime Item", "The item to check, usually the Active Weapon")]
    [Parameter("Above", "Condition from 0 (broken) to 1 (mint)")]
    [Parameter("If No Item", "Result when there's no item or it has no durability")]
    [Keywords("Durability", "Broken", "Condition", "Can Shoot", "Repair")]
    [Image(typeof(IconHeartBeat), ColorTheme.Type.Green)]
    [Serializable]
    public class ConditionWeaponConditionAbove : Condition
    {
        [SerializeField] private PropertyGetRuntimeItem m_RuntimeItem = GetRuntimeItemActiveWeapon.Create;
        [SerializeField] [Range(0f, 1f)] private float m_Above = 0f;
        [SerializeField] private bool m_IfNoItem = true;

        [SerializeField] private string m_DurabilityProperty = "durability";
        [SerializeField] private string m_MaxDurabilityProperty = "max-durability";

        protected override string Summary => $"Condition of {this.m_RuntimeItem} > {this.m_Above:0.##}";

        protected override bool Run(Args args)
        {
            RuntimeItem item = this.m_RuntimeItem.Get(args);
            float condition = WeaponDurability.Condition(item, this.m_DurabilityProperty, this.m_MaxDurabilityProperty);
            return condition < 0f ? this.m_IfNoItem : condition > this.m_Above;
        }
    }
}
