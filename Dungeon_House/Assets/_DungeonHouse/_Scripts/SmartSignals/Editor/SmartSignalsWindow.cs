using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SmartSignals.EditorTools
{
    /// <summary>
    /// Shows every Smart Signal while the game runs: stored value, contributions, live
    /// contributors and when it last changed. Tools › Game Creator › Smart Signals.
    /// </summary>
    public class SmartSignalsWindow : EditorWindow
    {
        private Vector2 m_Scroll;
        private string m_Filter = string.Empty;
        private readonly List<SignalEntry> m_Buffer = new List<SignalEntry>();

        [MenuItem("Tools/Game Creator/Smart Signals", priority = 101)]
        private static void Open()
        {
            SmartSignalsWindow window = GetWindow<SmartSignalsWindow>();
            window.titleContent = new GUIContent("Smart Signals");
            window.Show();
        }

        private void OnInspectorUpdate()
        {
            if (EditorApplication.isPlaying) this.Repaint();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("Filter", GUILayout.Width(40));
                this.m_Filter = EditorGUILayout.TextField(this.m_Filter, EditorStyles.toolbarSearchField);
            }

            if (!EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter Play mode to see live signals.", MessageType.Info);
                return;
            }

            this.m_Scroll = EditorGUILayout.BeginScrollView(this.m_Scroll);
            int shown = 0;

            foreach (SignalHub.Channel channel in SignalHub.AllChannels)
            {
                string label = string.IsNullOrEmpty(channel.Label) ? channel.Name.ToString() : channel.Label;
                if (!string.IsNullOrEmpty(this.m_Filter) &&
                    label.IndexOf(this.m_Filter, System.StringComparison.OrdinalIgnoreCase) < 0) continue;

                shown += 1;
                this.DrawChannel(channel, label);
            }

            if (shown == 0) EditorGUILayout.HelpBox("No signals yet.", MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        private void DrawChannel(SignalHub.Channel channel, string label)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                float age = channel.LastChangeTime < 0f ? -1f : Time.unscaledTime - channel.LastChangeTime;
                Color previous = GUI.color;
                if (age >= 0f && age < 0.5f) GUI.color = new Color(1f, 0.9f, 0.4f);

                EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
                GUI.color = previous;

                EditorGUILayout.LabelField("Stored", channel.HasStored ? Describe(channel.Stored) : "—");

                SignalHub.Collect(channel.Name, false, this.m_Buffer);
                EditorGUILayout.LabelField("Contributions",
                    $"{channel.Contributions.Count} set · {channel.Providers.Count} live");

                EditorGUI.indentLevel += 1;
                foreach (SignalEntry entry in this.m_Buffer)
                {
                    string owner = entry.Owner != null ? entry.Owner.name : "—";
                    if (!string.IsNullOrEmpty(entry.Key)) owner += $" · {entry.Key}";
                    EditorGUILayout.LabelField(owner, Describe(entry.Value));
                }
                EditorGUI.indentLevel -= 1;

                string changed = age < 0f ? "never" : $"{age:0.0}s ago";
                string by = channel.LastInvoker != null ? $" by {channel.LastInvoker.name}" : string.Empty;
                EditorGUILayout.LabelField("Last change", changed + by);
            }
        }

        private static string Describe(object value)
        {
            switch (value)
            {
                case null: return "None";
                case UnityEngine.Object unityObject: return unityObject != null ? unityObject.name : "None (destroyed)";
                default: return SignalValue.ToText(value);
            }
        }
    }
}
