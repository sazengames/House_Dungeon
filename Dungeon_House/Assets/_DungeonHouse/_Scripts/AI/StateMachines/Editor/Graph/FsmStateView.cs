// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): the graph box for one state.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DemonIncursion.StateMachines.EditorTools
{
    /// <summary>
    /// One state on the canvas: a colored header with the name, a row per transition (event name with a
    /// port on the right to drag a link from), and tags above it for START and global transitions.
    /// </summary>
    public class FsmStateView : VisualElement
    {
        public const float Width = 170f;
        public static readonly Color SelectedColor = new Color(0.40f, 0.75f, 1.00f);
        public static readonly Color ActiveColor = new Color(0.35f, 0.90f, 0.40f);
        public static readonly Color MissingColor = new Color(1f, 0.6f, 0.25f);

        /// <summary>Marks a transition row (userData) so the canvas knows which one was clicked.</summary>
        public sealed class RowTag
        {
            public readonly FsmStateView View;
            public readonly int Index;
            public RowTag(FsmStateView view, int index) { View = view; Index = index; }
        }

        public FsmState State { get; private set; }

        private readonly VisualElement _box;
        private readonly VisualElement _header;
        private readonly Label _title;
        private readonly Label _info;
        private readonly VisualElement _breakpoint;
        private readonly VisualElement _progress;
        private readonly VisualElement _progressFill;
        private readonly VisualElement _rows;
        private readonly VisualElement _tags;
        private readonly List<VisualElement> _rowElements = new List<VisualElement>();

        private bool _selected;
        private bool _active;

        public FsmStateView(FsmState state)
        {
            State = state;
            style.position = Position.Absolute;
            style.width = Width;

            // Tags float above the box (START, global events)
            _tags = new VisualElement { pickingMode = PickingMode.Ignore };
            _tags.style.position = Position.Absolute;
            _tags.style.left = 0;
            _tags.style.bottom = new Length(100, LengthUnit.Percent);
            _tags.style.flexDirection = FlexDirection.Row;
            _tags.style.flexWrap = Wrap.Wrap;
            _tags.style.width = Width;
            _tags.style.paddingBottom = 3;
            Add(_tags);

            _box = new VisualElement();
            _box.style.backgroundColor = new Color(0.20f, 0.20f, 0.20f, 0.97f);
            SetRadius(_box, 5f);
            SetBorder(_box, 2f, new Color(0.08f, 0.08f, 0.08f));
            Add(_box);

            _header = new VisualElement { pickingMode = PickingMode.Ignore };
            _header.style.flexDirection = FlexDirection.Row;
            _header.style.alignItems = Align.Center;
            _header.style.height = 24;
            _header.style.paddingLeft = 7;
            _header.style.paddingRight = 5;
            _header.style.borderTopLeftRadius = 3;
            _header.style.borderTopRightRadius = 3;
            _box.Add(_header);

            _breakpoint = new VisualElement { pickingMode = PickingMode.Ignore };
            _breakpoint.style.width = 9;
            _breakpoint.style.height = 9;
            _breakpoint.style.marginRight = 5;
            _breakpoint.style.backgroundColor = new Color(0.9f, 0.2f, 0.2f);
            SetRadius(_breakpoint, 4.5f);
            SetBorder(_breakpoint, 1f, new Color(1f, 1f, 1f, 0.6f));
            _header.Add(_breakpoint);

            _title = new Label { pickingMode = PickingMode.Ignore };
            _title.style.flexGrow = 1;
            _title.style.unityFontStyleAndWeight = FontStyle.Bold;
            _title.style.color = Color.white;
            _title.style.overflow = Overflow.Hidden;
            _title.style.textOverflow = TextOverflow.Ellipsis;
            _header.Add(_title);

            _info = new Label { pickingMode = PickingMode.Ignore };
            _info.style.fontSize = 9;
            _info.style.color = new Color(1f, 1f, 1f, 0.6f);
            _header.Add(_info);

            _progress = new VisualElement { pickingMode = PickingMode.Ignore };
            _progress.style.height = 3;
            _progress.style.backgroundColor = new Color(0f, 0f, 0f, 0.35f);
            _progress.style.display = DisplayStyle.None;
            _progressFill = new VisualElement { pickingMode = PickingMode.Ignore };
            _progressFill.style.height = 3;
            _progressFill.style.backgroundColor = ActiveColor;
            _progress.Add(_progressFill);
            _box.Add(_progress);

            _rows = new VisualElement { pickingMode = PickingMode.Ignore };
            _rows.style.paddingTop = 2;
            _rows.style.paddingBottom = 3;
            _box.Add(_rows);
        }

        // ---------- Geometry (content space = the graph's own coordinates) ----------

        /// <summary>The box (without tags) in content space.</summary>
        public Rect Rect => new Rect(State.position, new Vector2(Width, float.IsNaN(_box.layout.height) ? 40f : _box.layout.height));

        public VisualElement Box => _box;
        public VisualElement Header => _header;
        public int RowCount => _rowElements.Count;
        public VisualElement GetRow(int index) => index >= 0 && index < _rowElements.Count ? _rowElements[index] : null;

        public bool Selected
        {
            get => _selected;
            set { _selected = value; UpdateBorder(); }
        }

        // ---------- Refresh ----------

        public void Refresh(FsmGraph graph, List<string> globalEvents, string problem)
        {
            style.left = State.position.x;
            style.top = State.position.y;

            _title.text = State.name;
            _header.style.backgroundColor = FsmEditorUtility.ColorOf(State);

            int actions = 0;
            foreach (FsmAction action in State.actions)
                if (action != null)
                    actions++;
            int subs = FsmEditorUtility.SubMachineActions(State).Count;
            _info.text = (subs > 0 ? (subs == 1 ? "▸ sub  " : $"▸ {subs} subs  ") : "") + (actions == 0 ? "" : actions == 1 ? "1 action" : $"{actions} actions");
            _breakpoint.style.display = State.breakpoint ? DisplayStyle.Flex : DisplayStyle.None;
            tooltip = string.IsNullOrEmpty(problem) ? (string.IsNullOrEmpty(State.comment) ? "" : State.comment) : problem;

            // Tags
            _tags.Clear();
            if (graph.startState == State.Id)
                _tags.Add(MakeTag("START", new Color(0.18f, 0.5f, 0.22f)));
            foreach (string e in globalEvents)
                _tags.Add(MakeTag(e + "  ↓", new Color(0.12f, 0.12f, 0.12f)));

            // Transition rows
            _rows.Clear();
            _rowElements.Clear();
            for (int i = 0; i < State.transitions.Count; i++)
            {
                FsmTransition t = State.transitions[i];
                bool connected = t != null && graph.FindState(t.targetState) != null;
                VisualElement row = MakeRow(t != null ? t.eventName : "(empty)", connected, i);
                _rows.Add(row);
                _rowElements.Add(row);
            }

            if (State.transitions.Count == 0)
            {
                var hint = new Label("no transitions") { pickingMode = PickingMode.Ignore };
                hint.style.fontSize = 9;
                hint.style.color = new Color(1f, 1f, 1f, 0.3f);
                hint.style.paddingLeft = 8;
                hint.style.height = 16;
                hint.style.unityTextAlign = TextAnchor.MiddleLeft;
                _rows.Add(hint);
            }

            _problem = problem;
            UpdateBorder();
        }

        private VisualElement MakeRow(string eventName, bool connected, int index)
        {
            var row = new VisualElement { userData = new RowTag(this, index) };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.height = 18;
            row.style.marginLeft = 4;
            row.style.marginRight = 4;
            row.style.marginTop = 1;
            row.style.paddingLeft = 5;
            row.style.backgroundColor = new Color(1f, 1f, 1f, 0.05f);
            SetRadius(row, 3f);
            row.tooltip = connected ? "Drag to another state to change where this event goes." : "Drag to a state to choose where this event goes.";

            var label = new Label(eventName) { pickingMode = PickingMode.Ignore };
            label.style.flexGrow = 1;
            label.style.fontSize = 11;
            label.style.color = connected ? new Color(0.88f, 0.88f, 0.88f) : MissingColor;
            row.Add(label);

            var port = new VisualElement { pickingMode = PickingMode.Ignore };
            port.style.width = 9;
            port.style.height = 9;
            port.style.marginRight = -9;
            port.style.backgroundColor = connected ? new Color(0.75f, 0.75f, 0.75f) : new Color(0.25f, 0.25f, 0.25f);
            SetBorder(port, 1f, new Color(0.08f, 0.08f, 0.08f));
            SetRadius(port, 4.5f);
            row.Add(port);

            row.RegisterCallback<PointerEnterEvent>(_ => row.style.backgroundColor = new Color(0.35f, 0.55f, 0.85f, 0.35f));
            row.RegisterCallback<PointerLeaveEvent>(_ => row.style.backgroundColor = new Color(1f, 1f, 1f, 0.05f));
            return row;
        }

        private static Label MakeTag(string text, Color color)
        {
            var tag = new Label(text) { pickingMode = PickingMode.Ignore };
            tag.style.fontSize = 9;
            tag.style.unityFontStyleAndWeight = FontStyle.Bold;
            tag.style.color = Color.white;
            tag.style.backgroundColor = color;
            tag.style.paddingLeft = 5;
            tag.style.paddingRight = 5;
            tag.style.paddingTop = 1;
            tag.style.paddingBottom = 1;
            tag.style.marginRight = 3;
            tag.style.marginTop = 2;
            SetRadius(tag, 3f);
            SetBorder(tag, 1f, new Color(1f, 1f, 1f, 0.25f));
            return tag;
        }

        // ---------- Live ----------

        public void SetLive(bool active, float progress)
        {
            _active = active;
            _progress.style.display = active && progress > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            _progressFill.style.width = new Length(Mathf.Clamp01(progress) * 100f, LengthUnit.Percent);
            UpdateBorder();
        }

        private string _problem;

        private void UpdateBorder()
        {
            if (_active)
                SetBorder(_box, 3f, ActiveColor);
            else if (_selected)
                SetBorder(_box, 2f, SelectedColor);
            else if (!string.IsNullOrEmpty(_problem))
                SetBorder(_box, 2f, MissingColor);
            else
                SetBorder(_box, 2f, new Color(0.08f, 0.08f, 0.08f));
        }

        // ---------- Style helpers ----------

        public static void SetBorder(VisualElement element, float width, Color color)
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

        public static void SetRadius(VisualElement element, float radius)
        {
            element.style.borderTopLeftRadius = radius;
            element.style.borderTopRightRadius = radius;
            element.style.borderBottomLeftRadius = radius;
            element.style.borderBottomRightRadius = radius;
        }
    }
}
