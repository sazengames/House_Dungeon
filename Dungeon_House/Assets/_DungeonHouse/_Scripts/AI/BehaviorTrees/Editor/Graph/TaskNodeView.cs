// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using UnityEngine;
using UnityEngine.UIElements;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>A connection point on a node. Input sits on top, output on the bottom.</summary>
    public class PortElement : VisualElement
    {
        public readonly TaskNodeView Node;
        public readonly bool IsOutput;

        public PortElement(TaskNodeView node, bool isOutput)
        {
            Node = node;
            IsOutput = isOutput;

            style.position = Position.Absolute;
            style.width = 22;
            style.height = 12;
            style.left = new Length(50, LengthUnit.Percent);
            style.marginLeft = -11;
            if (isOutput)
                style.bottom = -7;
            else
                style.top = -7;

            style.backgroundColor = new Color(0.16f, 0.16f, 0.16f);
            SetBorder(this, 1f, new Color(0.55f, 0.55f, 0.55f));
            SetRadius(this, 6f);
            tooltip = isOutput ? "Drag to connect a child" : "Drag to pick a parent (drop on empty space to disconnect)";

            RegisterCallback<PointerEnterEvent>(_ => style.backgroundColor = new Color(0.35f, 0.55f, 0.85f));
            RegisterCallback<PointerLeaveEvent>(_ => style.backgroundColor = new Color(0.16f, 0.16f, 0.16f));
        }

        internal static void SetBorder(VisualElement element, float width, Color color)
        {
            element.style.borderTopWidth = width;
            element.style.borderBottomWidth = width;
            element.style.borderLeftWidth = width;
            element.style.borderRightWidth = width;
            element.style.borderTopColor = color;
            element.style.borderBottomColor = color;
            element.style.borderLeftColor = color;
            element.style.borderRightColor = color;
        }

        internal static void SetRadius(VisualElement element, float radius)
        {
            element.style.borderTopLeftRadius = radius;
            element.style.borderTopRightRadius = radius;
            element.style.borderBottomLeftRadius = radius;
            element.style.borderBottomRightRadius = radius;
        }
    }

    /// <summary>The graph box for one task: colored header, name, summary, comment, ports and badges.</summary>
    public class TaskNodeView : VisualElement
    {
        public static readonly Color EntryColor = new Color(0.30f, 0.30f, 0.30f);
        public static readonly Color CompositeColor = new Color(0.20f, 0.42f, 0.70f);
        public static readonly Color DecoratorColor = new Color(0.50f, 0.32f, 0.68f);
        public static readonly Color ConditionalColor = new Color(0.72f, 0.55f, 0.15f);
        public static readonly Color ActionColor = new Color(0.25f, 0.56f, 0.32f);

        public static readonly Color RunningColor = new Color(1.00f, 0.80f, 0.20f);
        public static readonly Color SuccessColor = new Color(0.35f, 0.85f, 0.40f);
        public static readonly Color FailureColor = new Color(0.95f, 0.30f, 0.28f);
        public static readonly Color SelectedColor = new Color(0.40f, 0.75f, 1.00f);

        public Task Task { get; private set; }
        public PortElement InputPort { get; }
        public PortElement OutputPort { get; }

        private readonly VisualElement _header;
        private readonly Label _kind;
        private readonly Label _title;
        private readonly Label _summary;
        private readonly Label _comment;
        private readonly Label _orderBadge;
        private readonly Label _warning;
        private readonly VisualElement _breakpoint;
        private readonly Button _collapse;

        private bool _selected;
        private TaskStatus? _liveStatus;
        private bool _liveFresh;

        /// <summary>Raised when the collapse button is clicked.</summary>
        public System.Action<TaskNodeView> CollapseClicked;

        public TaskNodeView(Task task)
        {
            Task = task;

            style.position = Position.Absolute;
            style.width = GraphOps.NodeWidth;
            style.backgroundColor = new Color(0.20f, 0.20f, 0.20f, 0.97f);
            PortElement.SetRadius(this, 6f);
            PortElement.SetBorder(this, 2f, new Color(0.08f, 0.08f, 0.08f));

            _header = new VisualElement();
            _header.style.flexDirection = FlexDirection.Row;
            _header.style.alignItems = Align.Center;
            _header.style.paddingLeft = 6;
            _header.style.paddingRight = 4;
            _header.style.height = 22;
            _header.style.borderTopLeftRadius = 4;
            _header.style.borderTopRightRadius = 4;
            _header.pickingMode = PickingMode.Ignore;
            Add(_header);

            _kind = new Label();
            _kind.style.fontSize = 9;
            _kind.style.unityFontStyleAndWeight = FontStyle.Bold;
            _kind.style.color = new Color(1f, 1f, 1f, 0.75f);
            _kind.style.flexGrow = 1;
            _kind.pickingMode = PickingMode.Ignore;
            _header.Add(_kind);

            _breakpoint = new VisualElement();
            _breakpoint.style.width = 9;
            _breakpoint.style.height = 9;
            _breakpoint.style.marginRight = 4;
            _breakpoint.style.backgroundColor = new Color(0.9f, 0.2f, 0.2f);
            PortElement.SetRadius(_breakpoint, 4.5f);
            _breakpoint.tooltip = "Breakpoint: pauses the editor when this task starts.";
            _header.Add(_breakpoint);

            _warning = new Label("!");
            _warning.style.unityFontStyleAndWeight = FontStyle.Bold;
            _warning.style.color = Color.black;
            _warning.style.backgroundColor = new Color(1f, 0.75f, 0.2f);
            _warning.style.width = 14;
            _warning.style.height = 14;
            _warning.style.unityTextAlign = TextAnchor.MiddleCenter;
            _warning.style.marginRight = 2;
            PortElement.SetRadius(_warning, 7f);
            _header.Add(_warning);

            _orderBadge = new Label();
            _orderBadge.style.fontSize = 10;
            _orderBadge.style.unityFontStyleAndWeight = FontStyle.Bold;
            _orderBadge.style.color = Color.white;
            _orderBadge.style.backgroundColor = new Color(0f, 0f, 0f, 0.35f);
            _orderBadge.style.paddingLeft = 4;
            _orderBadge.style.paddingRight = 4;
            PortElement.SetRadius(_orderBadge, 3f);
            _orderBadge.tooltip = "Run order under the parent (left runs first).";
            _orderBadge.pickingMode = PickingMode.Ignore;
            _header.Add(_orderBadge);

            var body = new VisualElement();
            body.style.paddingLeft = 8;
            body.style.paddingRight = 8;
            body.style.paddingTop = 4;
            body.style.paddingBottom = 10;
            body.pickingMode = PickingMode.Ignore;
            Add(body);

            _title = new Label();
            _title.style.fontSize = 13;
            _title.style.unityFontStyleAndWeight = FontStyle.Bold;
            _title.style.color = new Color(0.92f, 0.92f, 0.92f);
            _title.style.whiteSpace = WhiteSpace.Normal;
            _title.pickingMode = PickingMode.Ignore;
            body.Add(_title);

            _summary = new Label();
            _summary.style.fontSize = 11;
            _summary.style.color = new Color(0.72f, 0.72f, 0.72f);
            _summary.style.whiteSpace = WhiteSpace.Normal;
            _summary.pickingMode = PickingMode.Ignore;
            body.Add(_summary);

            _comment = new Label();
            _comment.style.fontSize = 10;
            _comment.style.unityFontStyleAndWeight = FontStyle.Italic;
            _comment.style.color = new Color(0.65f, 0.80f, 0.65f);
            _comment.style.whiteSpace = WhiteSpace.Normal;
            _comment.style.marginTop = 3;
            _comment.pickingMode = PickingMode.Ignore;
            body.Add(_comment);

            if (!(task is EntryTask))
            {
                InputPort = new PortElement(this, false);
                Add(InputPort);
            }

            if (task is ParentTask)
            {
                OutputPort = new PortElement(this, true);
                Add(OutputPort);

                _collapse = new Button(() => CollapseClicked?.Invoke(this));
                _collapse.style.position = Position.Absolute;
                _collapse.style.right = 2;
                _collapse.style.bottom = 1;
                _collapse.style.height = 14;
                _collapse.style.fontSize = 9;
                _collapse.style.paddingLeft = 3;
                _collapse.style.paddingRight = 3;
                _collapse.style.marginLeft = 0;
                _collapse.style.marginRight = 0;
                _collapse.tooltip = "Collapse / expand the children";
                Add(_collapse);
            }

            Refresh(null, -1, true);
        }

        public Vector2 Size => new Vector2(GraphOps.NodeWidth, float.IsNaN(layout.height) || layout.height < 1f ? 70f : layout.height);

        /// <summary>Top-center of the node in content space.</summary>
        public Vector2 InputPoint => Task.Position + new Vector2(GraphOps.NodeWidth * 0.5f, 0f);

        /// <summary>Bottom-center of the node in content space.</summary>
        public Vector2 OutputPoint => Task.Position + new Vector2(GraphOps.NodeWidth * 0.5f, Size.y);

        public Rect Rect => new Rect(Task.Position, Size);

        public bool Selected
        {
            get => _selected;
            set
            {
                _selected = value;
                UpdateBorder();
            }
        }

        public TaskStatus? LiveStatus
        {
            get => _liveStatus;
            set
            {
                if (_liveStatus == value)
                    return;
                _liveStatus = value;
                UpdateBorder();
            }
        }

        /// <summary>True right after the task started or finished: drawn with a thicker glowing border.</summary>
        public bool LiveFresh
        {
            get => _liveFresh;
            set
            {
                if (_liveFresh == value)
                    return;
                _liveFresh = value;
                UpdateBorder();
            }
        }

        public static Color KindColor(Task task)
        {
            if (task is EntryTask) return EntryColor;
            if (task is CompositeTask) return CompositeColor;
            if (task is DecoratorTask) return DecoratorColor;
            if (task is ConditionalTask) return ConditionalColor;
            return ActionColor;
        }

        public static string KindLabel(Task task)
        {
            if (task is EntryTask) return "ENTRY";
            if (task is CompositeTask) return "COMPOSITE";
            if (task is DecoratorTask) return "DECORATOR";
            if (task is ConditionalTask) return "CONDITION";
            return "ACTION";
        }

        /// <summary>Re-reads the task: text, badges, disabled look.</summary>
        /// <param name="problem">Validation message, or null.</param>
        /// <param name="order">1-based run order under the parent, or -1 to hide.</param>
        /// <param name="connected">False for tasks not reachable from the Entry (drawn faded).</param>
        public void Refresh(string problem, int order, bool connected, string badgeOverride = null)
        {
            style.left = Task.Position.x;
            style.top = Task.Position.y;

            Color kind = KindColor(Task);
            _header.style.backgroundColor = Task.Disabled ? new Color(0.35f, 0.35f, 0.35f) : kind;
            _kind.text = KindLabel(Task) + (Task.Disabled ? "  (DISABLED)" : "");

            _title.text = Task.DisplayName;
            _title.style.unityTextAlign = TextAnchor.UpperLeft;

            string summary = Task.GetSummary();
            _summary.text = summary;
            _summary.style.display = string.IsNullOrEmpty(summary) ? DisplayStyle.None : DisplayStyle.Flex;

            _comment.text = Task.Comment;
            _comment.style.display = string.IsNullOrEmpty(Task.Comment) ? DisplayStyle.None : DisplayStyle.Flex;

            string badge = badgeOverride ?? (order > 0 ? order.ToString() : "");
            _orderBadge.text = badge;
            _orderBadge.style.display = string.IsNullOrEmpty(badge) ? DisplayStyle.None : DisplayStyle.Flex;
            _orderBadge.tooltip = badgeOverride != null ? "Weight · chance of being picked first" : "Run order under the parent (left runs first).";

            _warning.tooltip = problem ?? "";
            _warning.style.display = problem != null ? DisplayStyle.Flex : DisplayStyle.None;

            _breakpoint.style.display = Task.Breakpoint ? DisplayStyle.Flex : DisplayStyle.None;

            if (_collapse != null)
            {
                int hidden = GraphOps.CountDescendants(Task);
                _collapse.text = Task.Collapsed ? $"+{hidden}" : "–";
                _collapse.style.display = ((ParentTask)Task).Children.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            style.opacity = Task.Disabled ? 0.5f : connected ? 1f : 0.65f;
            tooltip = connected ? TaskTypes.GetDescription(Task.GetType()) : "Not connected to the Entry, so it never runs.";
        }

        private void UpdateBorder()
        {
            Color color = new Color(0.08f, 0.08f, 0.08f);
            float width = 2f;

            if (_liveStatus.HasValue)
            {
                switch (_liveStatus.Value)
                {
                    case TaskStatus.Running: color = RunningColor; width = 3f; break;
                    case TaskStatus.Success: color = SuccessColor; break;
                    case TaskStatus.Failure: color = FailureColor; break;
                }

                // Older results fade so the most recent activity stands out
                if (_liveStatus.Value != TaskStatus.Running && !_liveFresh)
                    color = Color.Lerp(color, new Color(0.08f, 0.08f, 0.08f), 0.55f);

                if (_liveFresh)
                    width = 4f;
            }

            if (_selected)
            {
                color = SelectedColor;
                width = 3f;
            }

            PortElement.SetBorder(this, width, color);
        }
    }
}
