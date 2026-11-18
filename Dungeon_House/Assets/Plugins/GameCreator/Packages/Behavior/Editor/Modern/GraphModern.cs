using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GameCreator.Editor.Behavior
{
    /// <summary>
    /// DEMON INCURSION: shared settings and node layout tools for the modernised graph editors
    /// (State Machine, Behavior Tree, Action Plan, Utility Board).
    /// </summary>
    internal static class GraphModern
    {
        private const string KEY_CURVED = "gc:behavior:modern:curved-wires";
        private const string KEY_MINIMAP = "gc:behavior:modern:minimap";
        private const string KEY_FLOW = "gc:behavior:modern:flow";

        public const float NUDGE_SMALL = 10f;
        public const float NUDGE_LARGE = 50f;
        private const float FRAME_PADDING = 60f;

        public static readonly Color Accent = new Color(0.31f, 0.64f, 1f);
        public static readonly Color AccentSoft = new Color(0.31f, 0.64f, 1f, 0.35f);
        public static readonly Color Hover = new Color(0.62f, 0.68f, 0.76f);

        public static event Action EventChange;

        // SETTINGS: ------------------------------------------------------------------------------

        /// <summary>Smooth S-shaped wires instead of straight lines with rounded corners.</summary>
        public static bool CurvedWires
        {
            get => EditorPrefs.GetBool(KEY_CURVED, true);
            set { EditorPrefs.SetBool(KEY_CURVED, value); EventChange?.Invoke(); }
        }

        public static bool ShowMinimap
        {
            get => EditorPrefs.GetBool(KEY_MINIMAP, true);
            set { EditorPrefs.SetBool(KEY_MINIMAP, value); EventChange?.Invoke(); }
        }

        /// <summary>Animated dots run along wires leaving nodes that are running (Play mode).</summary>
        public static bool ShowFlow
        {
            get => EditorPrefs.GetBool(KEY_FLOW, true);
            set { EditorPrefs.SetBool(KEY_FLOW, value); EventChange?.Invoke(); }
        }

        // NODE KIND: -----------------------------------------------------------------------------

        /// <summary>"NodeToolBehaviorTreeComposite" becomes "gc-node--behavior-tree-composite".</summary>
        public static string KindClass(Type nodeToolType)
        {
            string name = nodeToolType.Name;
            if (name.StartsWith("NodeTool")) name = name.Substring("NodeTool".Length);

            StringBuilder builder = new StringBuilder("gc-node--");
            for (int i = 0; i < name.Length; ++i)
            {
                char c = name[i];
                if (char.IsUpper(c) && i > 0) builder.Append('-');
                builder.Append(char.ToLowerInvariant(c));
            }

            return builder.ToString();
        }

        // RECTS: ---------------------------------------------------------------------------------

        /// <summary>The node's rectangle in graph (content) space. Position is its top-centre.</summary>
        public static Rect NodeRect(TNodeTool node)
        {
            Vector2 size = node.layout.size;
            if (float.IsNaN(size.x) || size.x <= 0f) size = new Vector2(150f, 60f);
            return new Rect(node.Position.x - size.x * 0.5f, node.Position.y, size.x, size.y);
        }

        public static bool TryGetBounds(IEnumerable<TNodeTool> nodes, out Rect bounds)
        {
            bounds = default;
            bool any = false;

            foreach (TNodeTool node in nodes)
            {
                if (node == null) continue;
                Rect rect = NodeRect(node);
                bounds = any ? GraphUtils.ExpandWith(bounds, rect) : rect;
                any = true;
            }

            return any;
        }

        // FRAMING: -------------------------------------------------------------------------------

        /// <summary>Zooms and pans so every node is on screen.</summary>
        public static void FrameAll(TGraphTool graphTool)
        {
            if (graphTool == null) return;
            if (!TryGetBounds(graphTool.NodeTools.Values, out Rect bounds)) return;
            FrameRect(graphTool, bounds);
        }

        public static void FrameRect(TGraphTool graphTool, Rect bounds)
        {
            bounds = GraphUtils.Expand(bounds, FRAME_PADDING);
            Vector2 size = graphTool.View.layout.size;
            if (size.x <= 0f || size.y <= 0f) return;

            float scale = Mathf.Clamp(
                Mathf.Min(size.x / bounds.width, size.y / bounds.height),
                ManipulatorGraphZoom.ZOOM_MIN, 1f
            );

            graphTool.SetZoom(scale);
            CenterOn(graphTool, bounds.center);
        }

        /// <summary>Pans so a graph-space point sits in the middle of the window.</summary>
        public static void CenterOn(TGraphTool graphTool, Vector2 contentPoint)
        {
            Vector2 middle = graphTool.View.layout.size * 0.5f;
            Vector2 current = graphTool.View.ChangeToContentCoordinatesFrom(graphTool.View, middle);
            Vector2 delta = contentPoint - current;
            graphTool.SetPosition(graphTool.View.Position - delta * graphTool.View.Scale);
        }

        // ALIGN / DISTRIBUTE / NUDGE: ------------------------------------------------------------

        public enum Align { Left, Center, Right, Top, Middle, Bottom }

        public static void AlignSelection(TGraphTool graphTool, Align align)
        {
            List<TNodeTool> nodes = Movable(graphTool);
            if (nodes.Count < 2) return;
            graphTool.RecordUndo("Align Nodes");
            TryGetBounds(nodes, out Rect bounds);

            foreach (TNodeTool node in nodes)
            {
                Rect rect = NodeRect(node);
                Vector2 position = node.Position;

                switch (align)
                {
                    case Align.Left: position.x = bounds.xMin + rect.width * 0.5f; break;
                    case Align.Center: position.x = bounds.center.x; break;
                    case Align.Right: position.x = bounds.xMax - rect.width * 0.5f; break;
                    case Align.Top: position.y = bounds.yMin; break;
                    case Align.Middle: position.y = bounds.center.y - rect.height * 0.5f; break;
                    case Align.Bottom: position.y = bounds.yMax - rect.height; break;
                }

                node.PositionWithoutNotify = position;
            }

            graphTool.Refresh();
        }

        /// <summary>Spreads the selection so the gaps between nodes are equal.</summary>
        public static void DistributeSelection(TGraphTool graphTool, bool horizontal)
        {
            List<TNodeTool> nodes = Movable(graphTool);
            if (nodes.Count < 3) return;
            graphTool.RecordUndo("Distribute Nodes");

            nodes.Sort((a, b) => horizontal
                ? NodeRect(a).xMin.CompareTo(NodeRect(b).xMin)
                : NodeRect(a).yMin.CompareTo(NodeRect(b).yMin));

            Rect first = NodeRect(nodes[0]);
            Rect last = NodeRect(nodes[nodes.Count - 1]);

            float used = 0f;
            foreach (TNodeTool node in nodes) used += horizontal ? NodeRect(node).width : NodeRect(node).height;

            float span = horizontal ? last.xMax - first.xMin : last.yMax - first.yMin;
            float gap = (span - used) / (nodes.Count - 1);
            float cursor = horizontal ? first.xMin : first.yMin;

            foreach (TNodeTool node in nodes)
            {
                Rect rect = NodeRect(node);
                Vector2 position = node.Position;

                if (horizontal) position.x = cursor + rect.width * 0.5f;
                else position.y = cursor;

                node.PositionWithoutNotify = position;
                cursor += (horizontal ? rect.width : rect.height) + gap;
            }

            graphTool.Refresh();
        }

        public static void NudgeSelection(TGraphTool graphTool, Vector2 offset)
        {
            List<TNodeTool> nodes = Movable(graphTool);
            if (nodes.Count == 0) return;
            graphTool.RecordUndo("Nudge Nodes");

            foreach (TNodeTool node in nodes) node.PositionWithoutNotify = node.Position + offset;
            graphTool.Refresh();
        }

        private static List<TNodeTool> Movable(TGraphTool graphTool)
        {
            List<TNodeTool> list = new List<TNodeTool>();
            if (graphTool == null || EditorApplication.isPlayingOrWillChangePlaymode) return list;

            foreach (TNodeTool node in graphTool.Window.Selection.Group)
            {
                if (node != null && node.CanMove) list.Add(node);
            }

            return list;
        }
    }
}
