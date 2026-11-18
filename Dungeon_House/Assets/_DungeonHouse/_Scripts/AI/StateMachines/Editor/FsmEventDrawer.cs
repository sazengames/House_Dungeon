// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): event name settings get a dropdown of the machine's events.
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.StateMachines.EditorTools
{
    [CustomPropertyDrawer(typeof(FsmEventAttribute))]
    public class FsmEventDrawer : PropertyDrawer
    {
        private const float ButtonWidth = 20f;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.String)
            {
                EditorGUI.PropertyField(position, property, label);
                return;
            }

            EditorGUI.BeginProperty(position, label, property);
            var fieldRect = new Rect(position.x, position.y, position.width - ButtonWidth - 2f, position.height);
            var buttonRect = new Rect(position.xMax - ButtonWidth, position.y, ButtonWidth, EditorGUIUtility.singleLineHeight);

            property.stringValue = EditorGUI.TextField(fieldRect, label, property.stringValue);

            if (GUI.Button(buttonRect, new GUIContent("▾", "Pick one of this machine's events (or type a new name)."), EditorStyles.miniButton))
            {
                FsmGraph graph = GraphOf(property.serializedObject.targetObject);
                var menu = new GenericMenu();
                string current = property.stringValue;
                SerializedObject so = property.serializedObject;
                string path = property.propertyPath;

                void Set(string value)
                {
                    so.Update();
                    SerializedProperty p = so.FindProperty(path);
                    if (p == null)
                        return;
                    p.stringValue = value;
                    so.ApplyModifiedProperties();
                }

                menu.AddItem(new GUIContent("(none)"), string.IsNullOrEmpty(current), () => Set(""));
                menu.AddSeparator("");
                foreach (string e in FsmEditorUtility.AllEvents(graph))
                {
                    string eventName = e;
                    menu.AddItem(new GUIContent(eventName.Replace('/', '∕')), eventName == current, () => Set(eventName));
                }

                menu.DropDown(buttonRect);
            }

            EditorGUI.EndProperty();
        }

        private static FsmGraph GraphOf(Object owner)
        {
            if (owner is StateMachineTemplate template)
                return template.graph;
            if (owner is StateMachineRunner fsm)
                return fsm.Template != null ? fsm.Template.graph : fsm.Graph;
            return null;
        }
    }
}
