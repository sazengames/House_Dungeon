using System;
using UnityEngine;

namespace GameCreator.Runtime.Inventory
{
    /// <summary>
    /// DEMON INCURSION: extra rules for a Grid bag. Add it next to a Bag component.
    ///  - Hidden Rows: extra rows under the visible grid. Equipped items move there so they don't
    ///    take up bag space, and move back to the first free visible space when unequipped.
    ///    Picked-up items never go there. Make it as tall as your tallest equippable item.
    ///  - Max Width / Max Height: limits for Increase Bag Width / Height (0 = no limit).
    ///  - Allow Rotation: items can be turned 90 degrees, and auto-placed items are turned if
    ///    that's the only way they fit.
    /// This file is new and is not part of Game Creator; keep it when updating the module.
    /// </summary>
    [AddComponentMenu("Game Creator/Inventory/Bag Grid Rules")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Bag))]
    public class BagGridRules : MonoBehaviour
    {
        [Tooltip("Rows under the grid where equipped items are kept out of sight. 0 turns it off")]
        [SerializeField] private int m_HiddenRows = 0;

        [Tooltip("Only equipped items that inherit from this item are hidden. Empty hides every equipped item")]
        [SerializeField] private Item m_HideOnlyType;

        [Tooltip("Largest width Increase Bag Width can reach. 0 means no limit")]
        [SerializeField] private int m_MaxWidth = 12;

        [Tooltip("Largest height Increase Bag Height can reach. 0 means no limit")]
        [SerializeField] private int m_MaxHeight = 12;

        [SerializeField] private bool m_AllowRotation = true;

        public int HiddenRows => Math.Max(0, this.m_HiddenRows);
        public int MaxWidth => this.m_MaxWidth;
        public int MaxHeight => this.m_MaxHeight;
        public bool AllowRotation => this.m_AllowRotation;

        public bool ShouldHide(RuntimeItem runtimeItem)
        {
            if (runtimeItem == null) return false;
            return this.m_HideOnlyType == null || runtimeItem.InheritsFrom(this.m_HideOnlyType.ID);
        }
    }
}
