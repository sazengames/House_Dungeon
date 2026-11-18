using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace GameCreator.Editor.Behavior
{
    /// <summary>
    /// DEMON INCURSION: press Space (or the toolbar's + button) to add a node by typing its
    /// name. Up/Down choose, Enter creates it where the mouse is, Esc closes. It lists the same
    /// nodes as the right-click "Create" menu of each graph type.
    /// </summary>
    internal class GraphSearchPopup : VisualElement
    {
        private const string NAME = "GC-Graph-Search";
        private const string PREFIX = "Create/";
        private const int MAX_RESULTS = 60;

        private class Entry
        {
            public string Path;
            public string Name;
            public string Folder;
            public DropdownMenuAction Action;
        }

        [NonSerialized] private readonly TGraphTool m_GraphTool;
        [NonSerialized] private readonly TextField m_Search;
        [NonSerialized] private readonly ScrollView m_List;
        [NonSerialized] private readonly Label m_Empty;

        [NonSerialized] private readonly List<Entry> m_Entries = new List<Entry>();
        [NonSerialized] private readonly List<Entry> m_Visible = new List<Entry>();
        [NonSerialized] private int m_Index;

        public bool IsOpen => this.style.display == DisplayStyle.Flex;

        public GraphSearchPopup(TGraphTool graphTool)
        {
            this.m_GraphTool = graphTool;
            this.name = NAME;
            this.style.position = Position.Absolute;
            this.style.display = DisplayStyle.None;

            Label title = new Label("Add node") { name = "GC-Graph-Search-Title" };
            this.m_Search = new TextField { name = "GC-Graph-Search-Field" };
            this.m_List = new ScrollView(ScrollViewMode.Vertical) { name = "GC-Graph-Search-List" };
            this.m_Empty = new Label("No matching nodes") { name = "GC-Graph-Search-Empty" };

            this.Add(title);
            this.Add(this.m_Search);
            this.Add(this.m_List);
            this.Add(this.m_Empty);

            this.m_Search.RegisterValueChangedCallback(_ => this.Filter());
            this.m_Search.RegisterCallback<KeyDownEvent>(this.OnKeyDown, TrickleDown.TrickleDown);
            this.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            this.RegisterCallback<WheelEvent>(evt => evt.StopPropagation());
            this.RegisterCallback<FocusOutEvent>(this.OnFocusOut);
        }

        // PUBLIC METHODS: ------------------------------------------------------------------------

        /// <summary>Opens at a point in the graph tool's own coordinates.</summary>
        public bool Open(Vector2 localPosition, string fromPortId = "", Vector2 direction = default)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return false;

            this.Collect(localPosition, fromPortId ?? string.Empty, direction);
            if (this.m_Entries.Count == 0) return false;

            Vector2 size = this.m_GraphTool.layout.size;
            this.style.left = Mathf.Clamp(localPosition.x, 4f, Mathf.Max(4f, size.x - 300f));
            this.style.top = Mathf.Clamp(localPosition.y, 4f, Mathf.Max(4f, size.y - 360f));
            this.style.display = DisplayStyle.Flex;
            this.BringToFront();

            this.m_Search.SetValueWithoutNotify(string.Empty);
            this.Filter();
            this.schedule.Execute(() => this.m_Search.Focus());
            return true;
        }

        public void Close()
        {
            this.style.display = DisplayStyle.None;
            this.m_Entries.Clear();
            this.m_Visible.Clear();
            this.m_GraphTool.Window.rootVisualElement.Focus();
        }

        // PRIVATE METHODS: -----------------------------------------------------------------------

        // Builds the same "Create" menu the right-click menu shows, then reads its entries.
        private void Collect(Vector2 localPosition, string fromPortId, Vector2 direction)
        {
            this.m_Entries.Clear();

            VisualElement root = this.m_GraphTool.Window.rootVisualElement;
            Vector2 rootPosition = this.m_GraphTool.ChangeCoordinatesTo(root, localPosition);

            DropdownMenu menu = new DropdownMenu();
            using MouseDownEvent trigger = MouseDownEvent.GetPooled(rootPosition, 1, 1, Vector2.zero);
            using ContextualMenuPopulateEvent populate = ContextualMenuPopulateEvent.GetPooled(
                trigger, menu, this.m_GraphTool, null
            );

            this.m_GraphTool.GenerateCreateMenu(populate, fromPortId, direction, ManipulatorGraphMenu.OnCreateNode);

            DropdownMenuEventInfo info = new DropdownMenuEventInfo(trigger);
            foreach (DropdownMenuItem item in menu.MenuItems())
            {
                if (item is not DropdownMenuAction action) continue;

                action.UpdateActionStatus(info);
                if ((action.status & DropdownMenuAction.Status.Normal) == 0) continue;

                string path = action.name;
                if (path.StartsWith(PREFIX)) path = path.Substring(PREFIX.Length);
                else if (path.StartsWith("Create ")) path = path.Substring("Create ".Length);
                int slash = path.LastIndexOf('/');

                this.m_Entries.Add(new Entry
                {
                    Path = path,
                    Name = slash >= 0 ? path.Substring(slash + 1) : path,
                    Folder = slash >= 0 ? path.Substring(0, slash) : string.Empty,
                    Action = action
                });
            }

            this.m_Entries.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        }

        private void Filter()
        {
            string text = this.m_Search.value?.Trim() ?? string.Empty;
            string[] words = text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            this.m_Visible.Clear();
            foreach (Entry entry in this.m_Entries)
            {
                string haystack = entry.Path.ToLowerInvariant();
                bool match = true;
                foreach (string word in words)
                {
                    if (haystack.Contains(word)) continue;
                    match = false;
                    break;
                }

                if (match) this.m_Visible.Add(entry);
                if (this.m_Visible.Count >= MAX_RESULTS) break;
            }

            // Names that start with the text come first.
            if (words.Length > 0)
            {
                string first = words[0];
                this.m_Visible.Sort((a, b) =>
                {
                    bool sa = a.Name.ToLowerInvariant().StartsWith(first);
                    bool sb = b.Name.ToLowerInvariant().StartsWith(first);
                    return sa == sb ? string.CompareOrdinal(a.Path, b.Path) : sa ? -1 : 1;
                });
            }

            this.m_Index = 0;
            this.Rebuild();
        }

        private void Rebuild()
        {
            this.m_List.Clear();
            this.m_Empty.style.display = this.m_Visible.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;

            for (int i = 0; i < this.m_Visible.Count; ++i)
            {
                Entry entry = this.m_Visible[i];
                int index = i;

                VisualElement row = new VisualElement();
                row.AddToClassList("gc-search-row");
                if (i == this.m_Index) row.AddToClassList("gc-search-row--active");

                Label name = new Label(entry.Name);
                name.AddToClassList("gc-search-row__name");
                Label folder = new Label(entry.Folder);
                folder.AddToClassList("gc-search-row__folder");

                row.Add(name);
                row.Add(folder);

                row.RegisterCallback<PointerEnterEvent>(_ => this.SetIndex(index));
                row.RegisterCallback<PointerDownEvent>(evt =>
                {
                    evt.StopPropagation();
                    this.Choose(index);
                });

                this.m_List.Add(row);
            }
        }

        private void SetIndex(int index)
        {
            if (this.m_Visible.Count == 0) return;
            index = Mathf.Clamp(index, 0, this.m_Visible.Count - 1);
            if (index == this.m_Index) return;

            if (this.m_Index < this.m_List.contentContainer.childCount)
            {
                this.m_List.contentContainer[this.m_Index].RemoveFromClassList("gc-search-row--active");
            }

            this.m_Index = index;
            VisualElement row = this.m_List.contentContainer[index];
            row.AddToClassList("gc-search-row--active");
            this.m_List.ScrollTo(row);
        }

        private void Choose(int index)
        {
            if (index < 0 || index >= this.m_Visible.Count) return;

            DropdownMenuAction action = this.m_Visible[index].Action;
            this.Close();
            action?.Execute();
            this.m_GraphTool.Refresh();
        }

        // CALLBACKS: -----------------------------------------------------------------------------

        private void OnKeyDown(KeyDownEvent evt)
        {
            switch (evt.keyCode)
            {
                case KeyCode.Escape:
                    this.Close();
                    break;

                case KeyCode.DownArrow:
                    this.SetIndex(this.m_Index + 1);
                    break;

                case KeyCode.UpArrow:
                    this.SetIndex(this.m_Index - 1);
                    break;

                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    this.Choose(this.m_Index);
                    break;

                default: return;
            }

            evt.StopPropagation();
        }

        private void OnFocusOut(FocusOutEvent evt)
        {
            // Clicking a row keeps focus inside the popup; anything else closes it.
            if (evt.relatedTarget is VisualElement next && this.Contains(next)) return;
            this.schedule.Execute(() =>
            {
                if (this.IsOpen && this.focusController?.focusedElement is VisualElement focused && this.Contains(focused)) return;
                if (this.IsOpen) this.Close();
            });
        }
    }
}
