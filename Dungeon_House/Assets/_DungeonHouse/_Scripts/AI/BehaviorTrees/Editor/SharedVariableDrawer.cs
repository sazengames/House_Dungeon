// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>
    /// One line for a task setting: the value, or (after clicking the small "V" button) a dropdown
    /// of the tree's variables of the same type, plus the global variables.
    /// </summary>
    [CustomPropertyDrawer(typeof(SharedVariable), true)]
    public class SharedVariableDrawer : PropertyDrawer
    {
        private const float ToggleWidth = 22f;
        private static readonly List<string> Names = new List<string>();
        private static readonly GUIContent VariableOn = new GUIContent("V", "Uses a variable. Click to type a value instead.");
        private static readonly GUIContent VariableOff = new GUIContent("V", "Click to take this value from a variable.");

        /// <summary>
        /// Other systems (e.g. state machines) add the variables an object offers here, so settings on
        /// that object can pick them: given the inspected object, return its variables (or null).
        /// </summary>
        public static readonly List<Func<UnityEngine.Object, IEnumerable<SharedVariable>>> VariableSources =
            new List<Func<UnityEngine.Object, IEnumerable<SharedVariable>>>();

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            SerializedProperty shared = property.FindPropertyRelative("_isShared");
            SerializedProperty value = property.FindPropertyRelative("_value");

            if (shared != null && !shared.boolValue && value != null)
                return Mathf.Max(EditorGUIUtility.singleLineHeight, EditorGUI.GetPropertyHeight(value, true));

            return EditorGUIUtility.singleLineHeight;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            SerializedProperty shared = property.FindPropertyRelative("_isShared");
            SerializedProperty nameProperty = property.FindPropertyRelative("_name");
            SerializedProperty value = property.FindPropertyRelative("_value");

            if (shared == null || nameProperty == null)
            {
                EditorGUI.LabelField(position, label.text, "(not a variable)");
                return;
            }

            EditorGUI.BeginProperty(position, label, property);

            Rect fieldRect = new Rect(position.x, position.y, position.width - ToggleWidth - 2f, position.height);
            Rect toggleRect = new Rect(position.xMax - ToggleWidth, position.y, ToggleWidth, EditorGUIUtility.singleLineHeight);

            if (shared.boolValue)
            {
                DrawVariablePopup(fieldRect, property, nameProperty, label);
            }
            else if (value != null)
            {
                EditorGUI.PropertyField(fieldRect, value, label, true);
            }
            else
            {
                EditorGUI.LabelField(fieldRect, label.text, "(set by code)");
            }

            Color previous = GUI.backgroundColor;
            if (shared.boolValue)
                GUI.backgroundColor = new Color(0.45f, 0.75f, 1f);

            if (GUI.Button(toggleRect, shared.boolValue ? VariableOn : VariableOff, EditorStyles.miniButton))
                shared.boolValue = !shared.boolValue;

            GUI.backgroundColor = previous;

            EditorGUI.EndProperty();
        }

        private void DrawVariablePopup(Rect rect, SerializedProperty property, SerializedProperty nameProperty, GUIContent label)
        {
            Type wanted = GetVariableType(property);
            Names.Clear();
            Names.Add("(None)");

            // The tree's own variables
            if (property.serializedObject.targetObject is BehaviorTreeAsset asset)
            {
                foreach (SharedVariable variable in asset.Variables)
                {
                    if (variable != null && !string.IsNullOrEmpty(variable.Name) && (wanted == null || variable.GetType() == wanted))
                        Names.Add(variable.Name);
                }
            }

            // Variables offered by other systems for this object
            foreach (Func<UnityEngine.Object, IEnumerable<SharedVariable>> source in VariableSources)
            {
                IEnumerable<SharedVariable> offered = source(property.serializedObject.targetObject);
                if (offered == null)
                    continue;

                foreach (SharedVariable variable in offered)
                {
                    if (variable != null && !string.IsNullOrEmpty(variable.Name) && (wanted == null || variable.GetType() == wanted) && !Names.Contains(variable.Name))
                        Names.Add(variable.Name);
                }
            }

            // Globals
            var globals = Resources.Load<BehaviorGlobalVariables>(BehaviorGlobalVariables.ResourceName);
            if (globals != null)
            {
                foreach (SharedVariable variable in globals.Variables)
                {
                    if (variable != null && !string.IsNullOrEmpty(variable.Name) && (wanted == null || variable.GetType() == wanted) && !Names.Contains(variable.Name))
                        Names.Add(variable.Name);
                }
            }

            string current = nameProperty.stringValue;
            int index = Names.IndexOf(current);

            if (index < 0)
            {
                if (string.IsNullOrEmpty(current))
                {
                    index = 0;
                }
                else
                {
                    // Keep showing a name that no longer exists, so it's obvious
                    Names.Add(current + " (missing)");
                    index = Names.Count - 1;
                }
            }

            int picked = EditorGUI.Popup(rect, label.text, index, Names.ToArray());
            if (picked != index)
                nameProperty.stringValue = picked == 0 ? "" : Names[picked].Replace(" (missing)", "");
        }

        private Type GetVariableType(SerializedProperty property)
        {
            Type type = fieldInfo != null ? fieldInfo.FieldType : null;

            if (type != null && type.IsGenericType && type.GetGenericArguments().Length == 1)
                type = type.GetGenericArguments()[0]; // List<SharedFloat>

            if (type != null && type.IsArray)
                type = type.GetElementType();

            return type != null && typeof(SharedVariable).IsAssignableFrom(type) && !type.IsAbstract ? type : null;
        }
    }
}
