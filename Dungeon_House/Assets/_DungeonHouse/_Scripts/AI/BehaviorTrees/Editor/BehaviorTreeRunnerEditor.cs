// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>
    /// Behavior Tree Runner inspector: settings, per-AI variable overrides, and in Play mode the
    /// live state (running path, variables, buttons to restart or send events).
    /// </summary>
    [CustomEditor(typeof(BehaviorTreeRunner))]
    public class BehaviorTreeRunnerEditor : UnityEditor.Editor
    {
        private string _eventName = "MyEvent";
        private readonly List<Task> _path = new List<Task>();

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawPropertiesExcluding(serializedObject, "m_Script", "_variableOverrides");
            EditorGUILayout.Space(6);
            DrawOverrides();

            serializedObject.ApplyModifiedProperties();

            var runner = (BehaviorTreeRunner)target;

            if (runner.Tree != null && GUILayout.Button("Open Tree Asset"))
            {
                Selection.activeObject = runner.Tree;
                EditorGUIUtility.PingObject(runner.Tree);
            }

            if (Application.isPlaying)
            {
                EditorGUILayout.Space(8);
                DrawLiveState(runner);
            }
        }

        // ---------- Overrides ----------

        private void DrawOverrides()
        {
            EditorGUILayout.LabelField("Variable Overrides (this AI only)", EditorStyles.boldLabel);

            SerializedProperty list = serializedObject.FindProperty("_variableOverrides");
            var runner = (BehaviorTreeRunner)target;

            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                var variable = element.managedReferenceValue as SharedVariable;

                EditorGUILayout.BeginHorizontal();

                if (variable == null)
                {
                    EditorGUILayout.LabelField("(missing variable type)");
                }
                else
                {
                    EditorGUILayout.LabelField(variable.Name, GUILayout.Width(140));
                    SerializedProperty value = element.FindPropertyRelative("_value");
                    if (value != null)
                        EditorGUILayout.PropertyField(value, GUIContent.none, true);

                    if (runner.Tree != null && runner.Tree.FindVariable(variable.Name) == null)
                        GUILayout.Label(new GUIContent("!", "The tree has no variable with this name."), GUILayout.Width(12));
                }

                if (GUILayout.Button("✕", GUILayout.Width(22)))
                {
                    list.DeleteArrayElementAtIndex(i);
                    EditorGUILayout.EndHorizontal();
                    break;
                }

                EditorGUILayout.EndHorizontal();
            }

            using (new EditorGUI.DisabledScope(runner.Tree == null))
            {
                if (GUILayout.Button(runner.Tree == null ? "+ Add Override (assign a tree first)" : "+ Add Override"))
                    ShowOverrideMenu(runner);
            }
        }

        private void ShowOverrideMenu(BehaviorTreeRunner runner)
        {
            var menu = new GenericMenu();

            foreach (SharedVariable variable in runner.Tree.Variables)
            {
                if (variable == null || string.IsNullOrEmpty(variable.Name))
                    continue;

                bool exists = runner.VariableOverrides.Exists(v => v != null && v.Name == variable.Name);
                if (exists)
                {
                    menu.AddDisabledItem(new GUIContent(variable.Name));
                    continue;
                }

                SharedVariable captured = variable;
                menu.AddItem(new GUIContent($"{variable.Name} ({TaskTypes.VariableTypeLabel(variable.GetType())})"), false, () =>
                {
                    serializedObject.Update();
                    SerializedProperty list = serializedObject.FindProperty("_variableOverrides");
                    list.InsertArrayElementAtIndex(list.arraySize);
                    list.GetArrayElementAtIndex(list.arraySize - 1).managedReferenceValue = captured.CloneVariable();
                    serializedObject.ApplyModifiedProperties();
                });
            }

            if (menu.GetItemCount() == 0)
                menu.AddDisabledItem(new GUIContent("The tree has no variables"));

            menu.ShowAsContext();
        }

        // ---------- Play mode ----------

        private void DrawLiveState(BehaviorTreeRunner runner)
        {
            EditorGUILayout.LabelField("Live", EditorStyles.boldLabel);

            string state = !runner.IsRunning ? "Stopped" : runner.IsPaused ? "Paused" : "Running";
            EditorGUILayout.LabelField("State", $"{state}   ·   last result: {runner.LastResult}   ·   tree time: {runner.TreeTime:0.0} s");

            // Running path, from the entry down to the running leaf
            _path.Clear();
            if (runner.Instance != null)
                FindRunningPath(runner.Instance.Entry, _path);

            EditorGUILayout.LabelField("Running", EditorStyles.miniBoldLabel);
            if (_path.Count <= 1)
            {
                EditorGUILayout.LabelField("   (nothing running)");
            }
            else
            {
                for (int i = 1; i < _path.Count; i++)
                {
                    Task task = _path[i];
                    string summary = task.GetSummary();
                    EditorGUILayout.LabelField(new string(' ', i * 3) + "▸ " + task.DisplayName + (string.IsNullOrEmpty(summary) ? "" : $"   ({summary})"));
                }
            }

            EditorGUILayout.LabelField("Variables", EditorStyles.miniBoldLabel);
            if (runner.Variables.Count == 0)
                EditorGUILayout.LabelField("   (none)");

            foreach (KeyValuePair<string, SharedVariable> pair in runner.Variables)
                EditorGUILayout.LabelField("   " + pair.Key, pair.Value != null ? pair.Value.ToString() : "null");

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Restart"))
                runner.RestartTree();
            if (GUILayout.Button(runner.IsRunning ? "Stop" : "Start"))
            {
                if (runner.IsRunning) runner.StopTree();
                else runner.StartTree();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            _eventName = EditorGUILayout.TextField(_eventName);
            if (GUILayout.Button("Send Event", GUILayout.Width(90)))
                runner.SendEvent(_eventName, 0f, null);
            EditorGUILayout.EndHorizontal();
        }

        private static void FindRunningPath(Task task, List<Task> path)
        {
            if (task == null || !task.IsRunning)
                return;

            path.Add(task);

            if (task is ParentTask parent)
            {
                for (int i = 0; i < parent.Children.Count; i++)
                {
                    if (parent.Children[i] != null && parent.Children[i].IsRunning)
                    {
                        FindRunningPath(parent.Children[i], path);
                        return;
                    }
                }
            }
            else if (task is BehaviorTreeReference)
            {
                // The subtree's tasks aren't children; the inspector shows the reference itself
            }
        }
    }
}
