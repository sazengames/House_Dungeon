// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): inspector for StateMachineRunner. Live view in Play mode; a readable
// overview of states, actions and transitions in Edit mode (until the visual graph editor arrives).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.StateMachines.EditorTools
{
    [CustomEditor(typeof(StateMachineRunner))]
    public class StateMachineRunnerEditor : Editor
    {
        private static bool _showRaw;
        private string _eventToSend = "";

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            var fsm = (StateMachineRunner)target;

            if (GUILayout.Button("Open State Machine Editor", GUILayout.Height(26)))
                FsmEditorWindow.Open(fsm);
            EditorGUILayout.Space(2);

            if (Application.isPlaying)
                DrawLive(fsm);

            DrawOverview(fsm);

            EditorGUILayout.Space(6);
            _showRaw = EditorGUILayout.Foldout(_showRaw, "Settings & raw machine data", true);
            if (_showRaw)
            {
                EditorGUI.indentLevel++;
                DrawDefaultInspector();
                EditorGUI.indentLevel--;
            }
        }

        // ---------- Play mode ----------

        private void DrawLive(StateMachineRunner fsm)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var big = new GUIStyle(EditorStyles.boldLabel) { fontSize = 15 };
                EditorGUILayout.LabelField(fsm.IsRunning ? $"▶  {fsm.CurrentStateName}" : "■  Not running", big, GUILayout.Height(22));
                if (fsm.IsRunning)
                {
                    EditorGUILayout.LabelField("Time in state", $"{fsm.TimeInState:0.0} s");
                    EditorGUILayout.LabelField("Previous", fsm.PreviousState != null ? fsm.PreviousState.name : "-");
                    EditorGUILayout.LabelField("Last event", string.IsNullOrEmpty(fsm.LastEvent.Name) ? "-" : fsm.LastEvent.Name);

                    FsmState state = fsm.CurrentState;
                    if (state != null)
                    {
                        foreach (FsmAction action in state.actions)
                        {
                            if (action == null)
                                continue;
                            string mark = !action.IsStarted ? "○" : action.IsFinished ? "✓" : "●";
                            EditorGUILayout.LabelField($"   {mark} {action.DisplayName}", Summary(action), EditorStyles.miniLabel);
                        }
                    }
                }

                EditorGUILayout.Space(2);
                using (new EditorGUILayout.HorizontalScope())
                {
                    _eventToSend = EditorGUILayout.TextField(_eventToSend);
                    if (GUILayout.Button("Send Event", GUILayout.Width(90)) && !string.IsNullOrEmpty(_eventToSend))
                        fsm.SendEvent(_eventToSend);
                }

                // One-click buttons for the events this machine uses
                List<string> events = UsedEvents(fsm.RunningGraph);
                if (events.Count > 0)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        int column = 0;
                        foreach (string e in events)
                        {
                            if (GUILayout.Button(e, EditorStyles.miniButton))
                                fsm.SendEvent(e);
                            if (++column % 4 == 0)
                            {
                                EditorGUILayout.EndHorizontal();
                                EditorGUILayout.BeginHorizontal();
                            }
                        }
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(fsm.IsRunning ? "Restart" : "Start", EditorStyles.miniButtonLeft))
                        fsm.RestartMachine();
                    if (GUILayout.Button("Stop", EditorStyles.miniButtonRight))
                        fsm.StopMachine();
                }

                if (fsm.History.Count > 0)
                    EditorGUILayout.LabelField("History", string.Join("  →  ", fsm.History.Skip(Math.Max(0, fsm.History.Count - 6))), EditorStyles.wordWrappedMiniLabel);
            }
        }

        // ---------- Overview ----------

        private void DrawOverview(StateMachineRunner fsm)
        {
            FsmGraph graph = Application.isPlaying ? fsm.RunningGraph : (fsm.Template != null ? fsm.Template.graph : fsm.Graph);
            if (graph == null)
                return;

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(fsm.Template != null ? $"States (from template '{fsm.Template.name}')" : "States", EditorStyles.boldLabel);
            if (!string.IsNullOrEmpty(graph.description))
                EditorGUILayout.LabelField(graph.description, EditorStyles.wordWrappedMiniLabel);

            if (graph.states.Count == 0)
            {
                EditorGUILayout.HelpBox("No states yet. Try Tools > Demon Incursion > AI > State Machines > Create Example Door.", MessageType.Info);
                return;
            }

            foreach (FsmState state in graph.states)
            {
                if (state == null)
                    continue;

                bool isCurrent = Application.isPlaying && fsm.CurrentState == state;
                bool isStart = graph.startState == state.Id;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    var title = new GUIStyle(EditorStyles.boldLabel);
                    if (isCurrent)
                        title.normal.textColor = new Color(0.35f, 0.85f, 0.4f);
                    EditorGUILayout.LabelField((isStart ? "★ " : "") + state.name + (state.sequence ? "   (in sequence)" : ""), title);

                    foreach (FsmAction action in state.actions)
                    {
                        if (action == null)
                            continue;
                        string mode = action.Mode == UpdateMode.Once ? "" : $"  [{ObjectNames.NicifyVariableName(action.Mode.ToString())}]";
                        EditorGUILayout.LabelField($"   {action.DisplayName}{mode}", Summary(action), EditorStyles.miniLabel);
                    }

                    foreach (FsmTransition t in state.transitions)
                    {
                        if (t == null)
                            continue;
                        FsmState to = graph.FindState(t.targetState);
                        EditorGUILayout.LabelField($"   {t.eventName}", "→ " + (to != null ? to.name : "(nothing)"), EditorStyles.miniBoldLabel);
                    }

                    if (!Application.isPlaying && fsm.Template == null && GUILayout.Button("+ Add Action", EditorStyles.miniButton, GUILayout.Width(90)))
                        ShowAddActionMenu(fsm, state);
                }
            }

            if (graph.globalTransitions.Count > 0)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("From any state", EditorStyles.boldLabel);
                    foreach (FsmTransition t in graph.globalTransitions)
                    {
                        FsmState to = t != null ? graph.FindState(t.targetState) : null;
                        if (t != null)
                            EditorGUILayout.LabelField($"   {t.eventName}", "→ " + (to != null ? to.name : "(nothing)"), EditorStyles.miniBoldLabel);
                    }
                }
            }
        }

        private static string Summary(FsmAction action)
        {
            try { return action.GetSummary() ?? ""; }
            catch { return ""; }
        }

        private static List<string> UsedEvents(FsmGraph graph)
        {
            var result = new List<string>();
            if (graph == null)
                return result;

            void Add(string e)
            {
                if (!string.IsNullOrEmpty(e) && e != FsmEvents.Finished && !result.Contains(e))
                    result.Add(e);
            }

            foreach (string e in graph.events) Add(e);
            foreach (FsmTransition t in graph.globalTransitions) if (t != null) Add(t.eventName);
            foreach (FsmState s in graph.states)
                if (s != null)
                    foreach (FsmTransition t in s.transitions)
                        if (t != null) Add(t.eventName);
            return result;
        }

        // ---------- Adding actions (a stopgap until the graph editor) ----------

        private void ShowAddActionMenu(StateMachineRunner fsm, FsmState state)
        {
            var menu = new GenericMenu();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<FsmAction>()
                         .Where(t => !t.IsAbstract && !t.IsGenericType && t.GetCustomAttribute<HideInActionMenuAttribute>() == null)
                         .OrderBy(t => t.GetCustomAttribute<ActionCategoryAttribute>()?.Category ?? "Other")
                         .ThenBy(t => t.Name))
            {
                string category = type.GetCustomAttribute<ActionCategoryAttribute>()?.Category ?? "Other";
                string name = type.Name.EndsWith("Action") && type.Name.Length > 6 ? type.Name.Substring(0, type.Name.Length - 6) : type.Name;
                Type captured = type;
                menu.AddItem(new GUIContent($"{category}/{ObjectNames.NicifyVariableName(name)}"), false, () =>
                {
                    Undo.RecordObject(fsm, "Add Action");
                    state.actions.Add((FsmAction)Activator.CreateInstance(captured));
                    EditorUtility.SetDirty(fsm);
                    _showRaw = true;
                });
            }

            menu.ShowAsContext();
        }
    }
}
