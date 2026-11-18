// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): editor helpers shared by the graph window and inspectors.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DemonIncursion.BehaviorTrees;
using DemonIncursion.BehaviorTrees.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DemonIncursion.StateMachines.EditorTools
{
    /// <summary>
    /// What the editor is showing: the object that stores a graph (a StateMachineRunner, a template asset, or in
    /// Play mode an object's running copy of its template), the graph itself, and its serialized path.
    /// </summary>
    public sealed class FsmTarget
    {
        public UnityEngine.Object Owner { get; private set; }
        public FsmGraph Graph { get; private set; }
        public string GraphPath { get; private set; }

        /// <summary>The component, when the graph belongs to (or runs on) a scene object.</summary>
        public StateMachineRunner Fsm { get; private set; }

        public bool IsValid => Owner != null && Graph != null;
        public bool IsRunningCopy { get; private set; }

        /// <summary>For a sub-machine: the machine it's inside (null at the top).</summary>
        public FsmTarget Parent { get; private set; }
        public bool IsSub => Parent != null;

        /// <summary>For a sub-machine: the Run Sub Machine action that holds it.</summary>
        public RunSubMachine SubAction { get; private set; }

        /// <summary>"Door ▸ Opening ▸ Sub Machine".</summary>
        public string Breadcrumb { get; private set; }

        /// <summary>
        /// The inline sub-machine of a state's Run Sub Machine action (null if the state or action is gone).
        /// In Play mode <see cref="Fsm"/> is the running sub-machine, so it can be watched live.
        /// </summary>
        public static FsmTarget ForSub(FsmTarget parent, string stateId, int actionIndex)
        {
            if (parent == null || !parent.IsValid)
                return null;

            FsmState state = parent.Graph.FindState(stateId);
            int stateIndex = state != null ? parent.Graph.states.IndexOf(state) : -1;
            if (stateIndex < 0 || actionIndex < 0 || actionIndex >= state.actions.Count)
                return null;
            if (!(state.actions[actionIndex] is RunSubMachine run) || run.source != RunSubMachine.Source.Inline)
                return null;

            if (run.subMachine == null)
                run.subMachine = new FsmGraph();

            return new FsmTarget
            {
                Owner = parent.Owner,
                Graph = run.subMachine,
                GraphPath = $"{parent.GraphPath}.states.Array.data[{stateIndex}].actions.Array.data[{actionIndex}].subMachine",
                Fsm = Application.isPlaying ? run.Running : null,
                IsRunningCopy = parent.IsRunningCopy,
                Parent = parent,
                SubAction = run,
                Breadcrumb = $"{parent.Breadcrumb}  ▸  {state.name}  ▸  {run.machineName}"
            };
        }

        public string Title
        {
            get
            {
                if (!IsValid)
                    return "(nothing)";
                if (Fsm != null)
                    return $"{Fsm.gameObject.name} : {Fsm.FsmName}" + (Owner is StateMachineTemplate t ? $"  (template {(IsRunningCopy ? "copy" : t.name)})" : "");
                return Owner.name + " (template)";
            }
        }

        public static FsmTarget From(StateMachineRunner fsm)
        {
            if (fsm == null)
                return null;

            var target = new FsmTarget { Fsm = fsm };
            if (Application.isPlaying && fsm.RunningOwner != fsm && fsm.RunningOwner is StateMachineTemplate copy)
            {
                target.Owner = copy;
                target.Graph = copy.graph;
                target.IsRunningCopy = true;
            }
            else if (fsm.Template != null)
            {
                target.Owner = fsm.Template;
                target.Graph = fsm.Template.graph;
            }
            else
            {
                target.Owner = fsm;
                target.Graph = fsm.Graph;
            }

            target.GraphPath = target.Owner is StateMachineTemplate ? "graph" : "_graph";
            target.Breadcrumb = target.Title;
            return target;
        }

        public static FsmTarget From(StateMachineTemplate template)
        {
            if (template == null)
                return null;
            return new FsmTarget { Owner = template, Graph = template.graph, GraphPath = "graph", Breadcrumb = template.name + " (template)" };
        }

        /// <summary>Same object and graph (so a refresh doesn't need a full reload).</summary>
        public bool SameAs(FsmTarget other) => other != null && other.Owner == Owner && other.Graph == Graph && other.Fsm == Fsm && other.Breadcrumb == Breadcrumb;
    }

    /// <summary>Undoable edits to a state machine graph, plus event and copy helpers.</summary>
    public static class FsmEditorUtility
    {
        public static readonly Color[] StateColors =
        {
            new Color(0.32f, 0.32f, 0.32f), // Gray
            new Color(0.20f, 0.42f, 0.70f), // Blue
            new Color(0.25f, 0.56f, 0.32f), // Green
            new Color(0.72f, 0.60f, 0.15f), // Yellow
            new Color(0.80f, 0.42f, 0.15f), // Orange
            new Color(0.72f, 0.22f, 0.22f), // Red
            new Color(0.50f, 0.32f, 0.68f), // Purple
            new Color(0.15f, 0.55f, 0.58f), // Teal
        };

        public static readonly string[] StateColorNames = { "Gray", "Blue", "Green", "Yellow", "Orange", "Red", "Purple", "Teal" };

        public static Color ColorOf(FsmState state) => StateColors[Mathf.Clamp(state != null ? state.colorIndex : 0, 0, StateColors.Length - 1)];

        // ---------- Undo ----------

        public static void Record(FsmTarget target, string action)
        {
            if (target != null && target.Owner != null)
                Undo.RecordObject(target.Owner, action);
        }

        public static void Changed(FsmTarget target)
        {
            if (target == null || target.Owner == null)
                return;

            EditorUtility.SetDirty(target.Owner);
            if (!Application.isPlaying && target.Owner is Component component)
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                if (component.gameObject.scene.IsValid())
                    EditorSceneManager.MarkSceneDirty(component.gameObject.scene);
            }
        }

        // ---------- States ----------

        public static string UniqueStateName(FsmGraph graph, string wanted)
        {
            string name = string.IsNullOrEmpty(wanted) ? "State" : wanted;
            if (graph.FindState(name) == null)
                return name;

            for (int n = 1; ; n++)
            {
                string candidate = $"{name} {n}";
                if (graph.FindState(candidate) == null)
                    return candidate;
            }
        }

        public static FsmState AddState(FsmTarget target, Vector2 position, string name = "State")
        {
            Record(target, "Add State");
            FsmState state = target.Graph.AddState(UniqueStateName(target.Graph, name), Snap(position));
            Changed(target);
            return state;
        }

        public static void DeleteStates(FsmTarget target, ICollection<string> stateIds)
        {
            if (stateIds.Count == 0)
                return;

            Record(target, stateIds.Count == 1 ? "Delete State" : "Delete States");
            FsmGraph graph = target.Graph;
            graph.states.RemoveAll(s => s != null && stateIds.Contains(s.Id));

            // Transitions that pointed at a deleted state stay, unconnected (so the event isn't lost)
            foreach (FsmState state in graph.states)
            {
                if (state == null)
                    continue;
                foreach (FsmTransition t in state.transitions)
                    if (t != null && stateIds.Contains(t.targetState))
                        t.targetState = "";
            }

            graph.globalTransitions.RemoveAll(t => t == null || stateIds.Contains(t.targetState));

            if (graph.FindState(graph.startState) == null)
                graph.startState = graph.states.Count > 0 ? graph.states[0].Id : "";

            Changed(target);
        }

        public static void SetStart(FsmTarget target, FsmState state)
        {
            Record(target, "Set Start State");
            target.Graph.startState = state.Id;
            Changed(target);
        }

        public static void Rename(FsmTarget target, FsmState state, string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name == state.name)
                return;

            Record(target, "Rename State");
            FsmState other = target.Graph.FindState(name);
            state.name = other != null && other != state ? UniqueStateName(target.Graph, name) : name;
            Changed(target);
        }

        public static Vector2 Snap(Vector2 position) => new Vector2(Mathf.Round(position.x / 10f) * 10f, Mathf.Round(position.y / 10f) * 10f);

        /// <summary>
        /// Tidies the graph: the start state on the left, each state one column right of the first state that
        /// leads to it, unreachable states in a last column.
        /// </summary>
        public static void AutoLayout(FsmTarget target)
        {
            FsmGraph graph = target.Graph;
            if (graph.states.Count == 0)
                return;

            Record(target, "Auto Layout");
            var depth = new Dictionary<string, int>();
            var order = new List<FsmState>();
            var queue = new Queue<FsmState>();
            FsmState start = graph.FindState(graph.startState) ?? graph.states[0];
            depth[start.Id] = 0;
            queue.Enqueue(start);

            // Global transition targets count as reachable from the start
            foreach (FsmTransition g in graph.globalTransitions)
            {
                FsmState to = g != null ? graph.FindState(g.targetState) : null;
                if (to != null && !depth.ContainsKey(to.Id))
                {
                    depth[to.Id] = 1;
                    queue.Enqueue(to);
                }
            }

            while (queue.Count > 0)
            {
                FsmState state = queue.Dequeue();
                order.Add(state);
                foreach (FsmTransition t in state.transitions)
                {
                    FsmState to = t != null ? graph.FindState(t.targetState) : null;
                    if (to == null || depth.ContainsKey(to.Id))
                        continue;
                    depth[to.Id] = depth[state.Id] + 1;
                    queue.Enqueue(to);
                }
            }

            int maxDepth = 0;
            foreach (int d in depth.Values)
                maxDepth = Mathf.Max(maxDepth, d);
            foreach (FsmState state in graph.states)
            {
                if (state != null && !depth.ContainsKey(state.Id))
                {
                    depth[state.Id] = maxDepth + 1;
                    order.Add(state);
                }
            }

            var rowInColumn = new Dictionary<int, int>();
            foreach (FsmState state in order)
            {
                int column = depth[state.Id];
                rowInColumn.TryGetValue(column, out int row);
                rowInColumn[column] = row + 1;
                state.position = new Vector2(column * 250f, row * 150f);
            }

            graph.viewPosition = Vector2.zero; // re-frame on next open
            Changed(target);
        }

        public static string UniqueSubName(FsmState state)
        {
            int n = 1;
            foreach (FsmAction a in state.actions)
                if (a is RunSubMachine)
                    n++;
            return n == 1 ? state.name + " Sub" : $"{state.name} Sub {n}";
        }

        /// <summary>Indexes of a state's inline Run Sub Machine actions.</summary>
        public static List<int> SubMachineActions(FsmState state)
        {
            var result = new List<int>();
            for (int i = 0; i < state.actions.Count; i++)
                if (state.actions[i] is RunSubMachine run && run.source == RunSubMachine.Source.Inline)
                    result.Add(i);
            return result;
        }

        // ---------- Transitions ----------

        public static FsmTransition AddTransition(FsmTarget target, FsmState state, string eventName)
        {
            Record(target, "Add Transition");
            target.Graph.AddEvent(eventName);
            var transition = new FsmTransition(eventName, "");
            state.transitions.Add(transition);
            Changed(target);
            return transition;
        }

        public static void SetTransitionTarget(FsmTarget target, FsmTransition transition, FsmState to)
        {
            Record(target, "Connect Transition");
            transition.targetState = to != null ? to.Id : "";
            Changed(target);
        }

        public static void SetTransitionEvent(FsmTarget target, FsmTransition transition, string eventName)
        {
            Record(target, "Change Transition Event");
            target.Graph.AddEvent(eventName);
            transition.eventName = eventName;
            Changed(target);
        }

        public static void RemoveTransition(FsmTarget target, FsmState state, int index)
        {
            if (index < 0 || index >= state.transitions.Count)
                return;

            Record(target, "Delete Transition");
            state.transitions.RemoveAt(index);
            Changed(target);
        }

        public static void MoveTransition(FsmTarget target, FsmState state, int index, int direction)
        {
            int to = index + direction;
            if (index < 0 || to < 0 || index >= state.transitions.Count || to >= state.transitions.Count)
                return;

            Record(target, "Move Transition");
            (state.transitions[index], state.transitions[to]) = (state.transitions[to], state.transitions[index]);
            Changed(target);
        }

        public static void AddGlobalTransition(FsmTarget target, string eventName, FsmState to)
        {
            Record(target, "Add Global Transition");
            target.Graph.AddGlobalTransition(eventName, to);
            Changed(target);
        }

        // ---------- Events ----------

        /// <summary>Every event name this graph knows: FINISHED, declared, used by transitions or action settings, then the built-ins.</summary>
        public static List<string> AllEvents(FsmGraph graph, bool includeBuiltIn = true)
        {
            var result = new List<string> { FsmEvents.Finished };

            void Add(string e)
            {
                if (!string.IsNullOrEmpty(e) && !result.Contains(e) && Array.IndexOf(FsmEvents.BuiltIn, e) < 0)
                    result.Add(e);
            }

            if (graph != null)
            {
                foreach (string e in graph.events) Add(e);
                foreach (FsmTransition t in graph.globalTransitions) if (t != null) Add(t.eventName);
                foreach (FsmState s in graph.states)
                {
                    if (s == null)
                        continue;
                    foreach (FsmTransition t in s.transitions) if (t != null) Add(t.eventName);
                    foreach (FsmAction a in s.actions) if (a != null) foreach (string e in EventsUsedBy(a)) Add(e);
                }
            }

            if (includeBuiltIn)
            {
                foreach (string e in FsmEvents.BuiltIn)
                    if (!result.Contains(e))
                        result.Add(e);
            }

            return result;
        }

        /// <summary>How many transitions and action settings use an event.</summary>
        public static int CountUses(FsmGraph graph, string eventName)
        {
            int count = 0;
            foreach (FsmTransition t in graph.globalTransitions) if (t != null && t.eventName == eventName) count++;
            foreach (FsmState s in graph.states)
            {
                if (s == null)
                    continue;
                foreach (FsmTransition t in s.transitions) if (t != null && t.eventName == eventName) count++;
                foreach (FsmAction a in s.actions) if (a != null) foreach (string e in EventsUsedBy(a)) if (e == eventName) count++;
            }

            return count;
        }

        /// <summary>Renames an event everywhere: declared list, transitions and action event settings.</summary>
        public static void RenameEvent(FsmTarget target, string oldName, string newName)
        {
            newName = (newName ?? "").Trim();
            if (string.IsNullOrEmpty(newName) || newName == oldName || Array.IndexOf(FsmEvents.BuiltIn, oldName) >= 0)
                return;

            Record(target, "Rename Event");
            FsmGraph graph = target.Graph;
            int index = graph.events.IndexOf(oldName);
            if (index >= 0)
                graph.events[index] = newName;
            else
                graph.AddEvent(newName);

            foreach (FsmTransition t in graph.globalTransitions) if (t != null && t.eventName == oldName) t.eventName = newName;
            foreach (FsmState s in graph.states)
            {
                if (s == null)
                    continue;
                foreach (FsmTransition t in s.transitions) if (t != null && t.eventName == oldName) t.eventName = newName;
                foreach (FsmAction a in s.actions) if (a != null) ReplaceEventFields(a, oldName, newName, 0);
            }

            Changed(target);
        }

        private const BindingFlags FieldFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>True for string settings that hold an event name (e.g. "finishEvent", "eventName").</summary>
        public static bool IsEventField(FieldInfo field) =>
            field.FieldType == typeof(string) &&
            (field.Name == "eventName" || field.Name.EndsWith("Event", StringComparison.Ordinal));

        /// <summary>The event names an action's settings send or listen for.</summary>
        public static IEnumerable<string> EventsUsedBy(object action)
        {
            var found = new List<string>();
            CollectEventFields(action, found, 0);
            return found;
        }

        private static void CollectEventFields(object obj, List<string> found, int depth)
        {
            if (obj == null || depth > 2)
                return;

            foreach (FieldInfo field in AllFields(obj.GetType()))
            {
                if (IsEventField(field))
                {
                    if (field.GetValue(obj) is string value && value.Length > 0)
                        found.Add(value);
                }
                else if (typeof(IList).IsAssignableFrom(field.FieldType) && field.GetValue(obj) is IList list)
                {
                    foreach (object item in list)
                        if (item != null && !item.GetType().IsPrimitive && item.GetType().IsClass && !(item is UnityEngine.Object) && !(item is string))
                            CollectEventFields(item, found, depth + 1);
                }
            }
        }

        private static void ReplaceEventFields(object obj, string oldName, string newName, int depth)
        {
            if (obj == null || depth > 2)
                return;

            foreach (FieldInfo field in AllFields(obj.GetType()))
            {
                if (IsEventField(field))
                {
                    if (field.GetValue(obj) as string == oldName)
                        field.SetValue(obj, newName);
                }
                else if (typeof(IList).IsAssignableFrom(field.FieldType) && field.GetValue(obj) is IList list)
                {
                    foreach (object item in list)
                        if (item != null && item.GetType().IsClass && !(item is UnityEngine.Object) && !(item is string))
                            ReplaceEventFields(item, oldName, newName, depth + 1);
                }
            }
        }

        private static IEnumerable<FieldInfo> AllFields(Type type)
        {
            for (Type t = type; t != null && t != typeof(object) && t != typeof(FsmAction); t = t.BaseType)
            {
                foreach (FieldInfo field in t.GetFields(FieldFlags | BindingFlags.DeclaredOnly))
                {
                    if (field.IsNotSerialized || (!field.IsPublic && !field.IsDefined(typeof(SerializeField), true)))
                        continue;
                    yield return field;
                }
            }
        }

        // ---------- Copying ----------

        /// <summary>
        /// Deep copies of states (actions included) with new IDs. Transitions between copied states
        /// point at the copies; transitions to other states keep their target.
        /// </summary>
        public static List<FsmState> CloneStates(IList<FsmState> states)
        {
            var holder = ScriptableObject.CreateInstance<StateMachineTemplate>();
            holder.hideFlags = HideFlags.HideAndDontSave;
            holder.graph.states.AddRange(states);
            StateMachineTemplate copy = UnityEngine.Object.Instantiate(holder);
            copy.hideFlags = HideFlags.HideAndDontSave;

            var result = new List<FsmState>(copy.graph.states);
            UnityEngine.Object.DestroyImmediate(holder);
            UnityEngine.Object.DestroyImmediate(copy);

            var idMap = new Dictionary<string, string>();
            foreach (FsmState state in result)
            {
                string oldId = state.Id;
                state.RegenerateId();
                idMap[oldId] = state.Id;
            }

            foreach (FsmState state in result)
                foreach (FsmTransition t in state.transitions)
                    if (t != null && idMap.TryGetValue(t.targetState, out string newId))
                        t.targetState = newId;

            return result;
        }

        /// <summary>A deep copy of one action (settings included).</summary>
        public static FsmAction CloneAction(FsmAction action)
        {
            var state = new FsmState("copy");
            state.actions.Add(action);
            List<FsmState> copies = CloneStates(new[] { state });
            return copies.Count > 0 && copies[0].actions.Count > 0 ? copies[0].actions[0] : null;
        }

        /// <summary>A deep copy of a whole graph (for Save As Template).</summary>
        public static FsmGraph CloneGraph(FsmGraph graph)
        {
            var holder = ScriptableObject.CreateInstance<StateMachineTemplate>();
            holder.hideFlags = HideFlags.HideAndDontSave;
            holder.graph = graph;
            StateMachineTemplate copy = UnityEngine.Object.Instantiate(holder);
            FsmGraph result = copy.graph;
            holder.graph = new FsmGraph();
            UnityEngine.Object.DestroyImmediate(holder);
            UnityEngine.Object.DestroyImmediate(copy);
            return result;
        }

        // ---------- Actions ----------

        public static string ActionName(Type type)
        {
            string name = type.Name;
            if (name.Length > 6 && name.EndsWith("Action", StringComparison.Ordinal))
                name = name.Substring(0, name.Length - 6);
            return ObjectNames.NicifyVariableName(name);
        }

        public static string ActionCategory(Type type) => type.GetCustomAttribute<ActionCategoryAttribute>()?.Category ?? "Other";

        public static string ActionDescription(Type type) => type.GetCustomAttribute<ActionDescriptionAttribute>()?.Description ?? "";

        private static List<Type> _actionTypes;

        public static List<Type> ActionTypes
        {
            get
            {
                if (_actionTypes == null)
                {
                    _actionTypes = new List<Type>();
                    foreach (Type type in TypeCache.GetTypesDerivedFrom<FsmAction>())
                    {
                        if (!type.IsAbstract && !type.IsGenericTypeDefinition && type.GetConstructor(Type.EmptyTypes) != null &&
                            type.GetCustomAttribute<HideInActionMenuAttribute>() == null)
                            _actionTypes.Add(type);
                    }

                    _actionTypes.Sort((a, b) =>
                    {
                        int c = string.CompareOrdinal(ActionCategory(a), ActionCategory(b));
                        return c != 0 ? c : string.CompareOrdinal(ActionName(a), ActionName(b));
                    });
                }

                return _actionTypes;
            }
        }

        public static List<UpdateMode> SupportedModes(FsmAction action)
        {
            var modes = new List<UpdateMode>();
            foreach (UpdateMode mode in Enum.GetValues(typeof(UpdateMode)))
                if (action.Supports(mode))
                    modes.Add(mode);
            return modes;
        }
    }

    /// <summary>Lets "V" variable pickers on state machine actions list the machine's own variables.</summary>
    [InitializeOnLoad]
    internal static class FsmVariableSource
    {
        static FsmVariableSource()
        {
            SharedVariableDrawer.VariableSources.Add(owner =>
            {
                if (owner is StateMachineTemplate template)
                    return template.graph.variables;
                if (owner is StateMachineRunner fsm)
                    return fsm.Template != null ? fsm.Template.graph.variables : fsm.Graph.variables;
                return null;
            });
        }
    }
}
