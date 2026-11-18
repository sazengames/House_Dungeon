// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>Simple list editor for the Global Variables asset.</summary>
    [CustomEditor(typeof(BehaviorGlobalVariables))]
    public class BehaviorGlobalVariablesEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.HelpBox("Variables every behavior tree can use. A tree uses its own variable first if it has one with the same name.", MessageType.None);

            if (target.name != BehaviorGlobalVariables.ResourceName)
                EditorGUILayout.HelpBox($"This asset must be named \"{BehaviorGlobalVariables.ResourceName}\" and be inside a Resources folder to be found.", MessageType.Warning);

            SerializedProperty list = serializedObject.FindProperty("_variables");

            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                var variable = element.managedReferenceValue as SharedVariable;

                EditorGUILayout.BeginHorizontal();
                if (variable != null)
                {
                    SerializedProperty nameProperty = element.FindPropertyRelative("_name");
                    nameProperty.stringValue = EditorGUILayout.TextField(nameProperty.stringValue, GUILayout.Width(140));
                    GUILayout.Label(TaskTypes.VariableTypeLabel(variable.GetType()), EditorStyles.miniLabel, GUILayout.Width(70));

                    SerializedProperty value = element.FindPropertyRelative("_value");
                    if (value != null)
                        EditorGUILayout.PropertyField(value, GUIContent.none, true);
                }
                else
                {
                    EditorGUILayout.LabelField("(missing variable type)");
                }

                if (GUILayout.Button("✕", GUILayout.Width(22)))
                {
                    list.DeleteArrayElementAtIndex(i);
                    EditorGUILayout.EndHorizontal();
                    break;
                }

                EditorGUILayout.EndHorizontal();
            }

            if (GUILayout.Button("+ Add Global Variable"))
            {
                TaskTypes.ShowVariableMenu(type =>
                {
                    serializedObject.Update();
                    SerializedProperty variables = serializedObject.FindProperty("_variables");
                    var variable = (SharedVariable)Activator.CreateInstance(type);
                    variable.Name = "New " + TaskTypes.VariableTypeLabel(type);
                    variables.InsertArrayElementAtIndex(variables.arraySize);
                    variables.GetArrayElementAtIndex(variables.arraySize - 1).managedReferenceValue = variable;
                    serializedObject.ApplyModifiedProperties();
                });
            }

            serializedObject.ApplyModifiedProperties();
        }
    }
}
