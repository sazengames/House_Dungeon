using System;
using GameCreator.Runtime.Common;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using GC2Event = GameCreator.Runtime.VisualScripting.Event;

namespace UnifiedEvents.EditorTools
{
    [CustomEditor(typeof(UnifiedEvent))]
    public class UnifiedEventEditor : UnityEditor.Editor
    {
        private static readonly Color COLOR_WHEN = new Color(0.36f, 0.62f, 0.98f);
        private static readonly Color COLOR_IF = new Color(0.40f, 0.80f, 0.45f);
        private static readonly Color COLOR_THEN = new Color(0.98f, 0.76f, 0.25f);
        private static readonly Color COLOR_ELSE_IF = new Color(0.70f, 0.55f, 0.95f);
        private static readonly Color COLOR_ELSE = new Color(0.95f, 0.45f, 0.40f);
        private static readonly Color COLOR_DEBUG = new Color(0.55f, 0.55f, 0.55f);

        private SerializedProperty m_Name;
        private SerializedProperty m_When;
        private SerializedProperty m_IfMode;
        private SerializedProperty m_If;
        private SerializedProperty m_Then;
        private SerializedProperty m_ElseIf;
        private SerializedProperty m_Else;

        private VisualElement m_Requirements;
        private VisualElement m_ElseIfList;
        private int m_BuiltElseIfCount = -1;

        private VisualElement m_DebugBody;
        private Label m_DebugFired;
        private Label m_DebugSelf;
        private Label m_DebugTarget;
        private Label m_DebugIf;
        private Label m_DebugBranch;
        private Label m_DebugInstruction;
        private Label m_DebugError;

        // INSPECTOR: -----------------------------------------------------------------------------

        public override VisualElement CreateInspectorGUI()
        {
            this.m_Name = this.serializedObject.FindProperty("m_EventName");
            this.m_When = this.serializedObject.FindProperty("m_TriggerEvent");
            this.m_IfMode = this.serializedObject.FindProperty("m_IfMode");
            this.m_If = this.serializedObject.FindProperty("m_If");
            this.m_Then = this.serializedObject.FindProperty("m_Then");
            this.m_ElseIf = this.serializedObject.FindProperty("m_ElseIf");
            this.m_Else = this.serializedObject.FindProperty("m_Else");

            VisualElement root = new VisualElement();
            root.style.marginTop = 4;

            root.Add(this.CreateHeader());

            this.m_Requirements = new VisualElement();
            root.Add(this.m_Requirements);

            // WHEN
            VisualElement when = Section(root, "WHEN", "the event that starts it", COLOR_WHEN);
            PropertyField whenField = new PropertyField(this.m_When);
            whenField.RegisterValueChangeCallback(_ => this.RefreshRequirements());
            when.Add(whenField);

            // IF
            VisualElement condition = Section(root, "IF", "leave empty to always run Then", COLOR_IF);
            condition.Add(new PropertyField(this.m_IfMode, "Match"));
            condition.Add(new PropertyField(this.m_If));

            // THEN
            VisualElement then = Section(root, "THEN", "runs when the If passes", COLOR_THEN);
            then.Add(new PropertyField(this.m_Then));

            // ELSE IF
            VisualElement elseIf = Section(root, "ELSE IF", "checked top to bottom, first match wins", COLOR_ELSE_IF);
            this.m_ElseIfList = new VisualElement();
            elseIf.Add(this.m_ElseIfList);

            Button add = new Button(this.AddElseIf) { text = "+ Add Else If" };
            add.style.marginTop = 4;
            elseIf.Add(add);

            // ELSE
            VisualElement otherwise = Section(root, "ELSE", "runs when nothing above matched", COLOR_ELSE);
            otherwise.Add(new PropertyField(this.m_Else));

            // DEBUG
            root.Add(this.CreateDebug());

            this.RebuildElseIf();
            this.RefreshRequirements();

            root.TrackPropertyValue(this.m_ElseIf, _ =>
            {
                if (this.m_ElseIf.arraySize != this.m_BuiltElseIfCount) this.RebuildElseIf();
            });

            root.schedule.Execute(this.RefreshDebug).Every(200);
            return root;
        }

        // HEADER: --------------------------------------------------------------------------------

        private VisualElement CreateHeader()
        {
            VisualElement header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.paddingLeft = 6;
            header.style.paddingRight = 6;
            header.style.paddingTop = 4;
            header.style.paddingBottom = 4;
            header.style.marginBottom = 6;
            header.style.backgroundColor = new Color(0.98f, 0.76f, 0.25f, 0.12f);
            SetRadius(header, 4);

            Image icon = new Image
            {
                image = new IconBoltSolid(ColorTheme.Type.Yellow, null).Texture,
                scaleMode = ScaleMode.ScaleToFit
            };
            icon.style.width = 18;
            icon.style.height = 18;
            icon.style.marginRight = 6;
            header.Add(icon);

            TextField nameField = new TextField { isDelayed = true };
            nameField.BindProperty(this.m_Name);
            nameField.style.flexGrow = 1;
            nameField.style.unityFontStyleAndWeight = FontStyle.Bold;
            nameField.tooltip = "Name of this event. Shown here and in the Hierarchy badge tooltip";
            header.Add(nameField);

            return header;
        }

        private static VisualElement Section(VisualElement root, string title, string hint, Color color)
        {
            VisualElement section = new VisualElement();
            section.style.marginBottom = 8;
            section.style.paddingLeft = 8;
            section.style.borderLeftWidth = 3;
            section.style.borderLeftColor = color;

            VisualElement titleRow = new VisualElement();
            titleRow.style.flexDirection = FlexDirection.Row;
            titleRow.style.alignItems = Align.Center;
            titleRow.style.marginBottom = 2;

            Label label = new Label(title);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.color = color;
            label.style.marginRight = 6;
            titleRow.Add(label);

            Label hintLabel = new Label(hint);
            hintLabel.style.opacity = 0.55f;
            hintLabel.style.fontSize = 10;
            titleRow.Add(hintLabel);

            section.Add(titleRow);
            root.Add(section);
            return section;
        }

        // REQUIREMENTS: --------------------------------------------------------------------------

        private void RefreshRequirements()
        {
            if (this.m_Requirements == null) return;
            this.m_Requirements.Clear();

            this.serializedObject.ApplyModifiedProperties();
            UnifiedEvent unified = this.target as UnifiedEvent;
            GC2Event when = unified != null ? unified.When : null;

            if (when == null)
            {
                this.m_Requirements.Add(new HelpBox("Pick an event in WHEN, or this will never run.",
                    HelpBoxMessageType.Warning));
                return;
            }

            if (when.RequiresCollider && !HasCollider(unified.gameObject))
            {
                this.m_Requirements.Add(Requirement(
                    "This event needs a Collider on this object.",
                    "Add Trigger Collider",
                    () =>
                    {
                        BoxCollider box = Undo.AddComponent<BoxCollider>(unified.gameObject);
                        box.isTrigger = true;
                        this.RefreshRequirements();
                    }
                ));
            }

            Type component = when.RequiresComponent;
            if (component != null && unified.GetComponent(component) == null)
            {
                this.m_Requirements.Add(Requirement(
                    $"This event needs a {ObjectNames.NicifyVariableName(component.Name)} component on this object.",
                    $"Add {ObjectNames.NicifyVariableName(component.Name)}",
                    () =>
                    {
                        if (!component.IsAbstract) Undo.AddComponent(unified.gameObject, component);
                        this.RefreshRequirements();
                    }
                ));
            }
        }

        private static VisualElement Requirement(string message, string button, Action onClick)
        {
            VisualElement box = new VisualElement();
            box.style.marginBottom = 6;
            box.Add(new HelpBox(message, HelpBoxMessageType.Warning));
            box.Add(new Button(onClick) { text = button });
            return box;
        }

        private static bool HasCollider(GameObject gameObject)
        {
            return gameObject.GetComponent<Collider>() != null || gameObject.GetComponent<Collider2D>() != null;
        }

        // ELSE IF: -------------------------------------------------------------------------------

        private void RebuildElseIf()
        {
            if (this.m_ElseIfList == null) return;

            this.serializedObject.Update();
            this.m_ElseIfList.Clear();
            this.m_BuiltElseIfCount = this.m_ElseIf.arraySize;

            for (int i = 0; i < this.m_ElseIf.arraySize; ++i)
            {
                this.m_ElseIfList.Add(this.CreateElseIfItem(i));
            }

            this.m_ElseIfList.Bind(this.serializedObject);
        }

        private VisualElement CreateElseIfItem(int index)
        {
            SerializedProperty item = this.m_ElseIf.GetArrayElementAtIndex(index);

            VisualElement box = new VisualElement();
            box.style.marginBottom = 6;
            box.style.paddingLeft = 6;
            box.style.paddingRight = 4;
            box.style.paddingTop = 4;
            box.style.paddingBottom = 4;
            box.style.backgroundColor = new Color(0.70f, 0.55f, 0.95f, 0.07f);
            SetRadius(box, 4);

            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;

            Label title = new Label($"#{index + 1}");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.minWidth = 24;
            row.Add(title);

            TextField label = new TextField { isDelayed = true };
            label.BindProperty(item.FindPropertyRelative("m_Label"));
            label.style.flexGrow = 1;
            label.tooltip = "Optional name for this branch, shown in Live Debug";
            row.Add(label);

            row.Add(SmallButton("▲", "Move up", () => this.MoveElseIf(index, index - 1), index > 0));
            row.Add(SmallButton("▼", "Move down", () => this.MoveElseIf(index, index + 1),
                index < this.m_ElseIf.arraySize - 1));
            row.Add(SmallButton("✕", "Remove this Else If", () => this.RemoveElseIf(index), true));
            box.Add(row);

            box.Add(new PropertyField(item.FindPropertyRelative("m_Mode"), "Match"));
            box.Add(new PropertyField(item.FindPropertyRelative("m_Conditions")));

            Label then = new Label("THEN");
            then.style.unityFontStyleAndWeight = FontStyle.Bold;
            then.style.color = COLOR_THEN;
            then.style.marginTop = 4;
            box.Add(then);

            box.Add(new PropertyField(item.FindPropertyRelative("m_Instructions")));
            return box;
        }

        private static Button SmallButton(string text, string tooltip, Action onClick, bool enabled)
        {
            Button button = new Button(onClick) { text = text, tooltip = tooltip };
            button.style.width = 22;
            button.style.paddingLeft = 0;
            button.style.paddingRight = 0;
            button.SetEnabled(enabled);
            return button;
        }

        private void AddElseIf()
        {
            this.serializedObject.Update();

            int index = this.m_ElseIf.arraySize;
            this.m_ElseIf.arraySize += 1;

            // A new array element copies the previous one, including references to its conditions
            // and instructions. Clear them so the new branch starts empty and shares nothing.
            SerializedProperty item = this.m_ElseIf.GetArrayElementAtIndex(index);
            item.FindPropertyRelative("m_Label").stringValue = string.Empty;
            item.FindPropertyRelative("m_Mode").enumValueIndex = 0;
            item.FindPropertyRelative("m_Conditions").FindPropertyRelative("m_Conditions").arraySize = 0;
            item.FindPropertyRelative("m_Instructions").FindPropertyRelative("m_Instructions").arraySize = 0;

            this.serializedObject.ApplyModifiedProperties();
            this.RebuildElseIf();
        }

        private void RemoveElseIf(int index)
        {
            this.serializedObject.Update();
            this.m_ElseIf.DeleteArrayElementAtIndex(index);
            this.serializedObject.ApplyModifiedProperties();
            this.RebuildElseIf();
        }

        private void MoveElseIf(int from, int to)
        {
            if (to < 0 || to >= this.m_ElseIf.arraySize) return;

            this.serializedObject.Update();
            this.m_ElseIf.MoveArrayElement(from, to);
            this.serializedObject.ApplyModifiedProperties();
            this.RebuildElseIf();
        }

        // LIVE DEBUG: ----------------------------------------------------------------------------

        private VisualElement CreateDebug()
        {
            Foldout foldout = new Foldout { text = "Live Debug", value = true };
            foldout.style.marginTop = 4;
            foldout.style.borderLeftWidth = 3;
            foldout.style.borderLeftColor = COLOR_DEBUG;
            foldout.style.paddingLeft = 4;

            this.m_DebugBody = new VisualElement();
            this.m_DebugFired = DebugRow(this.m_DebugBody, "Fired");
            this.m_DebugSelf = DebugRow(this.m_DebugBody, "Self");
            this.m_DebugTarget = DebugRow(this.m_DebugBody, "Target");
            this.m_DebugIf = DebugRow(this.m_DebugBody, "If");
            this.m_DebugBranch = DebugRow(this.m_DebugBody, "Branch");
            this.m_DebugInstruction = DebugRow(this.m_DebugBody, "Last instruction");
            this.m_DebugError = DebugRow(this.m_DebugBody, "Error");
            this.m_DebugError.style.color = new Color(1f, 0.45f, 0.4f);

            foldout.Add(this.m_DebugBody);
            return foldout;
        }

        private static Label DebugRow(VisualElement parent, string name)
        {
            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;

            Label key = new Label(name);
            key.style.minWidth = 110;
            key.style.opacity = 0.6f;
            row.Add(key);

            Label value = new Label("—");
            value.style.flexShrink = 1;
            value.style.whiteSpace = WhiteSpace.Normal;
            row.Add(value);

            parent.Add(row);
            return value;
        }

        private void RefreshDebug()
        {
            if (this.m_DebugBody == null) return;
            UnifiedEvent unified = this.target as UnifiedEvent;

            if (!EditorApplication.isPlaying || unified == null)
            {
                this.m_DebugFired.text = "Enter Play mode to see what this event does";
                this.m_DebugSelf.text = "—";
                this.m_DebugTarget.text = "—";
                this.m_DebugIf.text = "—";
                this.m_DebugBranch.text = "—";
                this.m_DebugInstruction.text = "—";
                this.m_DebugError.text = "—";
                return;
            }

            UnifiedEventDebug debug = unified.DebugInfo;

            this.m_DebugFired.text = debug.FireCount == 0
                ? "Not yet"
                : $"{debug.FireCount}× · last at {debug.LastFireTime:0.00}s{(debug.IsRunning ? " · running" : string.Empty)}";

            this.m_DebugSelf.text = Describe(debug.LastSelf);
            this.m_DebugTarget.text = Describe(debug.LastTarget);
            this.m_DebugIf.text = debug.IfResult;
            this.m_DebugBranch.text = debug.Branch;
            this.m_DebugInstruction.text = debug.LastInstruction;
            this.m_DebugError.text = string.IsNullOrEmpty(debug.LastError) ? "None" : debug.LastError;
        }

        private static string Describe(GameObject gameObject)
        {
            return gameObject != null ? gameObject.name : "None";
        }

        // UTILITIES: -----------------------------------------------------------------------------

        private static void SetRadius(VisualElement element, float radius)
        {
            element.style.borderTopLeftRadius = radius;
            element.style.borderTopRightRadius = radius;
            element.style.borderBottomLeftRadius = radius;
            element.style.borderBottomRightRadius = radius;
        }
    }
}
