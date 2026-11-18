using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace GameCreator.Editor.Behavior
{
    /// <summary>
    /// DEMON INCURSION: keyboard shortcuts for every graph window (Unity's own F, Ctrl+A,
    /// Ctrl+C/V/X/D and Delete keep working):
    ///  - Space: add node (search)
    ///  - A: frame all nodes      - M: minimap on/off        - W: curved wires on/off
    ///  - Arrows: nudge selection (Shift = larger steps)
    ///  - Alt+Arrows: align selection (Left/Right/Top/Bottom)
    ///  - Alt+H / Alt+V: distribute selection horizontally / vertically
    ///  - 1: zoom to 100%
    /// </summary>
    internal class GraphShortcuts
    {
        [NonSerialized] private readonly TGraphTool m_GraphTool;
        [NonSerialized] private VisualElement m_Root;

        public Vector2 PointerLocal { get; private set; }

        public GraphShortcuts(TGraphTool graphTool)
        {
            this.m_GraphTool = graphTool;
        }

        public void Enable()
        {
            this.m_Root = this.m_GraphTool.Window.rootVisualElement;
            this.m_Root.RegisterCallback<KeyDownEvent>(this.OnKeyDown);
            this.m_GraphTool.RegisterCallback<PointerMoveEvent>(this.OnPointerMove);
        }

        public void Disable()
        {
            this.m_Root?.UnregisterCallback<KeyDownEvent>(this.OnKeyDown);
            this.m_GraphTool.UnregisterCallback<PointerMoveEvent>(this.OnPointerMove);
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            this.PointerLocal = this.m_GraphTool.WorldToLocal(evt.position);
        }

        private void OnKeyDown(KeyDownEvent evt)
        {
            // Typing into a field (inspector, blackboard, search) is not a shortcut.
            if (evt.target is VisualElement target && target != this.m_Root && !(target is TGraphTool)) return;
            if (this.m_GraphTool.Search != null && this.m_GraphTool.Search.IsOpen) return;
            if (evt.actionKey) return;

            bool shift = evt.shiftKey;
            bool alt = evt.altKey;
            float step = shift ? GraphModern.NUDGE_LARGE : GraphModern.NUDGE_SMALL;

            switch (evt.keyCode)
            {
                case KeyCode.Space when !alt && !shift:
                    this.m_GraphTool.OpenSearch(this.PointerLocal);
                    break;

                case KeyCode.A when !alt && !shift:
                    GraphModern.FrameAll(this.m_GraphTool);
                    break;

                case KeyCode.M when !alt && !shift:
                    GraphModern.ShowMinimap = !GraphModern.ShowMinimap;
                    break;

                case KeyCode.W when !alt && !shift:
                    GraphModern.CurvedWires = !GraphModern.CurvedWires;
                    break;

                case KeyCode.Alpha1 when !alt && !shift:
                    this.m_GraphTool.SetZoom(1f);
                    break;

                case KeyCode.H when alt:
                    GraphModern.DistributeSelection(this.m_GraphTool, true);
                    break;

                case KeyCode.V when alt:
                    GraphModern.DistributeSelection(this.m_GraphTool, false);
                    break;

                case KeyCode.LeftArrow:
                    if (alt) GraphModern.AlignSelection(this.m_GraphTool, GraphModern.Align.Left);
                    else GraphModern.NudgeSelection(this.m_GraphTool, Vector2.left * step);
                    break;

                case KeyCode.RightArrow:
                    if (alt) GraphModern.AlignSelection(this.m_GraphTool, GraphModern.Align.Right);
                    else GraphModern.NudgeSelection(this.m_GraphTool, Vector2.right * step);
                    break;

                case KeyCode.UpArrow:
                    if (alt) GraphModern.AlignSelection(this.m_GraphTool, GraphModern.Align.Top);
                    else GraphModern.NudgeSelection(this.m_GraphTool, Vector2.down * step);
                    break;

                case KeyCode.DownArrow:
                    if (alt) GraphModern.AlignSelection(this.m_GraphTool, GraphModern.Align.Bottom);
                    else GraphModern.NudgeSelection(this.m_GraphTool, Vector2.up * step);
                    break;

                default: return;
            }

            evt.StopPropagation();
        }
    }
}
