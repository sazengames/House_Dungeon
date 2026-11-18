using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GameCreator.Runtime.Inventory
{
    // DEMON INCURSION: the opposite of Game Creator's Increment Bag Height (e.g. taking a backpack
    // off). Items in the rows that go away are moved into free space in the rows that are left;
    // what doesn't fit is dropped on the ground (or kept by cancelling, or destroyed).

    [Version(0, 0, 1)]

    [Title("Decrement Bag Height")]
    [Description("Removes rows from a Bag. Items in the removed rows move to free space, or are dropped if there is none")]

    [Category("Inventory/Bags/Decrement Bag Height")]

    [Parameter("Bag", "The targeted Bag component")]
    [Parameter("Rows", "The number of rows to remove")]
    [Parameter("Minimum Rows", "The bag never gets smaller than this")]
    [Parameter("If Items Don't Fit", "Drop them on the ground, cancel (the bag keeps its size), or destroy them")]
    [Parameter("Drop Distance", "How far from the bag's wearer dropped items land")]

    [Keywords("Bag", "Inventory", "Container", "Stash", "Backpack")]
    [Keywords("Row", "Size", "Shrink", "Reduce", "Decrease")]

    [Image(typeof(IconBagOutline), ColorTheme.Type.Red, typeof(OverlayArrowUp))]

    [Serializable]
    public class InstructionInventoryBagDecrementHeight : Instruction
    {
        public enum Overflow
        {
            [Tooltip("Items with no room left are dropped next to the bag's wearer")]
            Drop,
            [Tooltip("If anything wouldn't fit, the bag isn't made smaller at all")]
            Cancel,
            [Tooltip("Items with no room left are removed for good")]
            Destroy
        }

        [SerializeField] private PropertyGetGameObject m_Bag = GetGameObjectPlayer.Create();
        [SerializeField] private PropertyGetInteger m_Rows = GetDecimalInteger.Create(1);
        [SerializeField] private PropertyGetInteger m_MinimumRows = GetDecimalInteger.Create(1);
        [SerializeField] private Overflow m_IfItemsDontFit = Overflow.Drop;
        [SerializeField] private PropertyGetDecimal m_DropDistance = GetDecimalDecimal.Create(1f);

        public override string Title => $"{this.m_Bag} Rows - {this.m_Rows}";

        protected override Task Run(Args args)
        {
            Bag bag = this.m_Bag.Get<Bag>(args);
            if (bag == null) return DefaultResult;
            if (!bag.Shape.CanDecreaseHeight || bag.Shape.HasInfiniteHeight) return DefaultResult;

            int oldHeight = VisibleRows(bag);
            int minimum = Math.Max(1, (int) this.m_MinimumRows.Get(args));
            int amount = Math.Min((int) this.m_Rows.Get(args), oldHeight - minimum);
            if (amount <= 0) return DefaultResult;

            Shrink(bag, amount, this.m_IfItemsDontFit, (float) this.m_DropDistance.Get(args));
            return DefaultResult;
        }

        /// <summary>
        /// Removes rows from the bottom of a bag. Items in those rows move to free space; what
        /// doesn't fit is dropped, kept (cancel) or destroyed. Also used by Set Bag Height.
        /// </summary>
        public static void Shrink(Bag bag, int amount, Overflow ifItemsDontFit, float dropDistance)
        {
            if (bag == null || amount <= 0) return;
            if (!bag.Shape.CanDecreaseHeight || bag.Shape.HasInfiniteHeight) return;

            int oldHeight = VisibleRows(bag);
            amount = Math.Min(amount, oldHeight - 1);
            if (amount <= 0) return;

            int newHeight = oldHeight - amount;

            // 1. Take out everything that touches a row that goes away
            List<RuntimeItem> moving = new List<RuntimeItem>();
            HashSet<IdString> seen = new HashSet<IdString>();
            int width = Math.Max(1, bag.Shape.MaxWidth);

            for (int y = newHeight; y < oldHeight; ++y)
            {
                for (int x = 0; x < width; ++x)
                {
                    Cell cell = bag.Content.GetContent(new Vector2Int(x, y));
                    if (cell == null || cell.Available) continue;
                    if (!seen.Add(cell.RootRuntimeItemID)) continue;

                    if (bag.Equipment.IsEquipped(cell.RootRuntimeItem))
                    {
                        Debug.LogWarning($"[Decrement Bag Height] '{cell.RootRuntimeItem.Item.name}' is equipped and sits in a row " +
                                         "being removed; it was left where it is.", bag);
                        continue;
                    }

                    int guard = 0;
                    while (!cell.Available && guard++ < 999)
                    {
                        RuntimeItem item = bag.Content.Remove(cell.Peek());
                        if (item == null) break;
                        moving.Add(item);
                    }
                }
            }

            // 2. Shrink
            if (!bag.Shape.DecreaseHeight(amount))
            {
                PutBack(bag, moving);
                return;
            }

            // 3. Put them back where there is room
            List<RuntimeItem> leftOver = new List<RuntimeItem>();
            foreach (RuntimeItem item in moving)
            {
                if (bag.Content.Add(item, true) == TBagContent.INVALID) leftOver.Add(item);
            }

            if (leftOver.Count == 0) return;

            switch (ifItemsDontFit)
            {
                case Overflow.Cancel:
                    bag.Shape.IncreaseHeight(amount);
                    PutBack(bag, leftOver);
                    break;

                case Overflow.Drop:
                    foreach (RuntimeItem item in leftOver) DropNear(bag, item, dropDistance);
                    break;

                case Overflow.Destroy:
                    break;
            }
        }

        // The rows the player uses (Demon Incursion's grid keeps equipped items in hidden rows).
        public static int VisibleRows(Bag bag)
        {
            return bag.Content is BagContentGrid grid ? grid.VisibleHeight : bag.Shape.MaxHeight;
        }

        private static void PutBack(Bag bag, List<RuntimeItem> items)
        {
            foreach (RuntimeItem item in items)
            {
                if (bag.Content.Add(item, true) == TBagContent.INVALID)
                {
                    Debug.LogWarning($"[Decrement Bag Height] No room to put '{item.Item.name}' back", bag);
                }
            }
        }

        private static void DropNear(Bag bag, RuntimeItem item, float distance)
        {
            if (item == null || !item.Item.HasPrefab || !item.Item.CanDrop)
            {
                Debug.LogWarning($"[Decrement Bag Height] '{item?.Item.name}' can't be dropped (no prefab or not droppable) and was lost", bag);
                return;
            }

            GameObject origin = bag.Wearer != null ? bag.Wearer : bag.gameObject;
            Vector2 circle = Random.insideUnitCircle.normalized * Mathf.Max(0.2f, distance);
            Vector3 position = origin.transform.position + new Vector3(circle.x, 0.5f, circle.y);

            if (Physics.Raycast(position, Vector3.down, out RaycastHit hit, 5f, -1, QueryTriggerInteraction.Ignore))
            {
                position = hit.point;
            }

            Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            Item.Drop(item, position, rotation);
        }
    }
}
