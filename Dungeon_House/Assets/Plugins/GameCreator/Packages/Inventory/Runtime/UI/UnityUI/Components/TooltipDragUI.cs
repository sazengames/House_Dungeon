using System;
using System.Collections.Generic;
using GameCreator.Runtime.Common;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GameCreator.Runtime.Inventory.UnityUI
{
    [AddComponentMenu("Game Creator/UI/Inventory/Tooltip Drag UI")]
    [Icon(RuntimePaths.PACKAGES + "Inventory/Editor/Gizmos/GizmoTooltipUI.png")]
    
    public class TooltipDragUI : TTooltipUI
    {
        // EXPOSED MEMBERS: -----------------------------------------------------------------------

        [SerializeField] private RuntimeItemUI m_ItemUI = new RuntimeItemUI();
        
        [SerializeField] private Texture2D m_CursorDragIcon;
        [SerializeField] private Vector2 m_CursorDragPointer = Vector2.zero;
        
        // MEMBERS: -------------------------------------------------------------------------------

        [NonSerialized] private RuntimeItem m_RuntimeItem;

        // DEMON INCURSION: every open bag UI has its own drag picture. With the inventory and
        // a loot box open both showed it (the other one pinned to its window's edge). Now only
        // one shows: the one whose area the pointer is over, otherwise the one the drag began in.
        private static readonly List<TooltipDragUI> s_Dragging = new List<TooltipDragUI>();
        private static int s_OwnerFrame = -1;
        private static TooltipDragUI s_Owner;

        [NonSerialized] private bool m_IsDragging;
        [NonSerialized] private bool m_IsOrigin;
        
        // INITIALIZERS: --------------------------------------------------------------------------
        
        protected override void OnEnable()
        {
            base.OnEnable();
            BagCellUI.EventBeginDrag -= this.OnBeginDrag;
            BagCellUI.EventBeginDrag += this.OnBeginDrag;
            
            BagCellUI.EventEndDrag -= this.OnEndDrag;
            BagCellUI.EventEndDrag += this.OnEndDrag;
        }
        
        protected override void OnDisable()
        {
            base.OnEnable();
            BagCellUI.EventBeginDrag -= this.OnBeginDrag;
            BagCellUI.EventEndDrag -= this.OnEndDrag;
            this.StopDragging(); // DEMON INCURSION
            if (s_Dragging.Count == 0) LowerWindow(); // DEMON INCURSION
        }

        // DEMON INCURSION ------------------------------------------------------------------------

        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (this.m_IsDragging) this.SetTooltip(Owner() == this);
        }

        private static TooltipDragUI Owner()
        {
            if (s_OwnerFrame == Time.frameCount) return s_Owner;
            s_OwnerFrame = Time.frameCount;
            s_Owner = null;

            TooltipDragUI origin = null;
            TooltipDragUI inside = null;

            foreach (TooltipDragUI tooltip in s_Dragging)
            {
                if (tooltip == null) continue;
                if (tooltip.m_IsOrigin && origin == null) origin = tooltip;
                if (!tooltip.PointerInside()) continue;

                // When both areas contain the pointer (full-screen areas), keep the origin.
                if (inside == null || tooltip.m_IsOrigin) inside = tooltip;
            }

            s_Owner = inside != null ? inside : origin;
            if (s_Owner == null && s_Dragging.Count > 0) s_Owner = s_Dragging[0];
            return s_Owner;
        }

        private void StopDragging()
        {
            this.m_IsDragging = false;
            this.m_IsOrigin = false;
            s_Dragging.Remove(this);
            s_OwnerFrame = -1;
        }

        private void Update()
        {
            this.m_ItemUI.RefreshCooldown(
                this.m_RuntimeItem?.Bag, 
                this.m_RuntimeItem?.Item
            );

            // DEMON INCURSION: the dragged picture shows the rotation the item will land with.
            bool rotated = this.m_RuntimeItem != null && this.m_RuntimeItem.IsRotated != BagCellUI.DragRotated;
            this.m_ItemUI.SetIconRotated(rotated);
        }

        // CALLBACKS: -----------------------------------------------------------------------------

        // DEMON INCURSION: every bag UI is its own canvas with the same sorting order, so a drag
        // started in one window was drawn under the other. While dragging, the window the drag
        // started in is drawn on top; its order goes back when the drag ends.
        private const int DRAG_SORTING_BOOST = 1000;
        private static Canvas s_RaisedCanvas;
        private static int s_RaisedOrder;
        private static bool s_RaisedOverride;

        private static void RaiseWindow(BagCellUI cellUI)
        {
            Canvas canvas = cellUI != null ? cellUI.GetComponentInParent<Canvas>() : null;
            if (canvas == null) return;
            canvas = canvas.rootCanvas;
            if (canvas == s_RaisedCanvas) return;

            LowerWindow();
            s_RaisedCanvas = canvas;
            s_RaisedOrder = canvas.sortingOrder;
            s_RaisedOverride = canvas.overrideSorting;
            canvas.sortingOrder = s_RaisedOrder + DRAG_SORTING_BOOST;
        }

        private static void LowerWindow()
        {
            if (s_RaisedCanvas != null)
            {
                s_RaisedCanvas.sortingOrder = s_RaisedOrder;
                s_RaisedCanvas.overrideSorting = s_RaisedOverride;
            }

            s_RaisedCanvas = null;
        }

        private void OnBeginDrag(BagCellUI cellUI, PointerEventData pointerEventData)
        {
            if (cellUI?.Cell?.RootRuntimeItem != null) RaiseWindow(cellUI); // DEMON INCURSION

            this.m_RuntimeItem = cellUI.Cell?.RootRuntimeItem;
            if (!this.CheckBagConditions(this.m_RuntimeItem?.Bag)) return;
            
            if (cellUI.Cell?.RootRuntimeItem == null)
            {
                this.SetTooltip(false);
                return;
            }

            this.m_ItemUI.RefreshUI(
                cellUI.Cell.RootRuntimeItem.Bag,
                cellUI.Cell.RootRuntimeItem, 
                true,
                true
            );
            
            if (this.m_CursorDragIcon != null)
            {
                Cursor.SetCursor(
                    this.m_CursorDragIcon,
                    this.m_CursorDragPointer,
                    CursorMode.Auto
                );
            }
            
            // DEMON INCURSION: shown by LateUpdate only while this one owns the drag picture.
            this.m_IsDragging = true;
            this.m_IsOrigin = this.IsSameUI(cellUI);
            if (!s_Dragging.Contains(this)) s_Dragging.Add(this);
            s_OwnerFrame = -1;

            this.SetTooltip(Owner() == this);
        }

        private void OnEndDrag(BagCellUI cellUI, PointerEventData pointerEventData)
        {
            LowerWindow(); // DEMON INCURSION
            this.StopDragging(); // DEMON INCURSION
            this.SetTooltip(false);
            if (this.m_CursorDragIcon != null)
            {
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            }
        }
    }
}