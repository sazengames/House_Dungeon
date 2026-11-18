using System;
using System.Collections.Generic;
using GameCreator.Runtime.Behavior;
using GameCreator.Runtime.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace GameCreator.Editor.Behavior
{
    /// <summary>
    /// DEMON INCURSION: a small overview of the whole graph in the bottom-right corner.
    /// Nodes are drawn as rounded blocks (coloured by their play-mode status), the visible area
    /// as an outline. Click or drag on it to move the view. Toggle with M or the toolbar.
    /// </summary>
    internal class GraphMinimap : VisualElement
    {
        private const string NAME = "GC-Graph-Minimap";
        private const float WIDTH = 220f;
        private const float HEIGHT = 150f;
        private const float PADDING = 8f;

        private static readonly Color COLOR_NODE = new Color(0.55f, 0.6f, 0.68f, 0.85f);
        private static readonly Color COLOR_SELECTED = new Color(0.31f, 0.64f, 1f, 1f);
        private static readonly Color COLOR_VIEW = new Color(1f, 1f, 1f, 0.75f);
        private static readonly Color COLOR_VIEW_FILL = new Color(1f, 1f, 1f, 0.06f);

        [NonSerialized] private readonly TGraphTool m_GraphTool;
        [NonSerialized] private bool m_Dragging;

        // Graph-space rectangle mapped into the minimap, and the mapping.
        [NonSerialized] private Rect m_World;
        [NonSerialized] private float m_Ratio = 1f;
        [NonSerialized] private Vector2 m_Offset;

        public GraphMinimap(TGraphTool graphTool)
        {
            this.m_GraphTool = graphTool;
            this.name = NAME;
            this.pickingMode = PickingMode.Position;

            this.style.position = Position.Absolute;
            this.style.right = 12;
            this.style.bottom = 12;
            this.style.width = WIDTH;
            this.style.height = HEIGHT;

            this.generateVisualContent += this.OnGenerateVisualContent;

            this.RegisterCallback<PointerDownEvent>(this.OnPointerDown);
            this.RegisterCallback<PointerMoveEvent>(this.OnPointerMove);
            this.RegisterCallback<PointerUpEvent>(this.OnPointerUp);
            this.RegisterCallback<WheelEvent>(evt => evt.StopPropagation());

            this.RefreshVisibility();
        }

        public void RefreshVisibility()
        {
            this.style.display = GraphModern.ShowMinimap ? DisplayStyle.Flex : DisplayStyle.None;
            this.MarkDirtyRepaint();
        }

        // DRAWING: -------------------------------------------------------------------------------

        private void OnGenerateVisualContent(MeshGenerationContext context)
        {
            if (this.m_GraphTool == null) return;
            Painter2D painter = context.painter2D;

            Rect area = new Rect(PADDING, PADDING, WIDTH - PADDING * 2f, HEIGHT - PADDING * 2f);
            Rect view = this.VisibleRect();

            // Keep the mapping still while dragging, so the view doesn't slide under the pointer.
            if (!this.m_Dragging)
            {
                bool hasNodes = GraphModern.TryGetBounds(this.m_GraphTool.NodeTools.Values, out Rect bounds);
                this.m_World = hasNodes ? GraphUtils.ExpandWith(bounds, view) : view;
                this.m_World = GraphUtils.Expand(this.m_World, 40f);

                this.m_Ratio = Mathf.Min(area.width / this.m_World.width, area.height / this.m_World.height);
                Vector2 used = this.m_World.size * this.m_Ratio;
                this.m_Offset = area.position + (area.size - used) * 0.5f;
            }

            HashSet<TNodeTool> selected = new HashSet<TNodeTool>(this.m_GraphTool.Window.Selection.Group);

            foreach (KeyValuePair<string, TNodeTool> entry in this.m_GraphTool.NodeTools)
            {
                TNodeTool node = entry.Value;
                if (node == null) continue;

                Rect rect = this.ToMinimap(GraphModern.NodeRect(node));
                painter.fillColor = selected.Contains(node) ? COLOR_SELECTED : this.StatusColor(node);
                FillRounded(painter, rect, Mathf.Min(3f, rect.height * 0.3f));
            }

            Rect viewRect = this.ToMinimap(view);
            painter.fillColor = COLOR_VIEW_FILL;
            FillRounded(painter, viewRect, 2f);

            painter.strokeColor = COLOR_VIEW;
            painter.lineWidth = 1.5f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(viewRect.xMin, viewRect.yMin));
            painter.LineTo(new Vector2(viewRect.xMax, viewRect.yMin));
            painter.LineTo(new Vector2(viewRect.xMax, viewRect.yMax));
            painter.LineTo(new Vector2(viewRect.xMin, viewRect.yMax));
            painter.ClosePath();
            painter.Stroke();
        }

        private Color StatusColor(TNodeTool node)
        {
            if (!Application.isPlaying) return COLOR_NODE;

            Status status = TargetUtils.Get?.GetStatus(new IdString(node.NodeId)) ?? Status.Ready;
            return status == Status.Ready ? COLOR_NODE : GraphUtils.GetColor(status, COLOR_NODE);
        }

        private static void FillRounded(Painter2D painter, Rect rect, float radius)
        {
            if (rect.width < 1f) rect.width = 1f;
            if (rect.height < 1f) rect.height = 1f;
            radius = Mathf.Min(radius, rect.width * 0.5f, rect.height * 0.5f);

            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.xMin + radius, rect.yMin));
            painter.ArcTo(new Vector2(rect.xMax, rect.yMin), new Vector2(rect.xMax, rect.yMax), radius);
            painter.ArcTo(new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMin, rect.yMax), radius);
            painter.ArcTo(new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMin, rect.yMin), radius);
            painter.ArcTo(new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin), radius);
            painter.ClosePath();
            painter.Fill();
        }

        // MAPPING: -------------------------------------------------------------------------------

        private Rect VisibleRect()
        {
            GraphView view = this.m_GraphTool.View;
            Vector2 min = view.ChangeToContentCoordinatesFrom(view, Vector2.zero);
            Vector2 max = view.ChangeToContentCoordinatesFrom(view, view.layout.size);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private Rect ToMinimap(Rect world)
        {
            Vector2 min = this.m_Offset + (world.min - this.m_World.min) * this.m_Ratio;
            return new Rect(min, world.size * this.m_Ratio);
        }

        private Vector2 ToWorld(Vector2 local)
        {
            return this.m_World.min + (local - this.m_Offset) / Mathf.Max(0.0001f, this.m_Ratio);
        }

        // INPUT: ---------------------------------------------------------------------------------

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0) return;

            this.m_Dragging = true;
            this.CapturePointer(evt.pointerId);
            this.MoveTo(evt.localPosition);
            evt.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (!this.m_Dragging) return;
            this.MoveTo(evt.localPosition);
            evt.StopPropagation();
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (!this.m_Dragging) return;

            this.m_Dragging = false;
            this.ReleasePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void MoveTo(Vector2 local)
        {
            GraphModern.CenterOn(this.m_GraphTool, this.ToWorld(local));
            this.MarkDirtyRepaint();
        }
    }
}
