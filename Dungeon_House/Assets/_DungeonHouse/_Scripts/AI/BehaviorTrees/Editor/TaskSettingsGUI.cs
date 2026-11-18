// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Serialization;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>
    /// Shared IMGUI drawing for task settings and tree variables, used by the asset inspector
    /// and the graph editor's side panel.
    /// </summary>
    public static class TaskSettingsGUI
    {
        // ======================================================================
        // Finding a task's SerializedProperty
        // ======================================================================

        /// <summary>The SerializedProperty holding <paramref name="task"/> inside the asset (null if not found).</summary>
        public static SerializedProperty FindTaskProperty(SerializedObject serializedObject, object task)
        {
            if (serializedObject == null || task == null)
                return null;

            long id = ManagedReferenceUtility.GetManagedReferenceIdForObject(serializedObject.targetObject, task);
            if (id == ManagedReferenceUtility.RefIdNull || id == ManagedReferenceUtility.RefIdUnknown)
                return null;

            SerializedProperty iterator = serializedObject.GetIterator();
            while (iterator.Next(true))
            {
                if (iterator.propertyType == SerializedPropertyType.ManagedReference && iterator.managedReferenceId == id)
                    return iterator.Copy();
            }

            return null;
        }

        // ======================================================================
        // Task settings
        // ======================================================================

        /// <summary>Draws every visible setting of a task (not its children).</summary>
        public static void DrawTaskSettings(SerializedObject serializedObject, SerializedProperty taskProperty)
        {
            // Connected tasks live inside their parent's hidden children list, and Unity treats everything
            // under a [HideInInspector] field as hidden too. So visibility is decided here from the task's
            // own fields (by reflection), not by NextVisible.
            Type taskType = taskProperty.managedReferenceValue?.GetType();
            if (taskType == null)
                return;

            if (taskProperty.managedReferenceValue is WeightedRandomSelector weighted)
                DrawChildWeights(serializedObject, taskProperty, weighted);

            SerializedProperty iterator = taskProperty.Copy();
            SerializedProperty end = taskProperty.GetEndProperty(true);
            bool enterChildren = true;

            while (iterator.Next(enterChildren) && !SerializedProperty.EqualContents(iterator, end))
            {
                enterChildren = false;

                if (iterator.name == "_children" || iterator.name == "_disabled")
                    continue;

                // Drawn per child below, labelled with the child's name and chance
                if (iterator.name == "weights" && taskProperty.managedReferenceValue is WeightedRandomSelector)
                    continue;

                FieldInfo field = FindField(taskType, iterator.name);
                if (field == null || field.IsDefined(typeof(HideInInspector), true))
                    continue;

                if (iterator.propertyType == SerializedPropertyType.ManagedReference)
                    DrawManagedReferenceField(serializedObject, iterator);
                else if (IsManagedReferenceList(serializedObject, iterator, out Type elementType))
                    DrawManagedReferenceList(serializedObject, iterator, elementType);
                else
                    EditorGUILayout.PropertyField(iterator, true);
            }
        }

        /// <summary>Weighted Random Selector: one weight per connected child, with its name and chance.</summary>
        private static void DrawChildWeights(SerializedObject serializedObject, SerializedProperty taskProperty, WeightedRandomSelector selector)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Odds (weight per child)", EditorStyles.boldLabel);

            if (selector.Children.Count == 0)
            {
                EditorGUILayout.HelpBox("Connect children to give them odds.", MessageType.None);
                return;
            }

            // Children added, removed or replaced: bring the weight list in line (new children get weight 1)
            if (!selector.WeightsMatchChildren())
            {
                Undo.RecordObject(serializedObject.targetObject, "Sync Weights");
                selector.SyncWeights();
                EditorUtility.SetDirty(serializedObject.targetObject);
                serializedObject.Update();
                GUIUtility.ExitGUI();
            }

            SerializedProperty list = taskProperty.FindPropertyRelative("weights");
            if (list == null)
                return;

            // Children run left to right; weights are stored by child ID, so show them in child order
            for (int c = 0; c < selector.Children.Count; c++)
            {
                Task child = selector.Children[c];
                int index = selector.weights.IndexOf(selector.GetWeightSetting(child));
                if (index < 0 || index >= list.arraySize)
                {
                    // Keep one row per child so IMGUI's Layout and Repaint passes match
                    EditorGUILayout.LabelField(child.DisplayName, "updating…");
                    continue;
                }

                string chance = child.Disabled ? "disabled" : $"{selector.GetChance(child) * 100f:0.#}%";
                EditorGUILayout.PropertyField(list.GetArrayElementAtIndex(index), new GUIContent($"{child.DisplayName}  ({chance})"), true);
            }

            EditorGUILayout.LabelField("A weight of 0 means never. Use the V button to drive a weight from a variable.", EditorStyles.wordWrappedMiniLabel);
        }

        private static FieldInfo FindField(Type type, string fieldName)
        {
            for (Type current = type; current != null && current != typeof(object); current = current.BaseType)
            {
                FieldInfo field = current.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field;
            }

            return null;
        }

        private static void DrawManagedReferenceField(SerializedObject serializedObject, SerializedProperty property)
        {
            FieldInfo field = GetFieldInfo(serializedObject, property);
            Type baseType = field != null ? field.FieldType : typeof(Task);
            object value = property.managedReferenceValue;

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PrefixLabel(property.displayName);

            string current = value != null ? TaskTypes.Nicify(value.GetType()) : "(none)";
            if (GUILayout.Button(current, EditorStyles.popup))
            {
                string path = property.propertyPath;
                TaskTypes.ShowTaskMenu(baseType, type =>
                {
                    serializedObject.Update();
                    SerializedProperty target = serializedObject.FindProperty(path);
                    if (target == null)
                        return;
                    target.managedReferenceValue = Activator.CreateInstance(type);
                    serializedObject.ApplyModifiedProperties();
                });
            }

            bool cleared = value != null && GUILayout.Button("✕", GUILayout.Width(22));
            EditorGUILayout.EndHorizontal();

            if (cleared)
            {
                property.managedReferenceValue = null;
                return;
            }

            if (value != null)
            {
                EditorGUI.indentLevel++;
                DrawTaskSettings(serializedObject, property);
                EditorGUI.indentLevel--;
            }
        }

        private static void DrawManagedReferenceList(SerializedObject serializedObject, SerializedProperty list, Type elementType)
        {
            EditorGUILayout.LabelField(list.displayName, EditorStyles.boldLabel);
            EditorGUI.indentLevel++;

            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                object value = element.managedReferenceValue;

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"{i + 1}. {(value is Task task ? task.DisplayName : "(none)")}", EditorStyles.miniBoldLabel);
                bool removed = GUILayout.Button("✕", GUILayout.Width(22));
                EditorGUILayout.EndHorizontal();

                if (removed)
                {
                    list.DeleteArrayElementAtIndex(i);
                    break;
                }

                if (value != null)
                {
                    EditorGUI.indentLevel++;
                    DrawTaskSettings(serializedObject, element);
                    EditorGUI.indentLevel--;
                }
            }

            if (GUILayout.Button("+ Add", EditorStyles.miniButton))
            {
                string path = list.propertyPath;
                TaskTypes.ShowTaskMenu(elementType, type =>
                {
                    serializedObject.Update();
                    SerializedProperty target = serializedObject.FindProperty(path);
                    if (target == null)
                        return;
                    target.InsertArrayElementAtIndex(target.arraySize);
                    target.GetArrayElementAtIndex(target.arraySize - 1).managedReferenceValue = Activator.CreateInstance(type);
                    serializedObject.ApplyModifiedProperties();
                });
            }

            EditorGUI.indentLevel--;
        }

        /// <summary>True for a [SerializeReference] List of tasks (e.g. Stacked Action's actions).</summary>
        private static bool IsManagedReferenceList(SerializedObject serializedObject, SerializedProperty property, out Type elementType)
        {
            elementType = null;
            if (property.propertyType != SerializedPropertyType.Generic || !property.isArray)
                return false;

            FieldInfo field = GetFieldInfo(serializedObject, property);
            if (field == null || field.GetCustomAttribute<SerializeReference>() == null || !typeof(IList).IsAssignableFrom(field.FieldType))
                return false;

            Type fieldType = field.FieldType;
            elementType = fieldType.IsArray ? fieldType.GetElementType()
                : fieldType.IsGenericType ? fieldType.GetGenericArguments()[0]
                : typeof(Task);

            return typeof(Task).IsAssignableFrom(elementType);
        }

        /// <summary>The C# field behind a property inside a task (looks at the task object that owns it).</summary>
        private static FieldInfo GetFieldInfo(SerializedObject serializedObject, SerializedProperty property)
        {
            string path = property.propertyPath;
            int dot = path.LastIndexOf('.');
            if (dot <= 0)
                return null;

            SerializedProperty parent = serializedObject.FindProperty(path.Substring(0, dot));
            object owner = parent != null && parent.propertyType == SerializedPropertyType.ManagedReference ? parent.managedReferenceValue : null;
            if (owner == null)
                return null;

            for (Type type = owner.GetType(); type != null; type = type.BaseType)
            {
                FieldInfo field = type.GetField(property.name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field;
            }

            return null;
        }

        // ======================================================================
        // Variables
        // ======================================================================

        /// <summary>Draws a variables list (name, type, value, remove) with an Add button.</summary>
        public static void DrawVariables(SerializedObject serializedObject, string listPropertyName, Func<string, bool> nameExists)
        {
            SerializedProperty list = serializedObject.FindProperty(listPropertyName);
            if (list == null)
                return;

            if (list.arraySize == 0)
                EditorGUILayout.HelpBox("No variables yet. Variables let tasks share values (a target, a position, a timer). Each AI's Behavior Tree Runner can override them.", MessageType.None);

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
                    SerializedProperty nameProperty = element.FindPropertyRelative("_name");
                    nameProperty.stringValue = EditorGUILayout.TextField(nameProperty.stringValue, GUILayout.Width(130));
                    GUILayout.Label(TaskTypes.VariableTypeLabel(variable.GetType()), EditorStyles.miniLabel, GUILayout.Width(66));

                    SerializedProperty value = element.FindPropertyRelative("_value");
                    if (value != null)
                        EditorGUILayout.PropertyField(value, GUIContent.none, true);
                    else
                        GUILayout.FlexibleSpace();
                }

                bool removed = GUILayout.Button("✕", GUILayout.Width(22));
                EditorGUILayout.EndHorizontal();

                if (removed)
                {
                    list.DeleteArrayElementAtIndex(i);
                    break;
                }
            }

            if (GUILayout.Button("+ Add Variable"))
            {
                TaskTypes.ShowVariableMenu(type =>
                {
                    serializedObject.Update();
                    SerializedProperty variables = serializedObject.FindProperty(listPropertyName);

                    string baseName = "New " + TaskTypes.VariableTypeLabel(type);
                    string candidate = baseName;
                    int n = 1;
                    while (nameExists != null && nameExists(candidate))
                        candidate = $"{baseName} {++n}";

                    var variable = (SharedVariable)Activator.CreateInstance(type);
                    variable.Name = candidate;
                    variables.InsertArrayElementAtIndex(variables.arraySize);
                    variables.GetArrayElementAtIndex(variables.arraySize - 1).managedReferenceValue = variable;
                    serializedObject.ApplyModifiedProperties();
                });
            }
        }
    }
}
