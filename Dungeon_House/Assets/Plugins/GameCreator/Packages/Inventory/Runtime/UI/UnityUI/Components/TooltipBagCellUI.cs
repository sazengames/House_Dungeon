using System;
using GameCreator.Runtime.Common;
using UnityEngine;

namespace GameCreator.Runtime.Inventory.UnityUI
{
    [AddComponentMenu("Game Creator/UI/Inventory/Tooltip Cell UI")]
    [Icon(RuntimePaths.PACKAGES + "Inventory/Editor/Gizmos/GizmoTooltipUI.png")]
    
    public class TooltipBagCellUI : TTooltipUI
    {
        // EXPOSED MEMBERS: -----------------------------------------------------------------------

        [SerializeField] private RuntimeItemUI m_ItemUI = new RuntimeItemUI();
        [SerializeField] protected CellMerchantUI m_CellMerchant = new CellMerchantUI();
        
        // PROPERTIES: ----------------------------------------------------------------------------

        [NonSerialized] private RuntimeItem m_RuntimeItem;
        
        // INITIALIZERS: --------------------------------------------------------------------------
        
        protected override void OnEnable()
        {
            base.OnEnable();
            BagCellUI.EventHoverEnter -= this.OnHoverEnter;
            BagCellUI.EventHoverEnter += this.OnHoverEnter;
            
            BagCellUI.EventHoverExit -= this.OnHoverExit;
            BagCellUI.EventHoverExit += this.OnHoverExit;
        }
        
        protected override void OnDisable()
        {
            base.OnEnable();
            BagCellUI.EventHoverEnter -= this.OnHoverEnter;
            BagCellUI.EventHoverExit -= this.OnHoverExit;
        }

        private void Update()
        {
            this.m_ItemUI.RefreshCooldown(
                this.m_RuntimeItem?.Bag, 
                this.m_RuntimeItem?.Item
            );
        }

        // DEMON INCURSION: an item bigger than 1x1 covers several cells. Moving across it fires
        // exit + enter for every cell boundary, which rebuilt the tooltip each time (flicker).
        // Now an exit only hides at the end of the frame, and an enter on another cell of the
        // same item keeps the tooltip as it is.
        [NonSerialized] private bool m_PendingHide;

        protected override void LateUpdate()
        {
            base.LateUpdate();

            if (!this.m_PendingHide) return;
            this.m_PendingHide = false;
            this.m_RuntimeItem = null;
            this.SetTooltip(false);
        }

        // CALLBACKS: -----------------------------------------------------------------------------

        private void OnHoverEnter(BagCellUI cellUI)
        {
            // DEMON INCURSION: with two bag UIs open (inventory + loot box) only the tooltip
            // that lives in the same UI as the hovered cell reacts.
            if (!this.IsSameUI(cellUI)) return;

            RuntimeItem hovered = RuntimeItem.UI_LastItemHovered;
            if (hovered == null) return;

            // DEMON INCURSION: still on the same item: nothing to rebuild.
            if (this.IsTooltipVisible && hovered == this.m_RuntimeItem)
            {
                this.m_PendingHide = false;
                return;
            }

            this.m_PendingHide = false;
            this.m_RuntimeItem = hovered;

            if (!this.CheckBagConditions(this.m_RuntimeItem?.Bag)) return;
            
            this.m_ItemUI.RefreshUI(this.m_RuntimeItem.Bag, this.m_RuntimeItem, true, true);
            this.m_CellMerchant.RefreshUI(cellUI.BagUI, cellUI.Position);
            
            this.SetTooltip(true);
        }

        private void OnHoverExit(BagCellUI cellUI)
        {
            if (!this.IsSameUI(cellUI)) return; // DEMON INCURSION
            this.m_PendingHide = true;          // DEMON INCURSION: hidden in LateUpdate unless re-entered
        }
    }
}