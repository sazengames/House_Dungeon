// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>
    /// Outline editor for a behavior tree asset: variables, then the tree as nested, editable boxes.
    /// Add, remove, reorder, disable and set up tasks here. (The node graph editor will open the
    /// same asset; this outline stays available as a quick view.)
    /// </summary>
    [CustomEditor(typeof(BehaviorTreeAsset))]
    public class BehaviorTreeAssetEditor : UnityEditor.Editor
    {
        private static readonly Dictionary<string, bool> Expanded = new Dictionary<string, bool>();

        private GUIStyle _headerStyle;
        private GUIStyle _summaryStyle;
        private GUIStyle _boxStyle;
        private bool _variablesOpen = true;
        private bool _treeOpen = true;

        private static readonly Color CompositeColor = new Color(0.35f, 0.55f, 0.95f);
        private static readonly Color DecoratorColor = new Color(0.65f, 0.45f, 0.95f);
        private static readonly Color ConditionalColor = new Color(0.95f, 0.75f, 0.25f);
        private static readonly Color ActionColor = new Color(0.35f, 0.8f, 0.45f);
        private static readonly Color EntryColor = new Color(0.6f, 0.6f, 0.65f);

        public override void OnInspectorGUI()
        {
            InitStyles();
            serializedObject.Update();

            if (GUILayout.Button("Open Graph Editor", GUILayout.Height(28)))
                BehaviorTreeWindow.Open((BehaviorTreeAsset)target);
            EditorGUILayout.Space(4);

            EditorGUILayout.PropertyField(serializedObject.FindProperty("_description"));
            EditorGUILayout.Space(6);

            DrawVariables();
            EditorGUILayout.Space(6);
            DrawTree();

            serializedObject.ApplyModifiedProperties();
        }

        private void InitStyles()
        {
            if (_headerStyle != null)
                return;

            _headerStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 12 };
            _summaryStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            _boxStyle = new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(6, 6, 4, 6) };
        }

        // ======================================================================
        // Variables
        // ======================================================================

        private void DrawVariables()
        {
            _variablesOpen = EditorGUILayout.BeginFoldoutHeaderGroup(_variablesOpen, "Variables");
            if (_variablesOpen)
            {
                var asset = (BehaviorTreeAsset)target;
                TaskSettingsGUI.DrawVariables(serializedObject, "_variables", n => asset.FindVariable(n) != null);
            }

            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        // ======================================================================
        // Tree
        // ======================================================================

        private void DrawTree()
        {
            _treeOpen = EditorGUILayout.BeginFoldoutHeaderGroup(_treeOpen, "Tree");
            if (_treeOpen)
            {
                EditorGUILayout.HelpBox(
                    "Children run in order from top to bottom (left to right in the graph). " +
                    "Composites (blue) run several children, decorators (purple) change one child, conditionals (yellow) check things, actions (green) do things.",
                    MessageType.None);

                SerializedProperty entry = serializedObject.FindProperty("_entry");
                if (entry != null && entry.managedReferenceValue != null)
                    DrawTask(entry, null, -1, 0);

                SerializedProperty detached = serializedObject.FindProperty("_detached");
                if (detached != null && detached.arraySize > 0)
                    EditorGUILayout.HelpBox($"{detached.arraySize} unconnected task(s) in the graph (they don't run).", MessageType.Info);
            }

            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        /// <summary>Draws one task box (and its children). Returns true if the tree structure changed.</summary>
        private bool DrawTask(SerializedProperty taskProperty, SerializedProperty parentChildren, int index, int depth)
        {
            var task = taskProperty.managedReferenceValue as Task;

            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(depth * 14f);
            EditorGUILayout.BeginVertical();

            if (task == null)
            {
                EditorGUILayout.BeginHorizontal(_boxStyle);
                EditorGUILayout.LabelField("(missing task: its script was renamed or deleted)");
                bool removed = parentChildren != null && GUILayout.Button("✕", GUILayout.Width(22));
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                EditorGUILayout.EndHorizontal();

                if (removed)
                {
                    parentChildren.DeleteArrayElementAtIndex(index);
                    serializedObject.ApplyModifiedProperties();
                    GUIUtility.ExitGUI();
                }

                return false;
            }

            bool isEntry = task is EntryTask;
            if (!Expanded.TryGetValue(task.Id, out bool open))
                open = true;

            Color previousColor = GUI.backgroundColor;
            GUI.backgroundColor = task.Disabled ? Color.gray : KindColor(task);
            EditorGUILayout.BeginVertical(_boxStyle);
            GUI.backgroundColor = previousColor;

            // ---- Header ----
            EditorGUILayout.BeginHorizontal();
            open = EditorGUILayout.Foldout(open, GUIContent.none, true);
            Expanded[task.Id] = open;

            string title = (index >= 0 ? $"{index + 1}. " : "") + (isEntry ? "Entry" : task.DisplayName) + (task.Disabled ? "  (disabled)" : "");
            GUILayout.Label(new GUIContent(title, TaskTypes.GetDescription(task.GetType())), _headerStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label(task.GetSummary(), _summaryStyle);

            bool changed = false;
            if (!isEntry && parentChildren != null)
            {
                SerializedProperty disabled = taskProperty.FindPropertyRelative("_disabled");
                disabled.boolValue = GUILayout.Toggle(!disabled.boolValue, new GUIContent("", "Enabled"), GUILayout.Width(16)) == false;

                using (new EditorGUI.DisabledScope(index <= 0))
                {
                    if (GUILayout.Button(new GUIContent("▲", "Run earlier"), EditorStyles.miniButtonLeft, GUILayout.Width(22)))
                    {
                        parentChildren.MoveArrayElement(index, index - 1);
                        changed = true;
                    }
                }

                using (new EditorGUI.DisabledScope(index >= parentChildren.arraySize - 1))
                {
                    if (GUILayout.Button(new GUIContent("▼", "Run later"), EditorStyles.miniButtonMid, GUILayout.Width(22)))
                    {
                        parentChildren.MoveArrayElement(index, index + 1);
                        changed = true;
                    }
                }

                if (!changed && GUILayout.Button(new GUIContent("✕", "Remove (with its children)"), EditorStyles.miniButtonRight, GUILayout.Width(22)))
                {
                    bool hasChildren = task is ParentTask parentTask && parentTask.Children.Count > 0;
                    if (!hasChildren || EditorUtility.DisplayDialog("Remove task", $"Remove '{task.DisplayName}' and everything under it?", "Remove", "Cancel"))
                    {
                        parentChildren.DeleteArrayElementAtIndex(index);
                        changed = true;
                    }
                }
            }

            EditorGUILayout.EndHorizontal();

            if (changed)
            {
                EditorGUILayout.EndVertical();
                EditorGUILayout.EndVertical();
                EditorGUILayout.EndHorizontal();
                serializedObject.ApplyModifiedProperties();
                GUIUtility.ExitGUI();
                return true;
            }

            // ---- Settings ----
            if (open)
            {
                if (!isEntry)
                    DrawTaskSettings(taskProperty);

                // ---- Children ----
                if (task is ParentTask parent)
                {
                    SerializedProperty children = taskProperty.FindPropertyRelative("_children");
                    for (int i = 0; i < children.arraySize; i++)
                    {
                        if (DrawTask(children.GetArrayElementAtIndex(i), children, i, depth + 1))
                            break;
                    }

                    if (children.arraySize < parent.MaxChildren)
                    {
                        EditorGUILayout.BeginHorizontal();
                        GUILayout.Space((depth + 1) * 14f);
                        if (GUILayout.Button(isEntry ? "+ Add First Task" : "+ Add Child", EditorStyles.miniButton))
                        {
                            string path = children.propertyPath;
                            TaskTypes.ShowTaskMenu(null, type => AddChild(path, type));
                        }
                        EditorGUILayout.EndHorizontal();
                    }
                }
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
            return false;
        }

        private void DrawTaskSettings(SerializedProperty taskProperty)
        {
            EditorGUI.indentLevel++;
            TaskSettingsGUI.DrawTaskSettings(serializedObject, taskProperty);
            EditorGUI.indentLevel--;
        }

        // ---- Structure changes (from menus, so they re-find their property by path) ----

        private void AddChild(string childrenPath, Type type)
        {
            serializedObject.Update();
            SerializedProperty children = serializedObject.FindProperty(childrenPath);
            if (children == null)
                return;

            var task = (Task)Activator.CreateInstance(type);
            children.InsertArrayElementAtIndex(children.arraySize);
            children.GetArrayElementAtIndex(children.arraySize - 1).managedReferenceValue = task;
            serializedObject.ApplyModifiedProperties();
            Expanded[task.Id] = true;
        }



        private static Color KindColor(Task task)
        {
            if (task is EntryTask) return EntryColor;
            if (task is CompositeTask) return CompositeColor;
            if (task is DecoratorTask) return DecoratorColor;
            if (task is ConditionalTask) return ConditionalColor;
            return ActionColor;
        }
    }
}
