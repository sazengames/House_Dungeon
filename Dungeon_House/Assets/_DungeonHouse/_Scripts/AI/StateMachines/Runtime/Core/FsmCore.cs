// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2). PlayMaker-style design reference only; all code written for SazenEngine.
using System;
using System.Collections.Generic;
using DemonIncursion.BehaviorTrees;
using UnityEngine;

namespace DemonIncursion.StateMachines
{
    // ======================================================================
    // Attributes
    // ======================================================================

    /// <summary>Menu path in the Add Action browser, e.g. "Logic" or "Transform/Tween".</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ActionCategoryAttribute : Attribute
    {
        public string Category { get; }
        public ActionCategoryAttribute(string category) => Category = category;
    }

    /// <summary>One-line explanation shown in the action browser and on hover.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ActionDescriptionAttribute : Attribute
    {
        public string Description { get; }
        public ActionDescriptionAttribute(string description) => Description = description;
    }

    /// <summary>Hides an action type from the browser.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HideInActionMenuAttribute : Attribute { }

    /// <summary>Marks a text setting as an event name: the editor shows a dropdown of the machine's events next to it.</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class FsmEventAttribute : PropertyAttribute { }

    // ======================================================================
    // Events
    // ======================================================================

    /// <summary>Names of the events the system sends by itself.</summary>
    public static class FsmEvents
    {
        public const string Finished = "FINISHED";
        public const string TriggerEnter = "TRIGGER ENTER";
        public const string TriggerExit = "TRIGGER EXIT";
        public const string CollisionEnter = "COLLISION ENTER";
        public const string CollisionExit = "COLLISION EXIT";

        public static readonly string[] BuiltIn = { Finished, TriggerEnter, TriggerExit, CollisionEnter, CollisionExit };
    }

    /// <summary>Data travelling with an event. Actions read it with <c>Fsm.LastEvent</c>.</summary>
    public struct FsmEventData
    {
        public string Name;
        public float Number;
        public string Text;
        public GameObject Object;
        public Vector3 Position;
        public GameObject Sender;

        /// <summary>The machine that sent it (set for events a sub-machine sends to its parent).</summary>
        public StateMachineRunner Origin;

        /// <summary>Sent to every machine at once (global events are never forwarded to sub-machines: they already get them).</summary>
        public bool IsGlobal;

        public FsmEventData(string name, GameObject sender = null)
        {
            Name = name;
            Number = 0f;
            Text = null;
            Object = null;
            Position = Vector3.zero;
            Sender = sender;
            Origin = null;
            IsGlobal = false;
        }

        /// <summary>From the shared event package (what behavior trees send).</summary>
        public static FsmEventData From(in AIEvent e) => new FsmEventData(e.Name, e.Sender)
        {
            Number = e.Number,
            Text = e.Text,
            Object = e.Object,
            Position = e.Position
        };

        /// <summary>To the shared event package (what behavior trees receive).</summary>
        public AIEvent ToShared() => new AIEvent
        {
            Name = Name, Number = Number, Text = Text, Object = Object, Position = Position, Sender = Sender
        };
    }

    // ======================================================================
    // Graph data
    // ======================================================================

    /// <summary>"When this event arrives, go to that state."</summary>
    [Serializable]
    public class FsmTransition
    {
        public string eventName = FsmEvents.Finished;
        [Tooltip("ID of the state to go to.")]
        public string targetState = "";

        public FsmTransition() { }

        public FsmTransition(string eventName, string targetState)
        {
            this.eventName = eventName;
            this.targetState = targetState;
        }
    }

    /// <summary>A state: an ordered list of actions plus its outgoing transitions.</summary>
    [Serializable]
    public class FsmState
    {
        [SerializeField] private string _id = Guid.NewGuid().ToString("N");
        public string name = "State";
        [TextArea] public string comment = "";
        [HideInInspector] public Vector2 position;
        [HideInInspector] public int colorIndex;
        [Tooltip("Editor only: pause the game when this state is entered.")]
        [HideInInspector] public bool breakpoint;

        [Tooltip("Run actions one at a time, in order (each starts when the one before finishes), instead of all together.")]
        public bool sequence;

        [SerializeReference] public List<FsmAction> actions = new List<FsmAction>();
        public List<FsmTransition> transitions = new List<FsmTransition>();

        public string Id => _id;

        public void RegenerateId() => _id = Guid.NewGuid().ToString("N");

        public FsmState() { }

        public FsmState(string stateName) => name = stateName;

        /// <summary>Adds an action and returns it (for building machines from code).</summary>
        public T Add<T>(T action) where T : FsmAction
        {
            actions.Add(action);
            return action;
        }

        /// <summary>Adds "on event → go to target" and returns this state.</summary>
        public FsmState On(string eventName, FsmState target)
        {
            transitions.Add(new FsmTransition(eventName, target != null ? target.Id : ""));
            return this;
        }

        public FsmTransition FindTransition(string eventName)
        {
            for (int i = 0; i < transitions.Count; i++)
            {
                if (transitions[i] != null && transitions[i].eventName == eventName)
                    return transitions[i];
            }

            return null;
        }
    }

    /// <summary>A whole machine: states, the start state, global transitions, declared events and variables.</summary>
    [Serializable]
    public class FsmGraph
    {
        [TextArea] public string description = "";
        public List<FsmState> states = new List<FsmState>();
        public string startState = "";

        [Tooltip("Transitions from ANY state: when the event arrives, go to the target, whatever state is active.")]
        public List<FsmTransition> globalTransitions = new List<FsmTransition>();

        [Tooltip("Event names used in this machine (for the editor's dropdowns). Built-in events are always available.")]
        public List<string> events = new List<string>();

        [SerializeReference] public List<SharedVariable> variables = new List<SharedVariable>();

        [HideInInspector] public Vector2 viewPosition;
        [HideInInspector] public float viewZoom = 1f;

        public FsmState FindState(string idOrName)
        {
            if (string.IsNullOrEmpty(idOrName))
                return null;

            for (int i = 0; i < states.Count; i++)
            {
                if (states[i] != null && states[i].Id == idOrName)
                    return states[i];
            }

            for (int i = 0; i < states.Count; i++)
            {
                if (states[i] != null && states[i].name == idOrName)
                    return states[i];
            }

            return null;
        }

        public FsmState AddState(string stateName, Vector2 graphPosition = default)
        {
            var state = new FsmState(stateName) { position = graphPosition };
            states.Add(state);
            if (string.IsNullOrEmpty(startState))
                startState = state.Id;
            return state;
        }

        public void AddEvent(string eventName)
        {
            if (!string.IsNullOrEmpty(eventName) && Array.IndexOf(FsmEvents.BuiltIn, eventName) < 0 && !events.Contains(eventName))
                events.Add(eventName);
        }

        public void AddGlobalTransition(string eventName, FsmState target)
        {
            AddEvent(eventName);
            globalTransitions.Add(new FsmTransition(eventName, target != null ? target.Id : ""));
        }

        public SharedVariable FindVariable(string variableName)
        {
            for (int i = 0; i < variables.Count; i++)
            {
                if (variables[i] != null && variables[i].Name == variableName)
                    return variables[i];
            }

            return null;
        }

        public T AddVariable<T>(string variableName) where T : SharedVariable, new()
        {
            var variable = new T { Name = variableName };
            variables.Add(variable);
            return variable;
        }
    }

    // ======================================================================
    // Actions
    // ======================================================================

    /// <summary>When an action's Execute runs (PlayMaker 2 style "integrated update mode").</summary>
    public enum UpdateMode
    {
        [Tooltip("Execute once when the action starts, then finish.")] Once,
        [Tooltip("Execute every frame until the state exits (never finishes by itself).")] EveryFrame,
        [Tooltip("Execute every physics step until the state exits.")] FixedUpdate,
        [Tooltip("Execute every frame after all Updates (cameras, following) until the state exits.")] LateUpdate,
        [Tooltip("Execute every frame until the action finishes by itself (waits, tweens, listeners).")] UntilFinished
    }

    /// <summary>Which update modes an action offers in the editor.</summary>
    [Flags]
    public enum UpdateModes
    {
        Once = 1,
        EveryFrame = 2,
        FixedUpdate = 4,
        LateUpdate = 8,
        UntilFinished = 16,
        Repeating = EveryFrame | FixedUpdate | LateUpdate,
        All = Once | Repeating
    }

    /// <summary>
    /// Base of every state machine action (modelled on PlayMaker 2's lifecycle):
    /// <see cref="OnStateEnter"/> (all actions, before any runs) → <see cref="CanExecute"/> → <see cref="OnStart"/> →
    /// <see cref="Execute"/> (per <see cref="Mode"/>) → <see cref="OnStop"/> (when it finishes or the state exits) → <see cref="OnStateExit"/>.
    /// "Once" actions finish after one Execute; repeating ones run until the state exits; "Until Finished" ones call
    /// <see cref="Finish"/> themselves. Settings use Shared Variables (<c>public SharedFloat time = 1f;</c>).
    /// </summary>
    [Serializable]
    public abstract class FsmAction
    {
        [SerializeField, HideInInspector] private bool _enabled = true;
        [SerializeField, HideInInspector] private string _comment = "";
        [SerializeField, HideInInspector] private UpdateMode _updateMode;
        [SerializeField, HideInInspector] private bool _modeSet;

        [NonSerialized] private StateMachineRunner _fsm;
        [NonSerialized] private FsmState _state;
        [NonSerialized] private bool _finished;
        [NonSerialized] private bool _started;

        public bool Enabled { get => _enabled; set => _enabled = value; }
        public string Comment { get => _comment; set => _comment = value ?? ""; }

        /// <summary>This action's update mode (defaults to <see cref="DefaultMode"/>; limited to <see cref="SupportedModes"/>).</summary>
        public UpdateMode Mode
        {
            get
            {
                UpdateMode mode = _modeSet ? _updateMode : DefaultMode;
                return Supports(mode) ? mode : DefaultMode;
            }
            set
            {
                _updateMode = value;
                _modeSet = true;
            }
        }

        public bool Supports(UpdateMode mode) => (SupportedModes & (UpdateModes)(1 << (int)mode)) != 0;

        /// <summary>The mode a new action of this type uses.</summary>
        public virtual UpdateMode DefaultMode => UpdateMode.Once;

        /// <summary>The modes offered in the editor's dropdown.</summary>
        public virtual UpdateModes SupportedModes => UpdateModes.Once | UpdateModes.EveryFrame;

        /// <summary>The state machine running this action.</summary>
        public StateMachineRunner Fsm => _fsm;
        public FsmState State => _state;
        public bool IsFinished => _finished;
        public bool IsStarted => _started;
        public GameObject gameObject => _fsm != null ? _fsm.gameObject : null;
        public Transform transform => _fsm != null ? _fsm.transform : null;

        /// <summary>Seconds since the state was entered.</summary>
        public float TimeInState => _fsm != null ? _fsm.TimeInState : 0f;

        /// <summary>0..1, shown as a bar in the editor (set it from Execute).</summary>
        public float Progress { get; protected set; }

        public string DisplayName => Nicify(GetType().Name.Length > 6 && GetType().Name.EndsWith("Action") ? GetType().Name.Substring(0, GetType().Name.Length - 6) : GetType().Name);

        // ---------- Override these ----------

        /// <summary>Once, when the machine starts (after variables are bound).</summary>
        public virtual void OnAwake() { }

        /// <summary>The state was entered (called on every enabled action before any of them start).</summary>
        public virtual void OnStateEnter() { }

        /// <summary>False = don't run (e.g. a required setting is missing); the action is skipped and counts as finished.</summary>
        public virtual bool CanExecute() => true;

        /// <summary>The action starts (once per state entry).</summary>
        public virtual void OnStart() { }

        /// <summary>The action's work, called as its update mode says.</summary>
        public virtual void Execute() { }

        /// <summary>The action finished or the state is exiting (only if it started).</summary>
        public virtual void OnStop() { }

        /// <summary>The state is exiting (every enabled action, for cleanup).</summary>
        public virtual void OnStateExit() { }

        /// <summary>Short text for the editor ("Wait 2 s", "Open → Closed").</summary>
        public virtual string GetSummary() => string.Empty;

        // ---------- Helpers ----------

        /// <summary>This action is done (no more Execute until the state is entered again).</summary>
        protected void Finish() => _finished = true;

        /// <summary>Sends an event to this machine (handled after the current actions run).</summary>
        protected void SendEvent(string eventName)
        {
            if (!string.IsNullOrEmpty(eventName) && _fsm != null)
                _fsm.SendEvent(eventName);
        }

        protected void SendEvent(FsmEventData data)
        {
            if (!string.IsNullOrEmpty(data.Name) && _fsm != null)
                _fsm.SendEvent(data);
        }

        /// <summary>The object a "Game Object" setting points at, or this machine's own object when it's empty.</summary>
        protected GameObject OwnerOr(SharedGameObject setting) => setting != null && setting.Value != null ? setting.Value : gameObject;

        protected static string Nicify(string name)
        {
            var builder = new System.Text.StringBuilder(name.Length + 8);
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
                    builder.Append(' ');
                builder.Append(name[i]);
            }

            return builder.ToString();
        }

        // ---------- Called by StateMachineRunner ----------

        internal void Bind(StateMachineRunner fsm, FsmState state)
        {
            _fsm = fsm;
            _state = state;
        }

        internal void ResetRun()
        {
            _finished = false;
            _started = false;
            Progress = 0f;
        }

        internal void MarkStarted() => _started = true;
        internal void ForceFinished() => _finished = true;
    }
}
