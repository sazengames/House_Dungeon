using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace SmartSignals.EditorTools
{
    /// <summary>Shows only the value field that matches the chosen kind.</summary>
    [CustomPropertyDrawer(typeof(SignalContribution))]
    public class SignalContributionDrawer : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            VisualElement root = new VisualElement();
            root.style.marginBottom = 4;

            SerializedProperty kind = property.FindPropertyRelative("m_Kind");

            root.Add(new PropertyField(property.FindPropertyRelative("m_Signal")));
            root.Add(new PropertyField(property.FindPropertyRelative("m_Key")));
            PropertyField kindField = new PropertyField(kind, "Answers With");
            root.Add(kindField);

            VisualElement value = new VisualElement();
            root.Add(value);

            void Refresh()
            {
                value.Clear();
                string field = kind.enumValueIndex switch
                {
                    0 => "m_Number",
                    1 => "m_Bool",
                    2 => "m_Text",
                    _ => "m_Object"
                };

                PropertyField valueField = new PropertyField(property.FindPropertyRelative(field), "Value");
                value.Add(valueField);
                valueField.Bind(property.serializedObject);
            }

            Refresh();
            kindField.RegisterValueChangeCallback(_ => Refresh());
            return root;
        }
    }
}
