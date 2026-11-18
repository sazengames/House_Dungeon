using System;
using System.Threading.Tasks;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;

namespace GameCreator.Runtime.Inventory
{
    // DEMON INCURSION: sets a grid Bag to an exact number of rows (e.g. a backpack that gives
    // 6 rows). Bigger: rows are added (never past the Bag Grid Rules Max Height). Smaller: works
    // like Decrement Bag Height, so items in the removed rows move to free space, and what
    // doesn't fit is dropped, kept (cancel) or destroyed.

    [Version(0, 0, 1)]

    [Title("Set Bag Height")]
    [Description("Sets how many rows a Bag has. Growing adds rows; shrinking moves items out of the " +
                 "removed rows, or drops them if there is no room")]

    [Category("Inventory/Bags/Set Bag Height")]

    [Parameter("Bag", "The targeted Bag component")]
    [Parameter("Rows", "How many rows the bag should have")]
    [Parameter("If Items Don't Fit", "When shrinking: drop them on the ground, cancel (the bag keeps its size), or destroy them")]
    [Parameter("Drop Distance", "How far from the bag's wearer dropped items land")]

    [Keywords("Bag", "Inventory", "Container", "Stash", "Backpack")]
    [Keywords("Row", "Size", "Height", "Set", "Resize", "Change")]

    [Image(typeof(IconBagOutline), ColorTheme.Type.Blue)]

    [Serializable]
    public class InstructionInventoryBagSetHeight : Instruction
    {
        [SerializeField] private PropertyGetGameObject m_Bag = GetGameObjectPlayer.Create();
        [SerializeField] private PropertyGetInteger m_Rows = GetDecimalInteger.Create(4);

        [SerializeField]
        private InstructionInventoryBagDecrementHeight.Overflow m_IfItemsDontFit =
            InstructionInventoryBagDecrementHeight.Overflow.Drop;

        [SerializeField] private PropertyGetDecimal m_DropDistance = GetDecimalDecimal.Create(1f);

        public override string Title => $"{this.m_Bag} Rows = {this.m_Rows}";

        protected override Task Run(Args args)
        {
            Bag bag = this.m_Bag.Get<Bag>(args);
            if (bag == null || bag.Shape.HasInfiniteHeight) return DefaultResult;

            int target = Math.Max(1, (int) this.m_Rows.Get(args));
            int current = InstructionInventoryBagDecrementHeight.VisibleRows(bag);

            if (target > current)
            {
                if (!bag.Shape.CanIncreaseHeight || !bag.Shape.IncreaseHeight(target - current))
                {
                    Debug.LogWarning($"[Set Bag Height] '{bag.name}' can't grow to {target} rows " +
                                     "(check Bag Grid Rules > Max Height)", bag);
                }
            }
            else if (target < current)
            {
                InstructionInventoryBagDecrementHeight.Shrink(
                    bag, current - target, this.m_IfItemsDontFit, (float) this.m_DropDistance.Get(args));
            }

            return DefaultResult;
        }
    }
}
