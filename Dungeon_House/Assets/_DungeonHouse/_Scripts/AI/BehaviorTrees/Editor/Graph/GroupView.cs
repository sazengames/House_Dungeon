// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using UnityEngine;
using UnityEngine.UIElements;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>A colored, titled box behind nodes. Dragging the title moves the group and the nodes inside it.</summary>
    public class GroupView : VisualElement
    {
        public TaskGroup Group { get; }
        public VisualElement Header { get; }
        public VisualElement ResizeHandle { get; }

        private readonly Label _title;
        private readonly TextField _titleField;

        /// <summary>Raised when the title is renamed (new title).</summary>
        public System.Action<GroupView, string> Renamed;

        public GroupView(TaskGroup group)
        {
            Group = group;
            style.position = Position.Absolute;
            PortElement.SetRadius(this, 6f);

            Header = new VisualElement();
            Header.style.height = 26;
            Header.style.paddingLeft = 8;
            Header.style.justifyContent = Justify.Center;
            Header.style.borderTopLeftRadius = 6;
            Header.style.borderTopRightRadius = 6;
            Header.tooltip = "Drag to move the group and everything inside it. Double-click to rename.";
            Add(Header);

            _title = new Label();
            _title.style.fontSize = 14;
            _title.style.unityFontStyleAndWeight = FontStyle.Bold;
            _title.style.color = new Color(1f, 1f, 1f, 0.85f);
            _title.pickingMode = PickingMode.Ignore;
            Header.Add(_title);

            _titleField = new TextField();
            _titleField.style.display = DisplayStyle.None;
            _titleField.RegisterCallback<FocusOutEvent>(_ => EndRename());
            _titleField.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter || evt.keyCode == KeyCode.Escape)
                {
                    EndRename();
                    evt.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            Header.Add(_titleField);

            ResizeHandle = new VisualElement();
            ResizeHandle.style.position = Position.Absolute;
            ResizeHandle.style.right = 0;
            ResizeHandle.style.bottom = 0;
            ResizeHandle.style.width = 16;
            ResizeHandle.style.height = 16;
            ResizeHandle.style.backgroundColor = new Color(1f, 1f, 1f, 0.15f);
            ResizeHandle.style.borderTopLeftRadius = 4;
            ResizeHandle.tooltip = "Drag to resize";
            Add(ResizeHandle);

            Refresh();
        }

        public void Refresh()
        {
            Rect rect = Group.rect;
            style.left = rect.x;
            style.top = rect.y;
            style.width = rect.width;
            style.height = rect.height;

            Color color = Group.color;
            style.backgroundColor = color;
            Header.style.backgroundColor = new Color(color.r, color.g, color.b, Mathf.Clamp01(color.a * 2.5f));
            PortElement.SetBorder(this, 1f, new Color(color.r, color.g, color.b, Mathf.Clamp01(color.a * 3f)));
            _title.text = string.IsNullOrEmpty(Group.title) ? "Group" : Group.title;
        }

        public void BeginRename()
        {
            _title.style.display = DisplayStyle.None;
            _titleField.style.display = DisplayStyle.Flex;
            _titleField.SetValueWithoutNotify(Group.title);
            _titleField.schedule.Execute(() =>
            {
                _titleField.Focus();
                _titleField.SelectAll();
            });
        }

        private void EndRename()
        {
            if (_titleField.style.display == DisplayStyle.None)
                return;

            _titleField.style.display = DisplayStyle.None;
            _title.style.display = DisplayStyle.Flex;
            if (_titleField.value != Group.title)
                Renamed?.Invoke(this, _titleField.value);
        }
    }
}
