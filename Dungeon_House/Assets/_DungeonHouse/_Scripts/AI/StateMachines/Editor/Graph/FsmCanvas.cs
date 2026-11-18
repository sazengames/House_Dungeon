// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): the pan/zoom canvas of the state machine editor.
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DemonIncursion.StateMachines.EditorTools
{
    /// <summary>
    /// Draws the grid, the states and the transition links, and handles every mouse / keyboard edit.
    /// Drag from a transition row to a state to connect it; drop on empty space to make a new state.
    /// </summary>
    public class FsmCanvas : VisualElement
    {
        private enum DragMode { None, Pan, Marquee, MoveStates, PendingConnect, Connect }

        private const float MinZoom = 0.25f;
        private const float MaxZoom = 2f;

        private sealed class Layer : VisualElement
        {
            public Layer(bool stretch)
            {
                style.position = Position.Absolute;
                pickingMode = PickingMode.Ignore;
                style.left = 0;
                style.top = 0;
                if (stretch)
                {
                    style.right = 0;
                    style.bottom = 0;
                }
                else
                {
                    style.transformOrigin = new TransformOrigin(0, 0, 0);
                }
            }
        }

        // ---------- State ----------

        private FsmTarget _target;
        private readonly Dictionary<FsmState, FsmStateView> _views = new Dictionary<FsmState, FsmStateView>();
        private readonly HashSet<string> _selected = new HashSet<string>();
        private string _selectedEdgeState;
        private int _selectedEdgeIndex = -1;

        private Vector2 _pan;
        private float _zoom = 1f;

        private readonly Layer _edgeLayer;
        private readonly Layer _nodeLayer;
        private readonly VisualElement _marquee;
        private readonly Label _hint;
        private VisualElement _prompt;

        private DragMode _mode;
        private Vector2 _dragStartLocal;
        private Vector2 _lastLocal;
        private Vector2 _mouseLocal;
        private bool _dragRecorded;
        private FsmStateView _connectView;
        private int _connectRow;
        private readonly List<(FsmState state, Vector2 start)> _moving = new List<(FsmState, Vector2)>();

        private string _activeStateId;
        private string _flashState;
        private int _flashIndex = -1;
        private string _flashGlobalEvent;
        private double _flashUntil;

        private static List<FsmState> _clipboard;

        // ---------- Events ----------

        public event Action SelectionChanged;
        public event Action GraphChanged;

        /// <summary>The user wants to go inside a state's sub-machine (state, action index).</summary>
        public event Action<FsmState, int> OpenSubMachine;

        // ---------- Setup ----------

        public FsmCanvas()
        {
            focusable = true;
            style.flexGrow = 1;
            style.overflow = Overflow.Hidden;
            style.backgroundColor = new Color(0.16f, 0.16f, 0.16f);
            generateVisualContent += DrawGrid;

            _edgeLayer = new Layer(true);
            _nodeLayer = new Layer(false);
            _edgeLayer.generateVisualContent += DrawEdges;
            Add(_edgeLayer);
            Add(_nodeLayer);

            _marquee = new VisualElement { pickingMode = PickingMode.Ignore };
            _marquee.style.position = Position.Absolute;
            _marquee.style.display = DisplayStyle.None;
            _marquee.style.backgroundColor = new Color(0.4f, 0.7f, 1f, 0.1f);
            FsmStateView.SetBorder(_marquee, 1f, new Color(0.4f, 0.7f, 1f, 0.8f));
            Add(_marquee);

            _hint = new Label { pickingMode = PickingMode.Ignore };
            _hint.style.position = Position.Absolute;
            _hint.style.left = 8;
            _hint.style.bottom = 6;
            _hint.style.fontSize = 10;
            _hint.style.color = new Color(1f, 1f, 1f, 0.35f);
            _hint.text = "Right-click: add state / transition  •  Drag an event row onto a state to connect (or onto empty space for a new state)  •  Double-click: rename / open sub-machine  •  Ctrl+L: auto layout  •  Middle / Alt-drag: pan  •  Wheel: zoom  •  F / A: frame";
            Add(_hint);

            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<KeyDownEvent>(OnKeyDown);
            RegisterCallback<ValidateCommandEvent>(OnValidateCommand);
            RegisterCallback<ExecuteCommandEvent>(OnExecuteCommand);
            RegisterCallback<GeometryChangedEvent>(_ => _edgeLayer.MarkDirtyRepaint());
        }

        public FsmTarget Target => _target;

        public void SetTarget(FsmTarget target)
        {
            bool same = target != null && _target != null && target.Graph == _target.Graph && target.Owner == _target.Owner;
            _target = target;
            if (!same)
            {
                _selected.Clear();
                _selectedEdgeState = null;
                _activeStateId = null;
                if (target != null)
                {
                    _zoom = Mathf.Clamp(target.Graph.viewZoom <= 0f ? 1f : target.Graph.viewZoom, MinZoom, MaxZoom);
                    _pan = target.Graph.viewPosition;
                }
            }

            Rebuild();
            if (!same && target != null && target.Graph.viewPosition == Vector2.zero)
                schedule.Execute(FrameAll).ExecuteLater(50);
            SelectionChanged?.Invoke();
        }

        // ---------- Selection (for the side panel) ----------

        public List<FsmState> SelectedStates
        {
            get
            {
                var list = new List<FsmState>();
                if (_target == null)
                    return list;
                foreach (FsmState state in _target.Graph.states)
                    if (state != null && _selected.Contains(state.Id))
                        list.Add(state);
                return list;
            }
        }

        public void Select(FsmState state, bool additive = false)
        {
            if (!additive)
                _selected.Clear();
            if (state != null)
                _selected.Add(state.Id);
            _selectedEdgeState = null;
            UpdateSelection();
        }

        public void ClearSelection()
        {
            _selected.Clear();
            _selectedEdgeState = null;
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            foreach (KeyValuePair<FsmState, FsmStateView> pair in _views)
                pair.Value.Selected = _selected.Contains(pair.Key.Id);
            _edgeLayer.MarkDirtyRepaint();
            SelectionChanged?.Invoke();
        }

        // ---------- Building ----------

        /// <summary>Recreates every state view (after structural edits and Undo).</summary>
        public void Rebuild()
        {
            _nodeLayer.Clear();
            _views.Clear();
            ClosePrompt();

            if (_target == null || !_target.IsValid)
            {
                _edgeLayer.MarkDirtyRepaint();
                return;
            }

            foreach (FsmState state in _target.Graph.states)
            {
                if (state == null || _views.ContainsKey(state))
                    continue;
                var view = new FsmStateView(state);
                view.RegisterCallback<GeometryChangedEvent>(_ => _edgeLayer.MarkDirtyRepaint());
                _views[state] = view;
                _nodeLayer.Add(view);
            }

            var existing = new HashSet<string>();
            foreach (FsmState state in _target.Graph.states)
                if (state != null)
                    existing.Add(state.Id);
            _selected.RemoveWhere(id => !existing.Contains(id));

            RefreshNodes();
            ApplyTransform();
        }

        /// <summary>Re-reads names, rows and tags without recreating the views.</summary>
        public void RefreshNodes()
        {
            if (_target == null || !_target.IsValid)
                return;

            // A state was added or removed from somewhere else (side panel, Undo): rebuild instead
            int count = 0;
            foreach (FsmState state in _target.Graph.states)
            {
                if (state == null)
                    continue;
                count++;
                if (!_views.ContainsKey(state))
                {
                    Rebuild();
                    return;
                }
            }

            if (count != _views.Count)
            {
                Rebuild();
                return;
            }

            FsmGraph graph = _target.Graph;
            var names = new HashSet<string>();
            var duplicates = new HashSet<string>();
            foreach (FsmState state in graph.states)
                if (state != null && !names.Add(state.name))
                    duplicates.Add(state.name);

            foreach (KeyValuePair<FsmState, FsmStateView> pair in _views)
            {
                var globals = new List<string>();
                foreach (FsmTransition t in graph.globalTransitions)
                    if (t != null && t.targetState == pair.Key.Id)
                        globals.Add(t.eventName);

                string problem = null;
                if (duplicates.Contains(pair.Key.name))
                    problem = "Another state has the same name.";
                else if (pair.Key.actions.Exists(a => a == null))
                    problem = "An action's script is missing (renamed or deleted).";

                pair.Value.Refresh(graph, globals, problem);
                pair.Value.Selected = _selected.Contains(pair.Key.Id);
                pair.Value.SetLive(pair.Key.Id == _activeStateId, 0f);
            }

            _edgeLayer.MarkDirtyRepaint();
        }

        // ---------- Live (Play mode) ----------

        /// <summary>Highlights the active state; progress (0..1) shows as a bar under its header.</summary>
        public void SetActiveState(string stateId, float progress)
        {
            if (_activeStateId != stateId)
            {
                _activeStateId = stateId;
                foreach (KeyValuePair<FsmState, FsmStateView> pair in _views)
                    pair.Value.SetLive(pair.Key.Id == stateId, 0f);
            }

            foreach (KeyValuePair<FsmState, FsmStateView> pair in _views)
                if (pair.Key.Id == stateId)
                    pair.Value.SetLive(true, progress);

            if (EditorApplication.timeSinceStartup < _flashUntil + 0.1)
                _edgeLayer.MarkDirtyRepaint();
        }

        /// <summary>Briefly lights up the link that was just taken.</summary>
        public void FlashTransition(FsmState from, string eventName)
        {
            _flashState = null;
            _flashIndex = -1;
            _flashGlobalEvent = null;

            if (from != null)
            {
                int index = from.transitions.FindIndex(t => t != null && t.eventName == eventName);
                if (index >= 0)
                {
                    _flashState = from.Id;
                    _flashIndex = index;
                }
            }

            if (_flashIndex < 0)
                _flashGlobalEvent = eventName;

            _flashUntil = EditorApplication.timeSinceStartup + 0.6;
            _edgeLayer.MarkDirtyRepaint();
        }

        // ---------- View transform ----------

        private Vector2 ToContent(Vector2 local) => (local - _pan) / _zoom;

        private void ApplyTransform()
        {
            _nodeLayer.style.translate = new UnityEngine.UIElements.Translate(_pan.x, _pan.y);
            _nodeLayer.style.scale = new UnityEngine.UIElements.Scale(new Vector3(_zoom, _zoom, 1f));
            if (_target != null && _target.IsValid)
            {
                _target.Graph.viewPosition = _pan;
                _target.Graph.viewZoom = _zoom;
            }

            MarkDirtyRepaint();
            _edgeLayer.MarkDirtyRepaint();
        }

        public void FrameAll()
        {
            var rects = new List<Rect>();
            foreach (FsmStateView view in _views.Values)
                rects.Add(view.Rect);
            Frame(rects);
        }

        public void FrameSelection()
        {
            var rects = new List<Rect>();
            foreach (KeyValuePair<FsmState, FsmStateView> pair in _views)
                if (_selected.Contains(pair.Key.Id))
                    rects.Add(pair.Value.Rect);
            if (rects.Count == 0)
                FrameAll();
            else
                Frame(rects);
        }

        private void Frame(List<Rect> rects)
        {
            if (rects.Count == 0 || layout.width < 1f || float.IsNaN(layout.width))
                return;

            Rect bounds = rects[0];
            foreach (Rect r in rects)
                bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, r.xMin), Mathf.Min(bounds.yMin, r.yMin - 20f), Mathf.Max(bounds.xMax, r.xMax), Mathf.Max(bounds.yMax, r.yMax));

            const float padding = 70f;
            float zoomX = (layout.width - padding * 2f) / Mathf.Max(1f, bounds.width);
            float zoomY = (layout.height - padding * 2f) / Mathf.Max(1f, bounds.height);
            _zoom = Mathf.Clamp(Mathf.Min(zoomX, zoomY), MinZoom, 1f);
            _pan = new Vector2(layout.width * 0.5f, layout.height * 0.5f) - bounds.center * _zoom;
            ApplyTransform();
        }

        /// <summary>Scrolls so a state is centered (used by the side panel's "Show").</summary>
        public void FocusState(FsmState state)
        {
            if (state == null || !_views.TryGetValue(state, out FsmStateView view))
                return;
            _pan = new Vector2(layout.width * 0.5f, layout.height * 0.5f) - view.Rect.center * _zoom;
            ApplyTransform();
        }

        /// <summary>A free spot near the middle of the view (for "Add State" from the toolbar).</summary>
        public Vector2 ViewCenterContent() => ToContent(new Vector2(layout.width * 0.5f - FsmStateView.Width * 0.5f * _zoom, layout.height * 0.4f));

        private void OnWheel(WheelEvent evt)
        {
            Vector2 mouse = evt.localMousePosition;
            Vector2 content = ToContent(mouse);
            _zoom = Mathf.Clamp(_zoom * (1f - evt.delta.y * 0.04f), MinZoom, MaxZoom);
            _pan = mouse - content * _zoom;
            ApplyTransform();
            evt.StopPropagation();
        }

        // ---------- Drawing ----------

        private void DrawGrid(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            Painter2D painter = context.painter2D;

            void Lines(float spacing, Color color)
            {
                float step = spacing * _zoom;
                if (step < 8f)
                    return;

                painter.strokeColor = color;
                painter.lineWidth = 1f;
                painter.BeginPath();
                for (float x = Mathf.Repeat(_pan.x, step); x < rect.width; x += step)
                {
                    painter.MoveTo(new Vector2(x, 0f));
                    painter.LineTo(new Vector2(x, rect.height));
                }

                for (float y = Mathf.Repeat(_pan.y, step); y < rect.height; y += step)
                {
                    painter.MoveTo(new Vector2(0f, y));
                    painter.LineTo(new Vector2(rect.width, y));
                }

                painter.Stroke();
            }

            Lines(20f, new Color(1f, 1f, 1f, 0.025f));
            Lines(100f, new Color(1f, 1f, 1f, 0.06f));
        }

        private Rect LocalBounds(VisualElement element) => _edgeLayer.WorldToLocal(element.worldBound);

        /// <summary>Where a link from a row leaves (right edge, or left when the target is to the left) and where it enters the target's header.</summary>
        private bool GetLink(FsmStateView from, int row, FsmStateView to, out Vector2 start, out Vector2 end, out bool startRight, out bool endLeft)
        {
            start = end = default;
            startRight = endLeft = true;
            VisualElement rowElement = from.GetRow(row);
            if (rowElement == null || float.IsNaN(rowElement.worldBound.width))
                return false;

            Rect rowRect = LocalBounds(rowElement);
            Rect fromBox = LocalBounds(from.Box);
            Rect header = LocalBounds(to.Header);

            if (to == from)
            {
                // Self loop: out the right side, back into the right of the header
                start = new Vector2(fromBox.xMax, rowRect.center.y);
                end = new Vector2(fromBox.xMax, header.center.y);
                startRight = true;
                endLeft = false;
                return true;
            }

            startRight = header.center.x >= fromBox.center.x || header.xMin > fromBox.xMax;
            if (header.xMax < fromBox.xMin)
                startRight = false;

            start = new Vector2(startRight ? fromBox.xMax : fromBox.xMin, rowRect.center.y);
            endLeft = start.x <= header.center.x;
            end = new Vector2(endLeft ? header.xMin : header.xMax, header.center.y);
            return true;
        }

        private void DrawEdges(MeshGenerationContext context)
        {
            if (_target == null || !_target.IsValid)
                return;

            Painter2D painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            bool flashing = EditorApplication.timeSinceStartup < _flashUntil;

            foreach (KeyValuePair<FsmState, FsmStateView> pair in _views)
            {
                FsmState state = pair.Key;
                for (int i = 0; i < state.transitions.Count; i++)
                {
                    FsmTransition t = state.transitions[i];
                    FsmState to = t != null ? _target.Graph.FindState(t.targetState) : null;
                    if (to == null || !_views.TryGetValue(to, out FsmStateView toView))
                        continue;
                    if (!GetLink(pair.Value, i, toView, out Vector2 start, out Vector2 end, out bool startRight, out bool endLeft))
                        continue;

                    Color color = new Color(0.7f, 0.7f, 0.7f, 0.85f);
                    float width = 2.5f;
                    if (state.Id == _selectedEdgeState && i == _selectedEdgeIndex)
                    {
                        color = FsmStateView.SelectedColor;
                        width = 4f;
                    }
                    else if (flashing && state.Id == _flashState && i == _flashIndex)
                    {
                        color = FsmStateView.ActiveColor;
                        width = 4.5f;
                    }
                    else if (_selected.Contains(state.Id) || _selected.Contains(to.Id))
                    {
                        color = new Color(0.85f, 0.9f, 1f, 1f);
                        width = 3f;
                    }

                    DrawLink(painter, start, end, startRight, endLeft, color, width * Mathf.Max(0.6f, _zoom));
                }
            }

            // Flash the global tag's state when a global transition fired
            if (flashing && _flashGlobalEvent != null && _activeStateId != null)
            {
                foreach (KeyValuePair<FsmState, FsmStateView> pair in _views)
                {
                    if (pair.Key.Id != _activeStateId)
                        continue;
                    Rect box = LocalBounds(pair.Value.Box);
                    painter.strokeColor = FsmStateView.ActiveColor;
                    painter.lineWidth = 2f;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(box.center.x, box.yMin - 26f * _zoom));
                    painter.LineTo(new Vector2(box.center.x, box.yMin));
                    painter.Stroke();
                }
            }

            // The link being dragged
            if (_mode == DragMode.Connect && _connectView != null)
            {
                VisualElement row = _connectView.GetRow(_connectRow);
                if (row != null)
                {
                    Rect rowRect = LocalBounds(row);
                    Rect box = LocalBounds(_connectView.Box);
                    bool right = _mouseLocal.x >= box.center.x;
                    var start = new Vector2(right ? box.xMax : box.xMin, rowRect.center.y);
                    DrawLink(painter, start, _mouseLocal, right, start.x <= _mouseLocal.x, Color.white, 2.5f);
                }
            }
        }

        private void GetBezier(Vector2 start, Vector2 end, bool startRight, bool endLeft, out Vector2 c1, out Vector2 c2)
        {
            float bend = Mathf.Max(40f * _zoom, Mathf.Abs(end.x - start.x) * 0.45f);
            if (startRight && !endLeft && Mathf.Abs(end.x - start.x) < 5f)
                bend = 45f * _zoom; // self loop
            c1 = start + new Vector2(startRight ? bend : -bend, 0f);
            c2 = end + new Vector2(endLeft ? -bend : bend, 0f);
        }

        private void DrawLink(Painter2D painter, Vector2 start, Vector2 end, bool startRight, bool endLeft, Color color, float width)
        {
            GetBezier(start, end, startRight, endLeft, out Vector2 c1, out Vector2 c2);
            painter.strokeColor = color;
            painter.lineWidth = Mathf.Max(1.5f, width);
            painter.BeginPath();
            painter.MoveTo(start);
            painter.BezierCurveTo(c1, c2, end);
            painter.Stroke();

            // Arrowhead pointing into the target
            float size = Mathf.Max(6f, 9f * _zoom);
            Vector2 dir = endLeft ? Vector2.right : Vector2.left;
            Vector2 side = new Vector2(0f, size * 0.55f);
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(end);
            painter.LineTo(end - dir * size + side);
            painter.LineTo(end - dir * size - side);
            painter.ClosePath();
            painter.Fill();
        }

        private static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude < 0.0001f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>The link under a point (local space), if any.</summary>
        private bool HitLink(Vector2 local, out FsmState state, out int index)
        {
            state = null;
            index = -1;
            if (_target == null)
                return false;

            float best = 7f;
            foreach (KeyValuePair<FsmState, FsmStateView> pair in _views)
            {
                for (int i = 0; i < pair.Key.transitions.Count; i++)
                {
                    FsmTransition t = pair.Key.transitions[i];
                    FsmState to = t != null ? _target.Graph.FindState(t.targetState) : null;
                    if (to == null || !_views.TryGetValue(to, out FsmStateView toView))
                        continue;
                    if (!GetLink(pair.Value, i, toView, out Vector2 start, out Vector2 end, out bool startRight, out bool endLeft))
                        continue;

                    GetBezier(start, end, startRight, endLeft, out Vector2 c1, out Vector2 c2);
                    Vector2 previous = start;
                    for (int s = 1; s <= 20; s++)
                    {
                        Vector2 point = Bezier(start, c1, c2, end, s / 20f);
                        float d = DistanceToSegment(local, previous, point);
                        if (d < best)
                        {
                            best = d;
                            state = pair.Key;
                            index = i;
                        }

                        previous = point;
                    }
                }
            }

            return state != null;
        }

        // ---------- Finding what's under the mouse ----------

        private static T FindAncestor<T>(VisualElement element, VisualElement stop) where T : class
        {
            for (VisualElement e = element; e != null && e != stop; e = e.parent)
                if (e is T match)
                    return match;
            return null;
        }

        private static FsmStateView.RowTag FindRow(VisualElement element, VisualElement stop)
        {
            for (VisualElement e = element; e != null && e != stop; e = e.parent)
                if (e.userData is FsmStateView.RowTag tag)
                    return tag;
            return null;
        }

        private FsmStateView ViewAt(Vector2 panelPosition)
        {
            foreach (FsmStateView view in _views.Values)
                if (view.Box.worldBound.Contains(panelPosition))
                    return view;
            return null;
        }

        // ---------- Mouse ----------

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (_target == null || !_target.IsValid)
                return;
            if (_prompt != null && IsUnder(evt.target as VisualElement, _prompt))
                return;

            ClosePrompt();
            Focus();
            Vector2 local = this.WorldToLocal(evt.position);
            _mouseLocal = _lastLocal = _dragStartLocal = local;
            var element = evt.target as VisualElement;
            FsmStateView view = FindAncestor<FsmStateView>(element, this);
            FsmStateView.RowTag row = FindRow(element, this);

            // Pan
            if (evt.button == 2 || (evt.button == 0 && evt.altKey))
            {
                BeginDrag(DragMode.Pan, evt.pointerId);
                evt.StopPropagation();
                return;
            }

            // Context menu
            if (evt.button == 1)
            {
                Vector2 content = ToContent(local);
                if (row != null)
                    ShowRowMenu(row.View.State, row.Index);
                else if (view != null)
                {
                    if (!_selected.Contains(view.State.Id))
                        Select(view.State);
                    ShowStateMenu(view.State, local);
                }
                else if (HitLink(local, out FsmState linkState, out int linkIndex))
                {
                    SelectLink(linkState, linkIndex);
                    ShowRowMenu(linkState, linkIndex);
                }
                else
                    ShowCanvasMenu(content, local);

                evt.StopPropagation();
                return;
            }

            if (evt.button != 0)
                return;

            if (row != null)
            {
                _connectView = row.View;
                _connectRow = row.Index;
                BeginDrag(DragMode.PendingConnect, evt.pointerId);
                evt.StopPropagation();
                return;
            }

            if (view != null)
            {
                bool additive = evt.shiftKey || evt.actionKey;
                if (evt.clickCount == 2)
                {
                    Select(view.State);
                    List<int> subs = FsmEditorUtility.SubMachineActions(view.State);
                    if (subs.Count > 0)
                        OpenSubMachine?.Invoke(view.State, subs[0]);
                    else
                        BeginRename(view.State);
                    evt.StopPropagation();
                    return;
                }

                if (additive && _selected.Contains(view.State.Id))
                {
                    _selected.Remove(view.State.Id);
                    UpdateSelection();
                    evt.StopPropagation();
                    return;
                }

                if (!_selected.Contains(view.State.Id))
                    Select(view.State, additive);
                else
                {
                    _selectedEdgeState = null;
                    _edgeLayer.MarkDirtyRepaint();
                }

                _moving.Clear();
                foreach (FsmState state in SelectedStates)
                    _moving.Add((state, state.position));
                _dragRecorded = false;
                BeginDrag(DragMode.MoveStates, evt.pointerId);
                evt.StopPropagation();
                return;
            }

            if (HitLink(local, out FsmState hitState, out int hitIndex))
            {
                SelectLink(hitState, hitIndex);
                evt.StopPropagation();
                return;
            }

            // Empty space: marquee
            if (!evt.shiftKey && !evt.actionKey)
                ClearSelection();
            BeginDrag(DragMode.Marquee, evt.pointerId);
            UpdateMarquee(local);
            _marquee.style.display = DisplayStyle.Flex;
            evt.StopPropagation();
        }

        private static bool IsUnder(VisualElement element, VisualElement ancestor)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (e == ancestor)
                    return true;
            return false;
        }

        private void SelectLink(FsmState state, int index)
        {
            _selected.Clear();
            _selected.Add(state.Id);
            _selectedEdgeState = state.Id;
            _selectedEdgeIndex = index;
            foreach (KeyValuePair<FsmState, FsmStateView> pair in _views)
                pair.Value.Selected = _selected.Contains(pair.Key.Id);
            _edgeLayer.MarkDirtyRepaint();
            SelectionChanged?.Invoke();
        }

        private void BeginDrag(DragMode mode, int pointerId)
        {
            _mode = mode;
            this.CapturePointer(pointerId);
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            Vector2 local = this.WorldToLocal(evt.position);
            Vector2 delta = local - _lastLocal;
            _lastLocal = local;
            _mouseLocal = local;

            switch (_mode)
            {
                case DragMode.Pan:
                    _pan += delta;
                    ApplyTransform();
                    break;

                case DragMode.MoveStates:
                    if (!_dragRecorded && (local - _dragStartLocal).sqrMagnitude > 9f)
                    {
                        FsmEditorUtility.Record(_target, "Move States");
                        _dragRecorded = true;
                    }

                    if (_dragRecorded)
                    {
                        Vector2 offset = (local - _dragStartLocal) / _zoom;
                        foreach ((FsmState state, Vector2 start) in _moving)
                        {
                            state.position = evt.shiftKey ? start + offset : FsmEditorUtility.Snap(start + offset);
                            if (_views.TryGetValue(state, out FsmStateView v))
                            {
                                v.style.left = state.position.x;
                                v.style.top = state.position.y;
                            }
                        }

                        _edgeLayer.MarkDirtyRepaint();
                    }

                    break;

                case DragMode.PendingConnect:
                    if ((local - _dragStartLocal).sqrMagnitude > 25f)
                        _mode = DragMode.Connect;
                    break;

                case DragMode.Connect:
                    _edgeLayer.MarkDirtyRepaint();
                    break;

                case DragMode.Marquee:
                    UpdateMarquee(local);
                    break;
            }
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            Vector2 local = this.WorldToLocal(evt.position);
            DragMode mode = _mode;
            _mode = DragMode.None;
            if (this.HasPointerCapture(evt.pointerId))
                this.ReleasePointer(evt.pointerId);

            switch (mode)
            {
                case DragMode.MoveStates:
                    if (_dragRecorded)
                        Commit(false);
                    break;

                case DragMode.PendingConnect:
                    // A click on a row: select its state and link
                    if (_connectView != null)
                        SelectLink(_connectView.State, _connectRow);
                    break;

                case DragMode.Connect:
                    FinishConnect(evt.position, local);
                    break;

                case DragMode.Marquee:
                    Rect area = MarqueeRect(local);
                    foreach (KeyValuePair<FsmState, FsmStateView> pair in _views)
                    {
                        Rect box = LocalBounds(pair.Value.Box);
                        if (area.Overlaps(box))
                            _selected.Add(pair.Key.Id);
                    }

                    _marquee.style.display = DisplayStyle.None;
                    UpdateSelection();
                    break;
            }

            _connectView = null;
            _edgeLayer.MarkDirtyRepaint();
        }

        private void FinishConnect(Vector2 panelPosition, Vector2 local)
        {
            if (_connectView == null || _connectRow >= _connectView.State.transitions.Count)
                return;

            FsmState from = _connectView.State;
            FsmTransition transition = from.transitions[_connectRow];
            FsmStateView targetView = ViewAt(panelPosition);

            if (targetView != null)
            {
                FsmEditorUtility.SetTransitionTarget(_target, transition, targetView.State);
                Commit(true);
                return;
            }

            // Dropped on empty space: make a new state there and connect to it
            FsmEditorUtility.Record(_target, "Add Connected State");
            FsmState created = _target.Graph.AddState(FsmEditorUtility.UniqueStateName(_target.Graph, "State"), FsmEditorUtility.Snap(ToContent(local) - new Vector2(0f, 12f)));
            transition.targetState = created.Id;
            FsmEditorUtility.Changed(_target);
            Commit(true);
            Select(created);
            schedule.Execute(() => BeginRename(created)).ExecuteLater(30);
        }

        private void EndDrag()
        {
            if (_mode == DragMode.MoveStates && _dragRecorded)
                Commit(false);
            _mode = DragMode.None;
            _marquee.style.display = DisplayStyle.None;
            _edgeLayer.MarkDirtyRepaint();
        }

        private Rect MarqueeRect(Vector2 local) => Rect.MinMaxRect(
            Mathf.Min(_dragStartLocal.x, local.x), Mathf.Min(_dragStartLocal.y, local.y),
            Mathf.Max(_dragStartLocal.x, local.x), Mathf.Max(_dragStartLocal.y, local.y));

        private void UpdateMarquee(Vector2 local)
        {
            Rect r = MarqueeRect(local);
            _marquee.style.left = r.x;
            _marquee.style.top = r.y;
            _marquee.style.width = r.width;
            _marquee.style.height = r.height;
        }

        private void Commit(bool structural)
        {
            FsmEditorUtility.Changed(_target);
            if (structural)
                Rebuild();
            else
                RefreshNodes();
            GraphChanged?.Invoke();
        }

        // ---------- Inline prompt (rename, new event) ----------

        /// <summary>A small text box over the canvas. Enter accepts, Escape or clicking away cancels.</summary>
        public void Prompt(string title, string initial, Vector2 local, Action<string> accepted)
        {
            ClosePrompt();

            _prompt = new VisualElement();
            _prompt.style.position = Position.Absolute;
            _prompt.style.left = Mathf.Clamp(local.x, 4f, Mathf.Max(4f, layout.width - 230f));
            _prompt.style.top = Mathf.Clamp(local.y, 4f, Mathf.Max(4f, layout.height - 60f));
            _prompt.style.width = 220;
            _prompt.style.paddingLeft = _prompt.style.paddingRight = 6;
            _prompt.style.paddingTop = _prompt.style.paddingBottom = 5;
            _prompt.style.backgroundColor = new Color(0.12f, 0.12f, 0.12f, 0.98f);
            FsmStateView.SetRadius(_prompt, 5f);
            FsmStateView.SetBorder(_prompt, 1f, FsmStateView.SelectedColor);

            var label = new Label(title);
            label.style.fontSize = 10;
            label.style.color = new Color(1f, 1f, 1f, 0.7f);
            _prompt.Add(label);

            var field = new TextField { value = initial ?? "" };
            _prompt.Add(field);
            Add(_prompt);

            bool done = false;
            void Accept()
            {
                if (done)
                    return;
                done = true;
                string value = field.value;
                ClosePrompt();
                accepted?.Invoke(value);
            }

            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    Accept();
                    e.StopPropagation();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    done = true;
                    ClosePrompt();
                    e.StopPropagation();
                }
            }, TrickleDown.TrickleDown);

            field.schedule.Execute(() =>
            {
                field.Focus();
                field.SelectAll();
            }).ExecuteLater(10);
        }

        private void ClosePrompt()
        {
            if (_prompt == null)
                return;
            _prompt.RemoveFromHierarchy();
            _prompt = null;
            Focus();
        }

        public void BeginRename(FsmState state)
        {
            if (state == null || !_views.TryGetValue(state, out FsmStateView view))
                return;

            Rect header = LocalBounds(view.Header);
            Prompt("Rename state", state.name, new Vector2(header.x, header.y), value =>
            {
                FsmEditorUtility.Rename(_target, state, value);
                Commit(false);
            });
        }

        /// <summary>Asks for a new event name, then calls back with it (already declared on the graph).</summary>
        private void PromptNewEvent(Vector2 local, Action<string> withEvent)
        {
            Prompt("New event name (e.g. OPEN, ALARM)", "", local, value =>
            {
                value = (value ?? "").Trim();
                if (value.Length == 0)
                    return;
                withEvent(value);
            });
        }

        // ---------- Menus ----------

        private void ShowCanvasMenu(Vector2 content, Vector2 local)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Add State"), false, () =>
            {
                FsmState state = FsmEditorUtility.AddState(_target, content);
                Commit(true);
                Select(state);
                schedule.Execute(() => BeginRename(state)).ExecuteLater(30);
            });

            if (_clipboard != null && _clipboard.Count > 0)
                menu.AddItem(new GUIContent("Paste"), false, () => Paste(content));
            else
                menu.AddDisabledItem(new GUIContent("Paste"));

            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Frame All  (A)"), false, FrameAll);
            menu.ShowAsContext();
        }

        private void ShowStateMenu(FsmState state, Vector2 local)
        {
            var menu = new GenericMenu();
            FsmGraph graph = _target.Graph;

            foreach (string e in FsmEditorUtility.AllEvents(graph))
            {
                string eventName = e;
                bool exists = state.FindTransition(eventName) != null;
                if (exists)
                    menu.AddDisabledItem(new GUIContent("Add Transition/" + MenuSafe(eventName)));
                else
                    menu.AddItem(new GUIContent("Add Transition/" + MenuSafe(eventName)), false, () =>
                    {
                        FsmEditorUtility.AddTransition(_target, state, eventName);
                        Commit(true);
                    });
            }

            menu.AddSeparator("Add Transition/");
            menu.AddItem(new GUIContent("Add Transition/New Event..."), false, () => PromptNewEvent(local, name =>
            {
                FsmEditorUtility.AddTransition(_target, state, name);
                Commit(true);
            }));

            foreach (string e in FsmEditorUtility.AllEvents(graph, false))
            {
                if (e == FsmEvents.Finished)
                    continue;
                string eventName = e;
                bool exists = graph.globalTransitions.Exists(t => t != null && t.eventName == eventName && t.targetState == state.Id);
                if (exists)
                    menu.AddDisabledItem(new GUIContent("Add Global Transition (from any state)/" + MenuSafe(eventName)));
                else
                    menu.AddItem(new GUIContent("Add Global Transition (from any state)/" + MenuSafe(eventName)), false, () =>
                    {
                        FsmEditorUtility.AddGlobalTransition(_target, eventName, state);
                        Commit(true);
                    });
            }

            menu.AddItem(new GUIContent("Add Global Transition (from any state)/New Event..."), false, () => PromptNewEvent(local, name =>
            {
                FsmEditorUtility.AddGlobalTransition(_target, name, state);
                Commit(true);
            }));

            foreach (FsmTransition global in graph.globalTransitions)
            {
                if (global == null || global.targetState != state.Id)
                    continue;
                FsmTransition captured = global;
                menu.AddItem(new GUIContent("Remove Global Transition/" + MenuSafe(global.eventName)), false, () =>
                {
                    FsmEditorUtility.Record(_target, "Remove Global Transition");
                    graph.globalTransitions.Remove(captured);
                    Commit(true);
                });
            }

            menu.AddSeparator("");
            if (graph.startState == state.Id)
                menu.AddDisabledItem(new GUIContent("Set as Start State"), true);
            else
                menu.AddItem(new GUIContent("Set as Start State"), false, () =>
                {
                    FsmEditorUtility.SetStart(_target, state);
                    Commit(false);
                });

            menu.AddItem(new GUIContent("Rename  (F2)"), false, () => BeginRename(state));

            // Hierarchy
            foreach (int actionIndex in FsmEditorUtility.SubMachineActions(state))
            {
                int captured = actionIndex;
                var run = (RunSubMachine)state.actions[actionIndex];
                menu.AddItem(new GUIContent("Open Sub Machine/" + MenuSafe(run.machineName) + $"  (#{actionIndex + 1})"), false, () => OpenSubMachine?.Invoke(state, captured));
            }

            menu.AddItem(new GUIContent("Add Sub Machine"), false, () =>
            {
                FsmEditorUtility.Record(_target, "Add Sub Machine");
                var run = new RunSubMachine { machineName = FsmEditorUtility.UniqueSubName(state) };
                FsmState first = run.subMachine.AddState("Start", Vector2.zero);
                first.colorIndex = 2;
                state.actions.Add(run);
                Commit(true);
                OpenSubMachine?.Invoke(state, state.actions.Count - 1);
            });

            menu.AddItem(new GUIContent("Breakpoint (pause when entered)"), state.breakpoint, () =>
            {
                FsmEditorUtility.Record(_target, "Toggle Breakpoint");
                state.breakpoint = !state.breakpoint;
                Commit(false);
            });

            for (int c = 0; c < FsmEditorUtility.StateColorNames.Length; c++)
            {
                int colorIndex = c;
                menu.AddItem(new GUIContent("Color/" + FsmEditorUtility.StateColorNames[c]), state.colorIndex == c, () =>
                {
                    FsmEditorUtility.Record(_target, "State Color");
                    foreach (FsmState s in SelectedStates)
                        s.colorIndex = colorIndex;
                    Commit(false);
                });
            }

            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Copy"), false, CopySelection);
            menu.AddItem(new GUIContent("Duplicate  (Ctrl+D)"), false, DuplicateSelection);
            menu.AddItem(new GUIContent("Delete  (Del)"), false, DeleteSelection);
            menu.ShowAsContext();
        }

        private void ShowRowMenu(FsmState state, int index)
        {
            if (index < 0 || index >= state.transitions.Count)
                return;

            FsmTransition transition = state.transitions[index];
            var menu = new GenericMenu();

            foreach (string e in FsmEditorUtility.AllEvents(_target.Graph))
            {
                string eventName = e;
                menu.AddItem(new GUIContent("Event/" + MenuSafe(eventName)), transition.eventName == eventName, () =>
                {
                    FsmEditorUtility.SetTransitionEvent(_target, transition, eventName);
                    Commit(false);
                });
            }

            menu.AddSeparator("Event/");
            Vector2 at = _mouseLocal;
            menu.AddItem(new GUIContent("Event/New Event..."), false, () => PromptNewEvent(at, name =>
            {
                FsmEditorUtility.SetTransitionEvent(_target, transition, name);
                Commit(false);
            }));

            foreach (FsmState other in _target.Graph.states)
            {
                if (other == null)
                    continue;
                FsmState captured = other;
                menu.AddItem(new GUIContent("Go To/" + MenuSafe(other.name)), transition.targetState == other.Id, () =>
                {
                    FsmEditorUtility.SetTransitionTarget(_target, transition, captured);
                    Commit(false);
                });
            }

            menu.AddSeparator("");
            if (index > 0)
                menu.AddItem(new GUIContent("Move Up"), false, () => { FsmEditorUtility.MoveTransition(_target, state, index, -1); Commit(true); });
            else
                menu.AddDisabledItem(new GUIContent("Move Up"));
            if (index < state.transitions.Count - 1)
                menu.AddItem(new GUIContent("Move Down"), false, () => { FsmEditorUtility.MoveTransition(_target, state, index, 1); Commit(true); });
            else
                menu.AddDisabledItem(new GUIContent("Move Down"));

            menu.AddItem(new GUIContent("Disconnect"), false, () =>
            {
                FsmEditorUtility.SetTransitionTarget(_target, transition, null);
                Commit(false);
            });
            menu.AddItem(new GUIContent("Delete Transition"), false, () =>
            {
                FsmEditorUtility.RemoveTransition(_target, state, index);
                _selectedEdgeState = null;
                Commit(true);
            });
            menu.ShowAsContext();
        }

        /// <summary>GenericMenu treats "/" as a submenu separator.</summary>
        private static string MenuSafe(string text) => (text ?? "").Replace('/', '∕');

        // ---------- Layout ----------

        public void AutoLayout()
        {
            if (_target == null || !_target.IsValid)
                return;
            FsmEditorUtility.AutoLayout(_target);
            Commit(true);
            schedule.Execute(FrameAll).ExecuteLater(50);
        }

        // ---------- Copy / paste / delete ----------

        public void CopySelection()
        {
            List<FsmState> selected = SelectedStates;
            if (selected.Count > 0)
                _clipboard = FsmEditorUtility.CloneStates(selected);
        }

        public void Paste(Vector2 contentPosition)
        {
            if (_clipboard == null || _clipboard.Count == 0 || _target == null)
                return;

            List<FsmState> copies = FsmEditorUtility.CloneStates(_clipboard);
            Vector2 min = copies[0].position;
            foreach (FsmState s in copies)
                min = Vector2.Min(min, s.position);

            FsmEditorUtility.Record(_target, "Paste States");
            _selected.Clear();
            foreach (FsmState s in copies)
            {
                s.name = FsmEditorUtility.UniqueStateName(_target.Graph, s.name);
                s.position = FsmEditorUtility.Snap(contentPosition + (s.position - min));
                _target.Graph.states.Add(s);
                _selected.Add(s.Id);
            }

            if (string.IsNullOrEmpty(_target.Graph.startState) && copies.Count > 0)
                _target.Graph.startState = copies[0].Id;

            Commit(true);
            UpdateSelection();
        }

        public void DuplicateSelection()
        {
            List<FsmState> selected = SelectedStates;
            if (selected.Count == 0)
                return;

            Vector2 min = selected[0].position;
            foreach (FsmState s in selected)
                min = Vector2.Min(min, s.position);

            _clipboard = FsmEditorUtility.CloneStates(selected);
            Paste(min + new Vector2(30f, 30f));
        }

        public void DeleteSelection()
        {
            if (_target == null)
                return;

            if (_selectedEdgeState != null)
            {
                FsmState state = _target.Graph.FindState(_selectedEdgeState);
                if (state != null)
                    FsmEditorUtility.RemoveTransition(_target, state, _selectedEdgeIndex);
                _selectedEdgeState = null;
                Commit(true);
                return;
            }

            if (_selected.Count == 0)
                return;

            FsmEditorUtility.DeleteStates(_target, new List<string>(_selected));
            _selected.Clear();
            Commit(true);
            SelectionChanged?.Invoke();
        }

        // ---------- Keyboard ----------

        private static readonly HashSet<string> Commands = new HashSet<string>
        {
            "Copy", "Paste", "Duplicate", "Delete", "SoftDelete", "FrameSelected", "FrameSelectedWithLock", "SelectAll"
        };

        private void OnValidateCommand(ValidateCommandEvent evt)
        {
            if (_target != null && _prompt == null && Commands.Contains(evt.commandName))
            {
                evt.StopPropagation();
                evt.imguiEvent?.Use();
            }
        }

        private void OnExecuteCommand(ExecuteCommandEvent evt)
        {
            if (_target == null || _prompt != null)
                return;

            switch (evt.commandName)
            {
                case "Copy": CopySelection(); break;
                case "Paste": Paste(ToContent(_mouseLocal)); break;
                case "Duplicate": DuplicateSelection(); break;
                case "Delete":
                case "SoftDelete": DeleteSelection(); break;
                case "FrameSelected":
                case "FrameSelectedWithLock": FrameSelection(); break;
                case "SelectAll":
                    foreach (FsmState s in _target.Graph.states)
                        if (s != null)
                            _selected.Add(s.Id);
                    UpdateSelection();
                    break;
                default: return;
            }

            evt.StopPropagation();
        }

        private void OnKeyDown(KeyDownEvent evt)
        {
            if (_target == null || _prompt != null)
                return;

            switch (evt.keyCode)
            {
                case KeyCode.F:
                    FrameSelection();
                    break;
                case KeyCode.A when !evt.actionKey:
                    FrameAll();
                    break;
                case KeyCode.Delete:
                case KeyCode.Backspace:
                    DeleteSelection();
                    break;
                case KeyCode.L when evt.actionKey:
                    AutoLayout();
                    break;
                case KeyCode.F2:
                    List<FsmState> selected = SelectedStates;
                    if (selected.Count == 1)
                        BeginRename(selected[0]);
                    break;
                default:
                    return;
            }

            evt.StopPropagation();
        }
    }
}
