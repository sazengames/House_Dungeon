using System;
using System.Collections.Generic;
using GameCreator.Runtime.Behavior;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace GameCreator.Editor.Behavior
{
    /// <summary>
    /// DEMON INCURSION: sticky notes and group frames for every graph window. They are saved in
    /// the graph asset (Graph.m_Notes) and drawn behind the nodes.
    ///  - Notes: a title and free text. Double-click the text to edit.
    ///  - Groups: a tinted frame with a title. Dragging the title moves the nodes inside it.
    /// Drag by the title bar, resize from the bottom-right corner, right-click for colour,
    /// rename and delete.
    /// </summary>
    internal class GraphNotes
    {
        public const string PROP_NOTES = "m_Notes";

        public static readonly Color[] Palette =
        {
            new Color(0.95f, 0.80f, 0.30f), // yellow
            new Color(0.40f, 0.70f, 1.00f), // blue
            new Color(0.45f, 0.85f, 0.45f), // green
            new Color(1.00f, 0.50f, 0.45f), // red
            new Color(0.75f, 0.55f, 1.00f), // purple
            new Color(0.65f, 0.68f, 0.72f), // grey
        };

        public static readonly string[] PaletteNames = { "Yellow", "Blue", "Green", "Red", "Purple", "Grey" };

        [NonSerialized] private readonly TGraphTool m_GraphTool;
        [NonSerialized] private readonly List<GraphNoteView> m_Views = new List<GraphNoteView>();

        public GraphNotes(TGraphTool graphTool)
        {
            this.m_GraphTool = graphTool;
        }

        private SerializedProperty Property => this.m_GraphTool.SerializedObject.FindProperty(PROP_NOTES);

        // BUILD: ---------------------------------------------------------------------------------

        /// <summary>Recreates every note (called after the graph's content is rebuilt).</summary>
        public void Rebuild()
        {
            foreach (GraphNoteView view in this.m_Views) view.RemoveFromHierarchy();
            this.m_Views.Clear();

            SerializedProperty notes = this.Property;
            if (notes == null) return;

            // Groups first so notes sit on top of them; all behind the nodes.
            int insertAt = 0;
            for (int pass = 0; pass < 2; ++pass)
            {
                for (int i = 0; i < notes.arraySize; ++i)
                {
                    SerializedProperty note = notes.GetArrayElementAtIndex(i);
                    bool isGroup = note.FindPropertyRelative("m_IsGroup").boolValue;
                    if (isGroup != (pass == 0)) continue;

                    GraphNoteView view = new GraphNoteView(this, note.FindPropertyRelative("m_Id").stringValue);
                    this.m_Views.Add(view);
                    this.m_GraphTool.View.InsertBehindNodes(view, insertAt++);
                    view.Refresh();
                }
            }
        }

        public void Refresh()
        {
            foreach (GraphNoteView view in this.m_Views) view.Refresh();
        }

        // EDITING: -------------------------------------------------------------------------------

        public void Create(Rect rect, bool isGroup, string title)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            this.m_GraphTool.RecordUndo(isGroup ? "Add Group" : "Add Note");
            this.m_GraphTool.SerializedObject.Update();

            SerializedProperty notes = this.Property;
            int index = notes.arraySize;
            notes.InsertArrayElementAtIndex(index);

            SerializedProperty note = notes.GetArrayElementAtIndex(index);
            note.FindPropertyRelative("m_Id").stringValue = Guid.NewGuid().ToString("N");
            note.FindPropertyRelative("m_IsGroup").boolValue = isGroup;
            note.FindPropertyRelative("m_Title").stringValue = title;
            note.FindPropertyRelative("m_Text").stringValue = string.Empty;
            note.FindPropertyRelative("m_Rect").rectValue = rect;
            note.FindPropertyRelative("m_Color").colorValue = isGroup ? Palette[1] : Palette[0];

            this.m_GraphTool.SerializedObject.ApplyModifiedPropertiesWithoutUndo();
            this.Rebuild();
        }

        /// <summary>A group around the selected nodes, or a note at a point when nothing is selected.</summary>
        public void CreateAround(TNodeTool[] selection, Vector2 point, bool isGroup)
        {
            if (isGroup && selection.Length > 0 && GraphModern.TryGetBounds(selection, out Rect bounds))
            {
                bounds = GraphUtils.Expand(bounds, 30f);
                bounds.yMin -= 20f;
                this.Create(bounds, true, "Group");
                return;
            }

            Vector2 size = isGroup ? new Vector2(420f, 280f) : new Vector2(220f, 140f);
            this.Create(new Rect(point, size), isGroup, isGroup ? "Group" : "Note");
        }

        public void Delete(string id)
        {
            if (!this.TryFind(id, out int index, out _)) return;

            this.m_GraphTool.RecordUndo("Delete Note");
            this.Property.DeleteArrayElementAtIndex(index);
            this.m_GraphTool.SerializedObject.ApplyModifiedPropertiesWithoutUndo();
            this.Rebuild();
        }

        public void SetString(string id, string field, string value, string undo)
        {
            if (!this.TryFind(id, out _, out SerializedProperty note)) return;

            this.m_GraphTool.RecordUndo(undo);
            note.FindPropertyRelative(field).stringValue = value;
            this.m_GraphTool.SerializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        public void SetColor(string id, Color color)
        {
            if (!this.TryFind(id, out _, out SerializedProperty note)) return;

            this.m_GraphTool.RecordUndo("Note Colour");
            note.FindPropertyRelative("m_Color").colorValue = color;
            this.m_GraphTool.SerializedObject.ApplyModifiedPropertiesWithoutUndo();
            this.Refresh();
        }

        public void SetRect(string id, Rect rect)
        {
            if (!this.TryFind(id, out _, out SerializedProperty note)) return;

            note.FindPropertyRelative("m_Rect").rectValue = rect;
            this.m_GraphTool.SerializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        public bool TryFind(string id, out int index, out SerializedProperty note)
        {
            index = -1;
            note = null;

            SerializedProperty notes = this.Property;
            if (notes == null || string.IsNullOrEmpty(id)) return false;

            for (int i = 0; i < notes.arraySize; ++i)
            {
                SerializedProperty candidate = notes.GetArrayElementAtIndex(i);
                if (candidate.FindPropertyRelative("m_Id").stringValue != id) continue;

                index = i;
                note = candidate;
                return true;
            }

            return false;
        }

        public TGraphTool GraphTool => this.m_GraphTool;

        /// <summary>The note or group under a graph-space point (notes win over groups).</summary>
        public GraphNoteView ViewAt(Vector2 contentPoint)
        {
            GraphNoteView group = null;
            for (int i = this.m_Views.Count - 1; i >= 0; --i)
            {
                GraphNoteView view = this.m_Views[i];
                if (!view.Rect.Contains(contentPoint)) continue;
                if (!view.IsGroup) return view;
                group ??= view;
            }

            return group;
        }
    }

    /// <summary>DEMON INCURSION: one sticky note or group frame on the graph.</summary>
    internal class GraphNoteView : VisualElement
    {
        private const float MIN_WIDTH = 120f;
        private const float MIN_HEIGHT = 60f;

        [NonSerialized] private readonly GraphNotes m_Notes;
        [NonSerialized] private readonly string m_Id;

        [NonSerialized] private readonly VisualElement m_Head;
        [NonSerialized] private readonly Label m_Title;
        [NonSerialized] private readonly TextField m_TitleField;
        [NonSerialized] private readonly Label m_Text;
        [NonSerialized] private readonly TextField m_TextField;
        [NonSerialized] private readonly VisualElement m_Resize;

        [NonSerialized] private bool m_IsGroup;
        [NonSerialized] private Rect m_Rect;

        // Dragging / resizing
        [NonSerialized] private bool m_Moving;
        [NonSerialized] private bool m_Resizing;
        [NonSerialized] private Vector2 m_StartMouse;
        [NonSerialized] private Rect m_StartRect;
        [NonSerialized] private readonly List<KeyValuePair<TNodeTool, Vector2>> m_Carried =
            new List<KeyValuePair<TNodeTool, Vector2>>();

        public GraphNoteView(GraphNotes notes, string id)
        {
            this.m_Notes = notes;
            this.m_Id = id;
            this.AddToClassList("gc-note");
            this.style.position = Position.Absolute;

            this.m_Head = new VisualElement();
            this.m_Head.AddToClassList("gc-note__head");

            this.m_Title = new Label();
            this.m_Title.AddToClassList("gc-note__title");
            this.m_TitleField = new TextField();
            this.m_TitleField.AddToClassList("gc-note__title-field");

            this.m_Text = new Label();
            this.m_Text.AddToClassList("gc-note__text");
            this.m_TextField = new TextField { multiline = true };
            this.m_TextField.AddToClassList("gc-note__text-field");

            this.m_Resize = new VisualElement();
            this.m_Resize.AddToClassList("gc-note__resize");

            this.m_Head.Add(this.m_Title);
            this.m_Head.Add(this.m_TitleField);
            this.Add(this.m_Head);
            this.Add(this.m_Text);
            this.Add(this.m_TextField);
            this.Add(this.m_Resize);

            this.m_TitleField.style.display = DisplayStyle.None;
            this.m_TextField.style.display = DisplayStyle.None;

            this.m_Head.RegisterCallback<MouseDownEvent>(this.OnHeadDown);
            this.m_Resize.RegisterCallback<MouseDownEvent>(this.OnResizeDown);
            this.RegisterCallback<MouseMoveEvent>(this.OnMove);
            this.RegisterCallback<MouseUpEvent>(this.OnUp);
            this.RegisterCallback<MouseCaptureOutEvent>(_ => this.EndDrag());
            this.RegisterCallback<MouseDownEvent>(this.OnBodyDoubleClick, TrickleDown.TrickleDown);
            this.RegisterCallback<MouseDownEvent>(this.OnBodyDown);

            this.m_TitleField.RegisterCallback<FocusOutEvent>(_ => this.FinishEdit(this.m_TitleField, "m_Title", "Rename Note"));
            this.m_TextField.RegisterCallback<FocusOutEvent>(_ => this.FinishEdit(this.m_TextField, "m_Text", "Edit Note"));
            // Bubble phase: the text box has already handled the key; keep it from reaching the
            // graph's shortcuts (Space, A, arrows...).
            this.m_TitleField.RegisterCallback<KeyDownEvent>(this.OnFieldKey);
            this.m_TextField.RegisterCallback<KeyDownEvent>(this.OnFieldKey);
        }

        // Our own double-click check (clickCount isn't reliable for every input path).
        [NonSerialized] private double m_LastBodyClick = -1;
        [NonSerialized] private double m_LastHeadClick = -1;

        private bool IsDoubleClick(MouseDownEvent evt, ref double last)
        {
            double now = EditorApplication.timeSinceStartup;
            bool isDouble = evt.clickCount >= 2 || (last > 0 && now - last < 0.4);
            last = isDouble ? -1 : now;
            return isDouble;
        }

        // REFRESH: -------------------------------------------------------------------------------

        public void Refresh()
        {
            if (!this.m_Notes.TryFind(this.m_Id, out _, out SerializedProperty note)) return;

            this.m_IsGroup = note.FindPropertyRelative("m_IsGroup").boolValue;
            this.m_Rect = note.FindPropertyRelative("m_Rect").rectValue;
            Color color = note.FindPropertyRelative("m_Color").colorValue;
            string text = note.FindPropertyRelative("m_Text").stringValue;

            this.EnableInClassList("gc-note--group", this.m_IsGroup);
            this.EnableInClassList("gc-note--sticky", !this.m_IsGroup);

            this.m_Title.text = note.FindPropertyRelative("m_Title").stringValue;
            this.m_Text.text = string.IsNullOrEmpty(text) && !this.m_IsGroup ? "Double-click to write..." : text;
            this.m_Text.EnableInClassList("gc-note__text--empty", string.IsNullOrEmpty(text));
            this.m_Text.style.display = this.m_IsGroup && string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;

            this.ApplyRect(this.m_Rect);

            if (this.m_IsGroup)
            {
                this.style.backgroundColor = new Color(color.r, color.g, color.b, 0.08f);
                this.m_Head.style.backgroundColor = new Color(color.r, color.g, color.b, 0.35f);
                SetBorder(this, new Color(color.r, color.g, color.b, 0.6f));
            }
            else
            {
                this.style.backgroundColor = new Color(color.r * 0.32f, color.g * 0.32f, color.b * 0.32f, 0.96f);
                this.m_Head.style.backgroundColor = new Color(color.r * 0.55f, color.g * 0.55f, color.b * 0.55f, 1f);
                SetBorder(this, new Color(color.r, color.g, color.b, 0.9f));
            }
        }

        private void ApplyRect(Rect rect)
        {
            this.style.left = rect.x;
            this.style.top = rect.y;
            this.style.width = rect.width;
            this.style.height = rect.height;
        }

        private static void SetBorder(VisualElement element, Color color)
        {
            element.style.borderTopColor = color;
            element.style.borderBottomColor = color;
            element.style.borderLeftColor = color;
            element.style.borderRightColor = color;
        }

        // DRAG / RESIZE: -------------------------------------------------------------------------

        private Vector2 ContentPoint(Vector2 panelPosition) =>
            this.parent != null ? this.parent.WorldToLocal(panelPosition) : panelPosition;

        private bool CanEdit => !EditorApplication.isPlayingOrWillChangePlaymode;

        private void OnHeadDown(MouseDownEvent evt)
        {
            if (evt.button != 0 || !this.CanEdit) return;

            if (this.IsDoubleClick(evt, ref this.m_LastHeadClick))
            {
                this.BeginEdit(this.m_Title, this.m_TitleField);
                evt.StopPropagation();
                return;
            }

            this.m_Notes.GraphTool.RecordUndo(this.m_IsGroup ? "Move Group" : "Move Note");
            this.m_Moving = true;
            this.m_StartMouse = this.ContentPoint(evt.mousePosition);
            this.m_StartRect = this.m_Rect;

            // A group carries the nodes that sit fully inside it.
            this.m_Carried.Clear();
            if (this.m_IsGroup)
            {
                foreach (TNodeTool node in this.m_Notes.GraphTool.NodeTools.Values)
                {
                    if (node == null || !node.CanMove) continue;
                    Rect rect = GraphModern.NodeRect(node);
                    if (this.m_Rect.Contains(rect.min) && this.m_Rect.Contains(rect.max))
                    {
                        this.m_Carried.Add(new KeyValuePair<TNodeTool, Vector2>(node, node.Position));
                    }
                }
            }

            this.CaptureMouse();
            evt.StopPropagation();
        }

        private void OnResizeDown(MouseDownEvent evt)
        {
            if (evt.button != 0 || !this.CanEdit) return;

            this.m_Notes.GraphTool.RecordUndo("Resize Note");
            this.m_Resizing = true;
            this.m_StartMouse = this.ContentPoint(evt.mousePosition);
            this.m_StartRect = this.m_Rect;
            this.CaptureMouse();
            evt.StopPropagation();
        }

        private void OnBodyDown(MouseDownEvent evt)
        {
            // Sticky notes swallow clicks; groups let clicks through to the graph (marquee select).
            if (!this.m_IsGroup && evt.button == 0) evt.StopPropagation();
        }

        private void OnBodyDoubleClick(MouseDownEvent evt)
        {
            VisualElement target = evt.target as VisualElement;
            bool inBody = target != null &&
                          target != this.m_Resize &&
                          !this.m_Head.Contains(target) && target != this.m_Head &&
                          !this.m_TextField.Contains(target) && target != this.m_TextField;

            if (evt.button == 0 && inBody && !this.m_IsGroup && this.CanEdit &&
                this.IsDoubleClick(evt, ref this.m_LastBodyClick))
            {
                this.BeginEdit(this.m_Text, this.m_TextField);
                evt.StopPropagation();
            }
        }

        private void OnMove(MouseMoveEvent evt)
        {
            if (!this.m_Moving && !this.m_Resizing) return;

            Vector2 delta = this.ContentPoint(evt.mousePosition) - this.m_StartMouse;
            Rect rect = this.m_StartRect;

            if (this.m_Moving)
            {
                rect.position += delta;
                foreach (KeyValuePair<TNodeTool, Vector2> carried in this.m_Carried)
                {
                    carried.Key.PositionWithoutNotify = carried.Value + delta;
                }
            }
            else
            {
                rect.width = Mathf.Max(MIN_WIDTH, this.m_StartRect.width + delta.x);
                rect.height = Mathf.Max(MIN_HEIGHT, this.m_StartRect.height + delta.y);
            }

            this.m_Rect = rect;
            this.ApplyRect(rect);
            this.m_Notes.SetRect(this.m_Id, rect);
            if (this.m_Carried.Count > 0) this.m_Notes.GraphTool.Refresh();

            evt.StopPropagation();
        }

        private void OnUp(MouseUpEvent evt)
        {
            if (!this.m_Moving && !this.m_Resizing) return;
            this.EndDrag();
            evt.StopPropagation();
        }

        private void EndDrag()
        {
            if (!this.m_Moving && !this.m_Resizing) return;

            this.m_Moving = false;
            this.m_Resizing = false;
            this.m_Carried.Clear();
            if (this.HasMouseCapture()) this.ReleaseMouse();
            this.m_Notes.GraphTool.Refresh();
        }

        // TEXT EDITING: --------------------------------------------------------------------------

        private void BeginEdit(Label label, TextField field)
        {
            field.SetValueWithoutNotify(label == this.m_Text && this.m_Text.ClassListContains("gc-note__text--empty")
                ? string.Empty
                : label.text);

            label.style.display = DisplayStyle.None;
            field.style.display = DisplayStyle.Flex;
            field.schedule.Execute(() => field.Focus());

            // Clicking anywhere else on the graph ends the edit.
            this.m_Notes.GraphTool.RegisterCallback<MouseDownEvent>(this.OnClickElsewhere, TrickleDown.TrickleDown);
        }

        private void OnClickElsewhere(MouseDownEvent evt)
        {
            if (evt.target is VisualElement target &&
                (this.m_TitleField.Contains(target) || this.m_TextField.Contains(target))) return;

            this.m_Notes.GraphTool.UnregisterCallback<MouseDownEvent>(this.OnClickElsewhere, TrickleDown.TrickleDown);
            this.FinishEdit(this.m_TitleField, "m_Title", "Rename Note");
            this.FinishEdit(this.m_TextField, "m_Text", "Edit Note");
            this.m_Notes.GraphTool.Window.rootVisualElement.Focus();
        }

        private void FinishEdit(TextField field, string property, string undo)
        {
            if (field.style.display == DisplayStyle.None) return;

            field.style.display = DisplayStyle.None;
            this.m_Notes.SetString(this.m_Id, property, field.value, undo);
            this.Refresh();
        }

        private void OnFieldKey(KeyDownEvent evt)
        {
            TextField field = evt.currentTarget as TextField;
            if (field == null) return;

            bool finish = evt.keyCode == KeyCode.Escape ||
                          (evt.keyCode == KeyCode.Return && (field == this.m_TitleField || evt.actionKey));

            // Graph shortcuts already ignore keys typed into a field, so let the key through.
            if (!finish) return;

            this.m_Notes.GraphTool.Window.rootVisualElement.Focus();
        }

        // MENU: ----------------------------------------------------------------------------------

        public Rect Rect => this.m_Rect;
        public bool IsGroup => this.m_IsGroup;

        public void AppendMenu(DropdownMenu menu)
        {
            if (!this.CanEdit) return;

            menu.AppendAction(this.m_IsGroup ? "Group/Rename" : "Note/Rename",
                _ => this.BeginEdit(this.m_Title, this.m_TitleField));

            if (!this.m_IsGroup)
            {
                menu.AppendAction("Note/Edit Text", _ => this.BeginEdit(this.m_Text, this.m_TextField));
            }

            string prefix = this.m_IsGroup ? "Group/Colour/" : "Note/Colour/";
            for (int i = 0; i < GraphNotes.Palette.Length; ++i)
            {
                Color color = GraphNotes.Palette[i];
                menu.AppendAction(prefix + GraphNotes.PaletteNames[i], _ => this.m_Notes.SetColor(this.m_Id, color));
            }

            menu.AppendAction(this.m_IsGroup ? "Group/Delete Group" : "Note/Delete Note",
                _ => this.m_Notes.Delete(this.m_Id));
            menu.AppendSeparator();
        }
    }
}
