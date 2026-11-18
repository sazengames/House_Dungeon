// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>
    /// The pan/zoom node canvas. Draws the grid, edges, groups and nodes, and handles every mouse and
    /// keyboard edit. All structural changes go through <see cref="GraphOps"/> (with Undo).
    /// </summary>
    public class GraphCanvas : VisualElement
    {
        private enum DragMode { None, Pan, Marquee, MoveNodes, ConnectFromOutput, ConnectFromInput, MoveGroup, ResizeGroup }

        private const float MinZoom = 0.2f;
        private const float MaxZoom = 2f;

        private class Layer : VisualElement
        {
            public Layer(bool stretch)
            {
                style.position = Position.Absolute;
                pickingMode = PickingMode.Ignore;
                if (stretch)
                {
                    style.left = 0;
                    style.top = 0;
                    style.right = 0;
                    style.bottom = 0;
                }
                else
                {
                    style.left = 0;
                    style.top = 0;
                    style.transformOrigin = new TransformOrigin(0, 0, 0);
                }
            }
        }

        // ---------- State ----------

        private BehaviorTreeAsset _asset;
        private readonly Dictionary<Task, TaskNodeView> _views = new Dictionary<Task, TaskNodeView>();
        private readonly List<GroupView> _groupViews = new List<GroupView>();
        private readonly HashSet<string> _selectedIds = new HashSet<string>();
        private readonly List<Task> _allTasks = new List<Task>();
        private readonly HashSet<Task> _connected = new HashSet<Task>();

        private GroupView _selectedGroup;
        private string _selectedEdgeParent;
        private string _selectedEdgeChild;

        private Vector2 _pan;
        private float _zoom = 1f;

        private readonly Layer _groupLayer;
        private readonly Layer _edgeLayer;
        private readonly Layer _nodeLayer;
        private readonly VisualElement _marquee;
        private readonly Label _hint;

        private DragMode _mode;
        private Vector2 _dragStartLocal;
        private Vector2 _lastLocal;
        private Vector2 _mouseLocal;
        private bool _dragRecorded;
        private bool _dragMoved;
        private TaskNodeView _dragNode;
        private GroupView _dragGroup;
        private Rect _dragGroupStartRect;
        private readonly List<(Task task, Vector2 start)> _moving = new List<(Task, Vector2)>();

        private Func<Task, TaskStatus?> _liveLookup;
        private Func<Task, bool> _freshLookup;
        private readonly MinimapView _minimap;

        // ---------- Events ----------

        /// <summary>The selection changed (the side panel shows the selected task).</summary>
        public event Action SelectionChanged;

        /// <summary>The tree was edited from the canvas.</summary>
        public event Action GraphChanged;

        /// <summary>A node was double-clicked (used to open referenced trees).</summary>
        public event Action<Task> NodeDoubleClicked;

        // ---------- Setup ----------

        public GraphCanvas()
        {
            focusable = true;
            style.flexGrow = 1;
            style.overflow = Overflow.Hidden;
            style.backgroundColor = new Color(0.16f, 0.16f, 0.16f);

            generateVisualContent += DrawGrid;

            _groupLayer = new Layer(false);
            _edgeLayer = new Layer(true);
            _nodeLayer = new Layer(false);
            _edgeLayer.generateVisualContent += DrawEdges;
            Add(_groupLayer);
            Add(_edgeLayer);
            Add(_nodeLayer);

            _marquee = new VisualElement { pickingMode = PickingMode.Ignore };
            _marquee.style.position = Position.Absolute;
            _marquee.style.display = DisplayStyle.None;
            _marquee.style.backgroundColor = new Color(0.4f, 0.7f, 1f, 0.1f);
            PortElement.SetBorder(_marquee, 1f, new Color(0.4f, 0.7f, 1f, 0.8f));
            Add(_marquee);

            _hint = new Label { pickingMode = PickingMode.Ignore };
            _hint.style.position = Position.Absolute;
            _hint.style.left = 8;
            _hint.style.bottom = 6;
            _hint.style.fontSize = 10;
            _hint.style.color = new Color(1f, 1f, 1f, 0.35f);
            _hint.text = "Right-click or Space: add task  •  Drag from a bottom port to connect  •  Middle-drag / Alt-drag: pan  •  Wheel: zoom  •  F: frame  •  Ctrl+G: group  •  Ctrl+L: auto layout";
            Add(_hint);

            _minimap = new MinimapView(this);
            Add(_minimap);

            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<KeyDownEvent>(OnKeyDown);
            RegisterCallback<ValidateCommandEvent>(OnValidateCommand);
            RegisterCallback<ExecuteCommandEvent>(OnExecuteCommand);
            RegisterCallback<GeometryChangedEvent>(_ => RepaintOverlays());
        }

        public BehaviorTreeAsset Asset => _asset;

        public float Zoom => _zoom;

        public void SetAsset(BehaviorTreeAsset asset)
        {
            _asset = asset;
            _selectedIds.Clear();
            _selectedGroup = null;
            _selectedEdgeParent = _selectedEdgeChild = null;

            if (asset != null)
            {
                _zoom = Mathf.Clamp(asset.ViewZoom, MinZoom, MaxZoom);
                _pan = asset.ViewPosition;
            }

            Rebuild();

            // A tree that was never viewed: frame it once the nodes have a size
            if (asset != null && asset.ViewPosition == Vector2.zero)
                schedule.Execute(() => FrameAll()).ExecuteLater(50);

            SelectionChanged?.Invoke();
        }

        // ---------- Building ----------

        /// <summary>Recreates every node and group view from the asset (after structural edits and Undo).</summary>
        public void Rebuild()
        {
            _groupLayer.Clear();
            _nodeLayer.Clear();
            _views.Clear();
            _groupViews.Clear();

            if (_asset == null)
            {
                RepaintOverlays();
                return;
            }

            foreach (TaskGroup group in _asset.Groups)
            {
                if (group == null)
                    continue;

                var view = new GroupView(group);
                view.Renamed = OnGroupRenamed;
                _groupViews.Add(view);
                _groupLayer.Add(view);
            }

            GraphOps.GetNodes(_asset, _allTasks);
            foreach (Task task in _allTasks)
            {
                if (GraphOps.IsHiddenByCollapse(_asset, task))
                    continue;

                var view = new TaskNodeView(task);
                view.CollapseClicked = OnCollapseClicked;
                view.RegisterCallback<GeometryChangedEvent>(_ => RepaintOverlays());
                _views[task] = view;
                _nodeLayer.Add(view);
            }

            // Drop selection entries that no longer exist
            var existing = new HashSet<string>();
            foreach (Task task in _allTasks)
                existing.Add(task.Id);
            _selectedIds.RemoveWhere(id => !existing.Contains(id));
            if (_selectedGroup != null)
                _selectedGroup = _groupViews.Find(g => g.Group == _selectedGroup.Group);

            RefreshNodes();
            ApplyTransform();
        }

        /// <summary>Re-reads text, badges and validation for every node without recreating them.</summary>
        public void RefreshNodes()
        {
            if (_asset == null)
                return;

            _connected.Clear();
            CollectConnected(_asset.Entry);

            foreach (KeyValuePair<Task, TaskNodeView> pair in _views)
            {
                Task task = pair.Key;
                ParentTask parent = GraphOps.FindParent(_asset, task);
                int order = parent != null && parent.Children.Count > 1 ? parent.Children.IndexOf(task) + 1 : -1;

                // Children of a Weighted Random Selector show their odds instead of a run order
                string badge = null;
                if (parent is WeightedRandomSelector weighted)
                {
                    SharedFloat setting = weighted.GetWeightSetting(task);
                    string weight = setting != null && setting.IsShared ? setting.Name : weighted.GetWeight(task).ToString("0.##");
                    badge = task.Disabled ? "off" : $"{weight} · {weighted.GetChance(task) * 100f:0}%";
                }

                pair.Value.Refresh(GraphOps.Validate(_asset, task), order, _connected.Contains(task), badge);
                pair.Value.Selected = _selectedIds.Contains(task.Id);
                pair.Value.LiveStatus = _liveLookup?.Invoke(task);
                pair.Value.LiveFresh = _freshLookup != null && _freshLookup(task);
            }

            foreach (GroupView group in _groupViews)
            {
                group.Refresh();
                PortElement.SetBorder(group, group == _selectedGroup ? 2f : 1f,
                    group == _selectedGroup ? TaskNodeView.SelectedColor : new Color(group.Group.color.r, group.Group.color.g, group.Group.color.b, 0.6f));
            }

            RepaintOverlays();
        }

        private void CollectConnected(Task task)
        {
            if (task == null || !_connected.Add(task))
                return;

            if (task is ParentTask parent)
            {
                foreach (Task child in parent.Children)
                    CollectConnected(child);
            }
        }

        // ---------- Selection ----------

        public List<Task> SelectedTasks
        {
            get
            {
                var result = new List<Task>();
                foreach (Task task in _allTasks)
                {
                    if (_selectedIds.Contains(task.Id))
                        result.Add(task);
                }

                return result;
            }
        }

        /// <summary>The single selected task, or null.</summary>
        public Task ActiveTask
        {
            get
            {
                if (_selectedIds.Count != 1)
                    return null;

                foreach (Task task in _allTasks)
                {
                    if (_selectedIds.Contains(task.Id))
                        return task;
                }

                return null;
            }
        }

        public void Select(IEnumerable<Task> tasks, bool additive = false)
        {
            if (!additive)
            {
                _selectedIds.Clear();
                _selectedGroup = null;
                _selectedEdgeParent = _selectedEdgeChild = null;
            }

            foreach (Task task in tasks)
            {
                if (task != null)
                    _selectedIds.Add(task.Id);
            }

            UpdateSelectionVisuals();
        }

        public void ClearSelection()
        {
            _selectedIds.Clear();
            _selectedGroup = null;
            _selectedEdgeParent = _selectedEdgeChild = null;
            UpdateSelectionVisuals();
        }

        private void UpdateSelectionVisuals()
        {
            foreach (KeyValuePair<Task, TaskNodeView> pair in _views)
                pair.Value.Selected = _selectedIds.Contains(pair.Key.Id);

            foreach (GroupView group in _groupViews)
            {
                PortElement.SetBorder(group, group == _selectedGroup ? 2f : 1f,
                    group == _selectedGroup ? TaskNodeView.SelectedColor : new Color(group.Group.color.r, group.Group.color.g, group.Group.color.b, 0.6f));
            }

            RepaintOverlays();
            SelectionChanged?.Invoke();
        }

        // ---------- View transform ----------

        private Vector2 ToContent(Vector2 local) => (local - _pan) / _zoom;
        private Vector2 ToLocal(Vector2 content) => content * _zoom + _pan;

        private void ApplyTransform()
        {
            var translate = new Translate(_pan.x, _pan.y);
            var scale = new Scale(new Vector3(_zoom, _zoom, 1f));
            _groupLayer.style.translate = translate;
            _groupLayer.style.scale = scale;
            _nodeLayer.style.translate = translate;
            _nodeLayer.style.scale = scale;

            if (_asset != null)
            {
                _asset.ViewPosition = _pan;
                _asset.ViewZoom = _zoom;
            }

            MarkDirtyRepaint();
            RepaintOverlays();
        }

        /// <summary>Fits every node in view.</summary>
        public void FrameAll() => Frame(_views.Values);

        /// <summary>Fits the selected nodes in view (or every node if nothing is selected).</summary>
        public void FrameSelection()
        {
            var selected = new List<TaskNodeView>();
            foreach (KeyValuePair<Task, TaskNodeView> pair in _views)
            {
                if (_selectedIds.Contains(pair.Key.Id))
                    selected.Add(pair.Value);
            }

            if (selected.Count == 0)
                FrameAll();
            else
                Frame(selected);
        }

        private void Frame(IEnumerable<TaskNodeView> nodes)
        {
            bool any = false;
            Rect bounds = default;
            foreach (TaskNodeView node in nodes)
            {
                Rect rect = node.Rect;
                bounds = any ? Union(bounds, rect) : rect;
                any = true;
            }

            if (!any || layout.width < 1f || float.IsNaN(layout.width))
                return;

            const float padding = 60f;
            float zoomX = (layout.width - padding * 2f) / Mathf.Max(1f, bounds.width);
            float zoomY = (layout.height - padding * 2f) / Mathf.Max(1f, bounds.height);
            _zoom = Mathf.Clamp(Mathf.Min(zoomX, zoomY), MinZoom, 1f);
            _pan = new Vector2(layout.width * 0.5f, layout.height * 0.5f) - bounds.center * _zoom;
            ApplyTransform();
        }

        private static Rect Union(Rect a, Rect b) =>
            Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

        private void OnWheel(WheelEvent evt)
        {
            Vector2 mouse = evt.localMousePosition;
            Vector2 content = ToContent(mouse);
            float factor = 1f - evt.delta.y * 0.04f;
            _zoom = Mathf.Clamp(_zoom * factor, MinZoom, MaxZoom);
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

                float startX = Mathf.Repeat(_pan.x, step);
                for (float x = startX; x < rect.width; x += step)
                {
                    painter.MoveTo(new Vector2(x, 0f));
                    painter.LineTo(new Vector2(x, rect.height));
                }

                float startY = Mathf.Repeat(_pan.y, step);
                for (float y = startY; y < rect.height; y += step)
                {
                    painter.MoveTo(new Vector2(0f, y));
                    painter.LineTo(new Vector2(rect.width, y));
                }

                painter.Stroke();
            }

            Lines(20f, new Color(1f, 1f, 1f, 0.025f));
            Lines(100f, new Color(1f, 1f, 1f, 0.06f));
        }

        private void DrawEdges(MeshGenerationContext context)
        {
            if (_asset == null)
                return;

            Painter2D painter = context.painter2D;
            painter.lineCap = LineCap.Round;

            foreach (KeyValuePair<Task, TaskNodeView> pair in _views)
            {
                if (!(pair.Key is ParentTask parent) || parent.Collapsed)
                    continue;

                foreach (Task child in parent.Children)
                {
                    if (child == null || !_views.TryGetValue(child, out TaskNodeView childView))
                        continue;

                    Color color = new Color(0.62f, 0.62f, 0.62f, _connected.Contains(child) ? 1f : 0.5f);
                    float width = 3f;

                    TaskStatus? status = childView.LiveStatus;
                    if (status == TaskStatus.Running)
                    {
                        color = TaskNodeView.RunningColor;
                        width = 4f;
                    }

                    if (child.Disabled)
                        color.a *= 0.4f;

                    if (parent.Id == _selectedEdgeParent && child.Id == _selectedEdgeChild)
                    {
                        color = TaskNodeView.SelectedColor;
                        width = 5f;
                    }

                    DrawBezier(painter, ToLocal(pair.Value.OutputPoint), ToLocal(childView.InputPoint), color, width * _zoom);
                }
            }

            // The edge being dragged
            if (_mode == DragMode.ConnectFromOutput && _dragNode != null)
                DrawBezier(painter, ToLocal(_dragNode.OutputPoint), _mouseLocal, Color.white, 2.5f * _zoom);
            else if (_mode == DragMode.ConnectFromInput && _dragNode != null)
                DrawBezier(painter, _mouseLocal, ToLocal(_dragNode.InputPoint), Color.white, 2.5f * _zoom);
        }

        private void DrawBezier(Painter2D painter, Vector2 start, Vector2 end, Color color, float width)
        {
            GetBezier(start, end, out Vector2 c1, out Vector2 c2);
            painter.strokeColor = color;
            painter.lineWidth = Mathf.Max(1.5f, width);
            painter.BeginPath();
            painter.MoveTo(start);
            painter.BezierCurveTo(c1, c2, end);
            painter.Stroke();
        }

        private void GetBezier(Vector2 start, Vector2 end, out Vector2 c1, out Vector2 c2)
        {
            float bend = Mathf.Max(30f * _zoom, Mathf.Abs(end.y - start.y) * 0.5f);
            c1 = start + new Vector2(0f, bend);
            c2 = end - new Vector2(0f, bend);
        }

        private static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        /// <summary>Finds the edge under a canvas-local point.</summary>
        private bool HitEdge(Vector2 local, out ParentTask hitParent, out Task hitChild)
        {
            hitParent = null;
            hitChild = null;
            float best = 7f;

            foreach (KeyValuePair<Task, TaskNodeView> pair in _views)
            {
                if (!(pair.Key is ParentTask parent) || parent.Collapsed)
                    continue;

                foreach (Task child in parent.Children)
                {
                    if (child == null || !_views.TryGetValue(child, out TaskNodeView childView))
                        continue;

                    Vector2 a = ToLocal(pair.Value.OutputPoint);
                    Vector2 d = ToLocal(childView.InputPoint);
                    GetBezier(a, d, out Vector2 b, out Vector2 c);

                    Vector2 previous = a;
                    for (int i = 1; i <= 20; i++)
                    {
                        Vector2 point = Bezier(a, b, c, d, i / 20f);
                        float distance = DistanceToSegment(local, previous, point);
                        if (distance < best)
                        {
                            best = distance;
                            hitParent = parent;
                            hitChild = child;
                        }

                        previous = point;
                    }
                }
            }

            return hitChild != null;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }

        // ---------- Overlays (edges, minimap) ----------

        private void RepaintOverlays()
        {
            _edgeLayer.MarkDirtyRepaint();
            _minimap?.MarkDirtyRepaint();
        }

        /// <summary>Shows or hides the minimap.</summary>
        public bool MinimapVisible
        {
            get => _minimap.style.display != DisplayStyle.None;
            set => _minimap.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
        }

        internal IEnumerable<TaskNodeView> NodeViews => _views.Values;

        internal IEnumerable<GroupView> GroupViews => _groupViews;

        /// <summary>The part of content space currently visible.</summary>
        internal Rect VisibleContentRect
        {
            get
            {
                float w = float.IsNaN(layout.width) ? 0f : layout.width;
                float h = float.IsNaN(layout.height) ? 0f : layout.height;
                return new Rect(ToContent(Vector2.zero), new Vector2(w, h) / _zoom);
            }
        }

        /// <summary>Pans so a content-space point is in the middle of the view.</summary>
        internal void CenterOn(Vector2 content)
        {
            _pan = new Vector2(layout.width * 0.5f, layout.height * 0.5f) - content * _zoom;
            ApplyTransform();
        }

        /// <summary>Selects a task by ID and brings it into view (debugger: breakpoints, log clicks).</summary>
        public void FocusTask(string taskId)
        {
            Task task = _allTasks.Find(t => t.Id == taskId);
            if (task == null)
                return;

            // Expand collapsed ancestors so it can be seen
            bool expanded = false;
            for (ParentTask parent = GraphOps.FindParent(_asset, task); parent != null; parent = GraphOps.FindParent(_asset, parent))
            {
                if (parent.Collapsed)
                {
                    parent.Collapsed = false;
                    expanded = true;
                }
            }

            if (expanded)
                Rebuild();

            Select(new[] { task });
            if (_views.TryGetValue(task, out TaskNodeView view))
                CenterOn(view.Rect.center);
        }

        // ---------- Live status ----------

        /// <summary>Colors nodes by their status in a running tree. Pass null to clear.</summary>
        public void SetLiveStatus(Func<Task, TaskStatus?> lookup, Func<Task, bool> fresh = null)
        {
            _liveLookup = lookup;
            _freshLookup = lookup != null ? fresh : null;
            foreach (KeyValuePair<Task, TaskNodeView> pair in _views)
            {
                pair.Value.LiveStatus = lookup?.Invoke(pair.Key);
                pair.Value.LiveFresh = _freshLookup != null && _freshLookup(pair.Key);
            }
            RepaintOverlays();
        }

        // ---------- Pointer ----------

        private static T FindAncestor<T>(VisualElement element, VisualElement stop) where T : VisualElement
        {
            for (VisualElement current = element; current != null && current != stop; current = current.parent)
            {
                if (current is T match)
                    return match;
            }

            return null;
        }

        private static bool IsUnder(VisualElement element, VisualElement ancestor)
        {
            for (VisualElement current = element; current != null; current = current.parent)
            {
                if (current == ancestor)
                    return true;
            }

            return false;
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (_asset == null)
                return;

            Focus();
            var target = evt.target as VisualElement;
            Vector2 local = evt.localPosition;
            _mouseLocal = _lastLocal = _dragStartLocal = local;

            // Let buttons and text fields handle their own clicks
            if (FindAncestor<Button>(target, this) != null || FindAncestor<TextField>(target, this) != null)
                return;

            if (evt.button == 2 || (evt.button == 0 && evt.altKey))
            {
                BeginDrag(DragMode.Pan, evt.pointerId);
                evt.StopPropagation();
                return;
            }

            var port = FindAncestor<PortElement>(target, this);
            var node = FindAncestor<TaskNodeView>(target, this);
            var group = FindAncestor<GroupView>(target, this);

            if (evt.button == 1)
            {
                if (node != null && !_selectedIds.Contains(node.Task.Id))
                    Select(new[] { node.Task });
                ShowContextMenu(evt.position, local, node, group);
                evt.StopPropagation();
                return;
            }

            if (evt.button != 0)
                return;

            if (port != null)
            {
                _dragNode = port.Node;
                BeginDrag(port.IsOutput ? DragMode.ConnectFromOutput : DragMode.ConnectFromInput, evt.pointerId);
                evt.StopPropagation();
                return;
            }

            if (node != null)
            {
                if (evt.clickCount == 2)
                {
                    NodeDoubleClicked?.Invoke(node.Task);
                    evt.StopPropagation();
                    return;
                }

                bool toggle = evt.shiftKey || evt.actionKey;
                if (toggle)
                {
                    if (!_selectedIds.Remove(node.Task.Id))
                        _selectedIds.Add(node.Task.Id);
                    _selectedGroup = null;
                    _selectedEdgeParent = _selectedEdgeChild = null;
                    UpdateSelectionVisuals();
                }
                else if (!_selectedIds.Contains(node.Task.Id))
                {
                    Select(new[] { node.Task });
                }

                _dragNode = node;
                PrepareMove();
                BeginDrag(DragMode.MoveNodes, evt.pointerId);
                evt.StopPropagation();
                return;
            }

            if (group != null)
            {
                if (IsUnder(target, group.ResizeHandle))
                {
                    SelectGroup(group);
                    _dragGroup = group;
                    _dragGroupStartRect = group.Group.rect;
                    BeginDrag(DragMode.ResizeGroup, evt.pointerId);
                    evt.StopPropagation();
                    return;
                }

                if (IsUnder(target, group.Header))
                {
                    if (evt.clickCount == 2)
                    {
                        group.BeginRename();
                        evt.StopPropagation();
                        return;
                    }

                    SelectGroup(group);
                    _dragGroup = group;
                    _dragGroupStartRect = group.Group.rect;

                    // Nodes inside the group move with it
                    _moving.Clear();
                    foreach (KeyValuePair<Task, TaskNodeView> pair in _views)
                    {
                        if (group.Group.rect.Contains(pair.Value.Rect.center))
                            AddMoving(pair.Key);
                    }

                    BeginDrag(DragMode.MoveGroup, evt.pointerId);
                    evt.StopPropagation();
                    return;
                }
            }

            // Edge click
            if (HitEdge(local, out ParentTask edgeParent, out Task edgeChild))
            {
                _selectedIds.Clear();
                _selectedGroup = null;
                _selectedEdgeParent = edgeParent.Id;
                _selectedEdgeChild = edgeChild.Id;
                UpdateSelectionVisuals();
                evt.StopPropagation();
                return;
            }

            // Empty space: box select
            if (!evt.shiftKey && !evt.actionKey)
                ClearSelection();

            BeginDrag(DragMode.Marquee, evt.pointerId);
            evt.StopPropagation();
        }

        private void SelectGroup(GroupView group)
        {
            _selectedIds.Clear();
            _selectedEdgeParent = _selectedEdgeChild = null;
            _selectedGroup = group;
            UpdateSelectionVisuals();
        }

        private void PrepareMove()
        {
            _moving.Clear();
            foreach (Task task in SelectedTasks)
                AddMoving(task);
        }

        /// <summary>Adds a task to the moving set (with its hidden subtree when collapsed).</summary>
        private void AddMoving(Task task)
        {
            foreach (var entry in _moving)
            {
                if (entry.task == task)
                    return;
            }

            _moving.Add((task, task.Position));

            if (task is ParentTask parent && parent.Collapsed)
            {
                foreach (Task child in parent.Children)
                {
                    if (child != null)
                        AddMovingSubtree(child);
                }
            }
        }

        private void AddMovingSubtree(Task task)
        {
            AddMoving(task);
            if (task is ParentTask parent)
            {
                foreach (Task child in parent.Children)
                {
                    if (child != null)
                        AddMovingSubtree(child);
                }
            }
        }

        private void BeginDrag(DragMode mode, int pointerId)
        {
            _mode = mode;
            _dragRecorded = false;
            _dragMoved = false;
            this.CapturePointer(pointerId);
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            Vector2 local = evt.localPosition;
            _mouseLocal = local;

            if (_mode == DragMode.None)
            {
                _lastLocal = local;
                return;
            }

            Vector2 delta = local - _lastLocal;
            _lastLocal = local;
            Vector2 contentDelta = (local - _dragStartLocal) / _zoom;
            if ((local - _dragStartLocal).sqrMagnitude > 9f)
                _dragMoved = true;

            switch (_mode)
            {
                case DragMode.Pan:
                    _pan += delta;
                    ApplyTransform();
                    break;

                case DragMode.MoveNodes:
                    if (!_dragMoved)
                        break;
                    RecordOnce("Move Tasks");
                    MoveTo(contentDelta, evt.actionKey);
                    break;

                case DragMode.MoveGroup:
                    if (!_dragMoved)
                        break;
                    RecordOnce("Move Group");
                    Vector2 snapped = MoveTo(contentDelta, evt.actionKey);
                    Rect rect = _dragGroupStartRect;
                    rect.position += snapped;
                    _dragGroup.Group.rect = rect;
                    _dragGroup.Refresh();
                    break;

                case DragMode.ResizeGroup:
                    RecordOnce("Resize Group");
                    Rect resized = _dragGroupStartRect;
                    resized.width = Mathf.Max(140f, resized.width + contentDelta.x);
                    resized.height = Mathf.Max(80f, resized.height + contentDelta.y);
                    _dragGroup.Group.rect = resized;
                    _dragGroup.Refresh();
                    break;

                case DragMode.Marquee:
                    Rect box = Rect.MinMaxRect(Mathf.Min(_dragStartLocal.x, local.x), Mathf.Min(_dragStartLocal.y, local.y),
                        Mathf.Max(_dragStartLocal.x, local.x), Mathf.Max(_dragStartLocal.y, local.y));
                    _marquee.style.display = DisplayStyle.Flex;
                    _marquee.style.left = box.x;
                    _marquee.style.top = box.y;
                    _marquee.style.width = box.width;
                    _marquee.style.height = box.height;
                    break;

                case DragMode.ConnectFromOutput:
                case DragMode.ConnectFromInput:
                    RepaintOverlays();
                    break;
            }
        }

        /// <summary>Moves the moving set by a content delta (snapped to 10 when <paramref name="snap"/>). Returns the applied delta.</summary>
        private Vector2 MoveTo(Vector2 contentDelta, bool snap)
        {
            if (snap)
                contentDelta = new Vector2(Mathf.Round(contentDelta.x / 10f) * 10f, Mathf.Round(contentDelta.y / 10f) * 10f);

            foreach ((Task task, Vector2 start) in _moving)
            {
                task.Position = start + contentDelta;
                if (_views.TryGetValue(task, out TaskNodeView view))
                {
                    view.style.left = task.Position.x;
                    view.style.top = task.Position.y;
                }
            }

            RepaintOverlays();
            return contentDelta;
        }

        private void RecordOnce(string action)
        {
            if (_dragRecorded)
                return;

            GraphOps.Record(_asset, action);
            _dragRecorded = true;
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (_mode == DragMode.None)
                return;

            DragMode mode = _mode;
            Vector2 local = evt.localPosition;
            VisualElement picked = panel?.Pick(evt.position);
            Action pendingAdd = null;
            var dropNode = FindAncestor<TaskNodeView>(picked, this);

            switch (mode)
            {
                case DragMode.MoveNodes:
                    if (_dragMoved)
                    {
                        GraphOps.SortParentsOf(_asset, SelectedTasks);
                        CommitChange(false);
                    }
                    else if (!evt.shiftKey && !evt.actionKey && _dragNode != null && _selectedIds.Count > 1)
                    {
                        Select(new[] { _dragNode.Task });
                    }
                    break;

                case DragMode.MoveGroup:
                    if (_dragMoved)
                    {
                        var moved = new List<Task>();
                        foreach (var entry in _moving)
                            moved.Add(entry.task);
                        GraphOps.SortParentsOf(_asset, moved);
                        CommitChange(false);
                    }
                    break;

                case DragMode.ResizeGroup:
                    CommitChange(false);
                    break;

                case DragMode.Marquee:
                    if (_dragMoved)
                    {
                        Rect box = Rect.MinMaxRect(Mathf.Min(_dragStartLocal.x, local.x), Mathf.Min(_dragStartLocal.y, local.y),
                            Mathf.Max(_dragStartLocal.x, local.x), Mathf.Max(_dragStartLocal.y, local.y));
                        var hits = new List<Task>();
                        foreach (KeyValuePair<Task, TaskNodeView> pair in _views)
                        {
                            Rect rect = pair.Value.Rect;
                            Rect localRect = new Rect(ToLocal(rect.position), rect.size * _zoom);
                            if (box.Overlaps(localRect))
                                hits.Add(pair.Key);
                        }

                        Select(hits, true);
                    }
                    break;

                case DragMode.ConnectFromOutput:
                {
                    var parent = (ParentTask)_dragNode.Task;
                    if (dropNode != null && dropNode != _dragNode)
                    {
                        string problem = GraphOps.CanConnect(parent, dropNode.Task);
                        if (problem == null)
                        {
                            GraphOps.Connect(_asset, parent, dropNode.Task);
                            CommitChange(true);
                        }
                        else
                        {
                            ShowNotification(problem);
                        }
                    }
                    else if (dropNode == null && _dragMoved)
                    {
                        // Dropped on empty space: pick a task to create there, already connected
                        Vector2 content = ToContent(local) - new Vector2(GraphOps.NodeWidth * 0.5f, 0f);
                        Vector2 dropPanel = evt.position;
                        pendingAdd = () => OpenAddMenu(dropPanel, content, parent);
                    }
                    break;
                }

                case DragMode.ConnectFromInput:
                {
                    Task child = _dragNode.Task;
                    if (dropNode != null && dropNode != _dragNode)
                    {
                        if (dropNode.Task is ParentTask newParent && GraphOps.CanConnect(newParent, child) == null)
                        {
                            GraphOps.Connect(_asset, newParent, child);
                            CommitChange(true);
                        }
                        else
                        {
                            ShowNotification(GraphOps.CanConnect(dropNode.Task, child) ?? "Can't connect there.");
                        }
                    }
                    else if (dropNode == null && _dragMoved && GraphOps.FindParent(_asset, child) != null)
                    {
                        GraphOps.Disconnect(_asset, child);
                        CommitChange(true);
                    }
                    break;
                }
            }

            if (this.HasPointerCapture(evt.pointerId))
                this.ReleasePointer(evt.pointerId);
            EndDrag();
            evt.StopPropagation();

            // Opened after the drag ends so the popup gets the mouse
            pendingAdd?.Invoke();
        }

        private void EndDrag()
        {
            if (_mode == DragMode.None)
                return;

            _mode = DragMode.None;
            _dragNode = null;
            _dragGroup = null;
            _moving.Clear();
            _marquee.style.display = DisplayStyle.None;
            RepaintOverlays();
        }

        /// <summary>Marks the asset dirty and refreshes. <paramref name="structural"/> recreates the views.</summary>
        private void CommitChange(bool structural)
        {
            GraphOps.MarkDirty(_asset);
            if (structural)
                Rebuild();
            else
                RefreshNodes();
            GraphChanged?.Invoke();
        }

        private void ShowNotification(string message)
        {
            if (string.IsNullOrEmpty(message))
                return;

            EditorWindow window = EditorWindow.focusedWindow;
            if (window != null)
                window.ShowNotification(new GUIContent(message), 1.5f);
            else
                Debug.Log("[Behavior Tree] " + message);
        }

        // ---------- Adding ----------

        /// <summary>Opens the searchable task list; the picked task is created at <paramref name="contentPosition"/>.</summary>
        public void OpenAddMenu(Vector2 panelPosition, Vector2 contentPosition, ParentTask connectTo)
        {
            TaskSearchDropdown.Show(new Rect(panelPosition, Vector2.zero), type =>
            {
                Task task = GraphOps.CreateTask(_asset, type, contentPosition, connectTo);
                Rebuild();
                Select(new[] { task });
                GraphChanged?.Invoke();
            });
        }

        private Vector2 MouseContent => ToContent(_mouseLocal);

        private Vector2 MousePanel => this.LocalToWorld(_mouseLocal);

        // ---------- Context menu ----------

        private void ShowContextMenu(Vector2 panelPosition, Vector2 local, TaskNodeView node, GroupView group)
        {
            var menu = new GenericMenu();
            Vector2 content = ToContent(local);

            if (node != null)
            {
                List<Task> selection = SelectedTasks;
                Task task = node.Task;
                bool isEntry = task is EntryTask;

                if (task is ParentTask parentTask)
                {
                    menu.AddItem(new GUIContent("Add Child..."), false, () =>
                        OpenAddMenu(panelPosition, task.Position + new Vector2(0f, node.Size.y + 70f), parentTask));
                    menu.AddItem(new GUIContent(parentTask.Collapsed ? "Expand Children" : "Collapse Children"), false, () => OnCollapseClicked(node));
                    menu.AddSeparator("");
                }

                if (task is BehaviorTreeReference reference && reference.tree != null)
                {
                    menu.AddItem(new GUIContent("Open Referenced Tree"), false, () => NodeDoubleClicked?.Invoke(task));
                    menu.AddSeparator("");
                }

                if (!isEntry)
                {
                    menu.AddItem(new GUIContent("Copy  (Ctrl+C)"), false, CopySelection);
                    menu.AddItem(new GUIContent("Duplicate  (Ctrl+D)"), false, DuplicateSelection);
                    menu.AddItem(new GUIContent("Delete  (Del)"), false, DeleteSelection);

                    if (GraphOps.FindParent(_asset, task) != null)
                    {
                        menu.AddItem(new GUIContent("Disconnect From Parent"), false, () =>
                        {
                            GraphOps.Disconnect(_asset, task);
                            CommitChange(true);
                        });
                    }

                    menu.AddSeparator("");
                    menu.AddItem(new GUIContent("Disabled"), task.Disabled, () =>
                    {
                        GraphOps.Record(_asset, "Toggle Disabled");
                        bool value = !task.Disabled;
                        foreach (Task selected in selection)
                        {
                            if (!(selected is EntryTask))
                                selected.Disabled = value;
                        }
                        CommitChange(false);
                    });
                }

                menu.AddItem(new GUIContent("Breakpoint"), task.Breakpoint, () =>
                {
                    GraphOps.Record(_asset, "Toggle Breakpoint");
                    task.Breakpoint = !task.Breakpoint;
                    CommitChange(false);
                });

                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Group Selection  (Ctrl+G)"), false, GroupSelection);
            }
            else if (group != null)
            {
                SelectGroup(group);
                menu.AddItem(new GUIContent("Rename Group"), false, group.BeginRename);
                AddGroupColor(menu, group, "Color/Blue", new Color(0.3f, 0.5f, 0.8f, 0.18f));
                AddGroupColor(menu, group, "Color/Green", new Color(0.3f, 0.7f, 0.4f, 0.18f));
                AddGroupColor(menu, group, "Color/Red", new Color(0.8f, 0.3f, 0.3f, 0.18f));
                AddGroupColor(menu, group, "Color/Purple", new Color(0.6f, 0.4f, 0.8f, 0.18f));
                AddGroupColor(menu, group, "Color/Yellow", new Color(0.8f, 0.7f, 0.3f, 0.18f));
                AddGroupColor(menu, group, "Color/Gray", new Color(0.6f, 0.6f, 0.6f, 0.15f));
                menu.AddItem(new GUIContent("Delete Group (keeps the tasks)"), false, () => DeleteGroup(group));
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Add Task..."), false, () => OpenAddMenu(panelPosition, content, null));
            }
            else
            {
                menu.AddItem(new GUIContent("Add Task...  (Space)"), false, () => OpenAddMenu(panelPosition, content, null));

                if (TaskClipboard.HasContent)
                    menu.AddItem(new GUIContent("Paste  (Ctrl+V)"), false, () => Paste(content));
                else
                    menu.AddDisabledItem(new GUIContent("Paste  (Ctrl+V)"));

                menu.AddItem(new GUIContent("Create Group"), false, () => CreateGroup(new Rect(content, new Vector2(320f, 220f))));
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Auto Layout  (Ctrl+L)"), false, AutoLayout);
                menu.AddItem(new GUIContent("Frame All  (A)"), false, FrameAll);
                menu.AddItem(new GUIContent("Select All  (Ctrl+A)"), false, () => Select(_allTasks));
            }

            menu.DropDown(new Rect(panelPosition, Vector2.zero));
        }

        private void AddGroupColor(GenericMenu menu, GroupView group, string label, Color color)
        {
            menu.AddItem(new GUIContent(label), false, () =>
            {
                GraphOps.Record(_asset, "Group Color");
                group.Group.color = color;
                CommitChange(false);
            });
        }

        // ---------- Commands ----------

        public void DeleteSelection()
        {
            if (_selectedEdgeChild != null)
            {
                Task child = _allTasks.Find(t => t.Id == _selectedEdgeChild);
                _selectedEdgeParent = _selectedEdgeChild = null;
                if (child != null)
                {
                    GraphOps.Disconnect(_asset, child);
                    CommitChange(true);
                }
                return;
            }

            if (_selectedGroup != null)
            {
                DeleteGroup(_selectedGroup);
                return;
            }

            List<Task> selection = SelectedTasks;
            selection.RemoveAll(t => t is EntryTask);
            if (selection.Count == 0)
                return;

            GraphOps.Delete(_asset, selection);
            _selectedIds.Clear();
            CommitChange(true);
            SelectionChanged?.Invoke();
        }

        public void CopySelection()
        {
            TaskClipboard.Copy(_asset, SelectedTasks);
        }

        public void Paste(Vector2 contentPosition)
        {
            List<Task> copies = TaskClipboard.PasteCopies();
            AddCopies(copies, contentPosition, "Paste Tasks");
        }

        public void DuplicateSelection()
        {
            List<Task> selection = SelectedTasks;
            if (selection.Count == 0)
                return;

            Rect bounds = BoundsOf(selection);
            List<Task> copies = TaskClipboard.Duplicate(_asset, selection);
            AddCopies(copies, bounds.position + new Vector2(40f, 40f), "Duplicate Tasks");
        }

        private void AddCopies(List<Task> copies, Vector2 topLeft, string action)
        {
            if (copies.Count == 0)
                return;

            var all = new List<Task>();
            foreach (Task root in copies)
                CollectSubtree(root, all);

            Rect bounds = BoundsOf(all);
            Vector2 offset = topLeft - bounds.position;

            GraphOps.Record(_asset, action);
            foreach (Task task in all)
                task.Position += offset;
            _asset.DetachedTasks.AddRange(copies);

            CommitChange(true);
            Select(all);
        }

        private static void CollectSubtree(Task task, List<Task> results)
        {
            if (task == null)
                return;

            results.Add(task);
            if (task is ParentTask parent)
            {
                foreach (Task child in parent.Children)
                    CollectSubtree(child, results);
            }
        }

        private Rect BoundsOf(List<Task> tasks)
        {
            Rect bounds = default;
            bool any = false;
            foreach (Task task in tasks)
            {
                Vector2 size = _views.TryGetValue(task, out TaskNodeView view) ? view.Size : new Vector2(GraphOps.NodeWidth, 70f);
                var rect = new Rect(task.Position, size);
                bounds = any ? Union(bounds, rect) : rect;
                any = true;
            }

            return bounds;
        }

        public void GroupSelection()
        {
            List<Task> selection = SelectedTasks;
            Rect rect = selection.Count > 0
                ? BoundsOf(selection)
                : new Rect(MouseContent, new Vector2(260f, 160f));

            rect.xMin -= 30f;
            rect.xMax += 30f;
            rect.yMin -= 50f;
            rect.yMax += 30f;
            CreateGroup(rect);
        }

        private void CreateGroup(Rect rect)
        {
            GraphOps.Record(_asset, "Create Group");
            var group = new TaskGroup { rect = rect, title = "Group" };
            _asset.Groups.Add(group);
            CommitChange(true);

            GroupView view = _groupViews.Find(g => g.Group == group);
            if (view != null)
            {
                SelectGroup(view);
                view.BeginRename();
            }
        }

        private void DeleteGroup(GroupView view)
        {
            GraphOps.Record(_asset, "Delete Group");
            _asset.Groups.Remove(view.Group);
            _selectedGroup = null;
            CommitChange(true);
        }

        private void OnGroupRenamed(GroupView view, string title)
        {
            GraphOps.Record(_asset, "Rename Group");
            view.Group.title = title;
            CommitChange(false);
        }

        private void OnCollapseClicked(TaskNodeView view)
        {
            GraphOps.Record(_asset, view.Task.Collapsed ? "Expand Task" : "Collapse Task");
            view.Task.Collapsed = !view.Task.Collapsed;
            CommitChange(true);
        }

        public void AutoLayout()
        {
            if (_asset == null)
                return;

            GraphOps.AutoLayout(_asset, task => _views.TryGetValue(task, out TaskNodeView view) ? view.Size.y : 70f);
            CommitChange(true);
            schedule.Execute(() => FrameAll()).ExecuteLater(30);
        }

        // ---------- Keyboard ----------

        private static readonly HashSet<string> Commands = new HashSet<string>
        {
            "Copy", "Paste", "Duplicate", "Delete", "SoftDelete", "SelectAll", "FrameSelected", "FrameSelectedWithLock", "Cut"
        };

        private void OnValidateCommand(ValidateCommandEvent evt)
        {
            if (_asset == null || !Commands.Contains(evt.commandName))
                return;

            evt.StopPropagation();
            evt.imguiEvent?.Use();
        }

        private void OnExecuteCommand(ExecuteCommandEvent evt)
        {
            if (_asset == null || !Commands.Contains(evt.commandName))
                return;

            switch (evt.commandName)
            {
                case "Copy": CopySelection(); break;
                case "Cut": CopySelection(); DeleteSelection(); break;
                case "Paste": Paste(MouseContent); break;
                case "Duplicate": DuplicateSelection(); break;
                case "Delete":
                case "SoftDelete": DeleteSelection(); break;
                case "SelectAll": Select(_allTasks); break;
                case "FrameSelected":
                case "FrameSelectedWithLock": FrameSelection(); break;
            }

            evt.StopPropagation();
            evt.imguiEvent?.Use();
        }

        private void OnKeyDown(KeyDownEvent evt)
        {
            if (_asset == null || FindAncestor<TextField>(evt.target as VisualElement, this) != null)
                return;

            bool used = true;
            switch (evt.keyCode)
            {
                case KeyCode.Space when !evt.actionKey:
                    OpenAddMenu(MousePanel, MouseContent - new Vector2(GraphOps.NodeWidth * 0.5f, 0f), null);
                    break;
                case KeyCode.G when evt.actionKey:
                    GroupSelection();
                    break;
                case KeyCode.L when evt.actionKey:
                    AutoLayout();
                    break;
                case KeyCode.F when !evt.actionKey:
                    FrameSelection();
                    break;
                case KeyCode.A when !evt.actionKey:
                    FrameAll();
                    break;
                case KeyCode.Escape:
                    if (_mode != DragMode.None)
                        EndDrag();
                    else
                        ClearSelection();
                    break;
                default:
                    used = false;
                    break;
            }

            if (used)
                evt.StopPropagation();
        }
    }
}
