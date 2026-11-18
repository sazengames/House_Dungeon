// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using System.Reflection;
using DemonIncursion.BehaviorTrees;
using UnityEngine;

namespace DemonIncursion.StateMachines
{
    /// <summary>
    /// A visual state machine on a GameObject (doors, switches, alarms, level logic).
    /// The machine is stored here (so actions can point at scene objects), or comes from a Template.
    /// One state is active at a time; its actions run; events move it to other states.
    /// </summary>
    [AddComponentMenu("Demon Incursion/State Machine")]
    public class StateMachineRunner : MonoBehaviour, IAIEventReceiver, IBehaviorVariableHost
    {
        [Tooltip("Name used to find this machine (Send Event to a specific machine).")]
        [SerializeField] private string _fsmName = "FSM";
        [Tooltip("Optional: use a shared design instead of the machine stored on this object.")]
        [SerializeField] private StateMachineTemplate _template;
        [SerializeField] private FsmGraph _graph = new FsmGraph();
        [Tooltip("Values for this object only, replacing the template's (or graph's) variables with the same name.")]
        [SerializeReference] private List<SharedVariable> _variableOverrides = new List<SharedVariable>();

        [Tooltip("Start when the object starts. Off: call StartMachine yourself.")]
        [SerializeField] private bool _startOnStart = true;
        [Tooltip("Restart from the start state each time the object is enabled.")]
        [SerializeField] private bool _restartOnEnable = false;
        [Tooltip("Log every state change and event to the Console.")]
        [SerializeField] private bool _logChanges = false;

        private const int MaxTransitionsPerFrame = 64;
        private static readonly List<StateMachineRunner> AllMachines = new List<StateMachineRunner>();
        private static readonly Dictionary<Type, FieldInfo[]> SharedFields = new Dictionary<Type, FieldInfo[]>();

        private FsmGraph _running;
        private StateMachineRunner _parent;
        private FsmGraph _subGraph;
        private bool _finishRequested;
        private string _finishEvent;
        private readonly List<FsmLogEntry> _log = new List<FsmLogEntry>();
        private const int MaxLog = 200;
        private StateMachineTemplate _runningCopy;
        private FsmState _current;
        private FsmState _previous;
        private float _enterTime;
        private bool _started;
        private bool _inStateCode;
        private readonly Queue<FsmEventData> _queue = new Queue<FsmEventData>();
        private readonly List<string> _history = new List<string>();
        private int _transitionsThisFrame;
        private int _transitionFrame;

        // ---------- Public state ----------

        public string FsmName { get => _fsmName; set => _fsmName = value; }
        public StateMachineTemplate Template => _template;

        /// <summary>The machine as stored on the object (edit this in the editor).</summary>
        public FsmGraph Graph => _graph;

        /// <summary>The machine actually running (a copy of the template's graph when one is used).</summary>
        public FsmGraph RunningGraph => _running ?? (_template != null ? _template.graph : _graph);

        /// <summary>The machine that started this one with Run Sub Machine (null for a normal machine).</summary>
        public StateMachineRunner Parent => _parent;
        public bool IsSubMachine => _parent != null;

        /// <summary>Set by Finish Machine inside a sub-machine; the parent's Run Sub Machine picks it up.</summary>
        public bool FinishRequested => _finishRequested;
        public string FinishEvent => _finishEvent;

        /// <summary>Recent events and state changes, oldest first (for the editor's Log tab).</summary>
        public IReadOnlyList<FsmLogEntry> Log => _log;

        /// <summary>Goes up every time the log changes.</summary>
        public int LogVersion { get; private set; }

#if UNITY_EDITOR
        /// <summary>Editor: a state with a breakpoint was entered (the editor pauses).</summary>
        public static event Action<StateMachineRunner, FsmState> BreakpointHit;
#endif

        /// <summary>The object that stores the running graph: this component, or this object's copy of the template (for editors).</summary>
        public UnityEngine.Object RunningOwner => _runningCopy != null ? (UnityEngine.Object)_runningCopy : this;

        public FsmState CurrentState => _current;
        public FsmState PreviousState => _previous;
        public string CurrentStateName => _current != null ? _current.name : "";
        public bool IsRunning => _started && _current != null;
        public float TimeInState => Time.time - _enterTime;

        /// <summary>The event that caused the last transition (with its data).</summary>
        public FsmEventData LastEvent { get; private set; }

        /// <summary>Recent states, newest last (for debugging).</summary>
        public IReadOnlyList<string> History => _history;

        public List<SharedVariable> VariableOverrides => _variableOverrides;

        public static IReadOnlyList<StateMachineRunner> All => AllMachines;

        /// <summary>(previous, new) state.</summary>
        public event Action<StateMachineRunner, FsmState, FsmState> StateChanged;

        /// <summary>Any event arriving (before transitions).</summary>
        public event Action<StateMachineRunner, FsmEventData> EventReceived;

        /// <summary>For Trigger / Collision actions: raised before the built-in events are queued.</summary>
        public event Action<Collider> TriggerEntered;
        public event Action<Collider> TriggerExited;
        public event Action<Collision> CollisionEntered;
        public event Action<Collision> CollisionExited;

        // ---------- Control ----------

        public void StartMachine()
        {
            if (_started)
                return;

            Build();
            _started = true;

            FsmState start = _running.FindState(_running.startState) ?? (_running.states.Count > 0 ? _running.states[0] : null);
            if (start == null)
            {
                Debug.LogWarning($"[State Machine] '{name}' has no states.", this);
                return;
            }

            EnterState(start);
            ProcessQueue();
        }

        public void StopMachine()
        {
            if (!_started)
                return;

            if (_current != null)
                ExitState(_current);
            _current = null;
            _started = false;
            _queue.Clear();
        }

        public void RestartMachine()
        {
            StopMachine();
            StartMachine();
        }

        /// <summary>Sends an event to this machine. Handled right away, or after the running actions if called from one.</summary>
        public void SendEvent(string eventName) => SendEvent(new FsmEventData(eventName));

        public void SendEvent(FsmEventData data)
        {
            if (string.IsNullOrEmpty(data.Name))
                return;

            _queue.Enqueue(data);
            if (!_inStateCode && _started)
                ProcessQueue();
        }

        /// <summary>Sends an event to every running state machine.</summary>
        public static void SendGlobalEvent(string eventName) => SendGlobalEvent(new FsmEventData(eventName));

        public static void SendGlobalEvent(FsmEventData data)
        {
            data.IsGlobal = true;
            for (int i = AllMachines.Count - 1; i >= 0; i--)
            {
                if (i < AllMachines.Count && AllMachines[i] != null)
                    AllMachines[i].SendEvent(data);
            }
        }

        // ---------- Shared with behavior trees ----------

        bool IAIEventReceiver.IsStateMachine => true;
        bool IBehaviorVariableHost.IsStateMachine => true;

        /// <summary>Answers to its FSM Name (or any name when empty). Sub-machines never answer: their parent does.</summary>
        public bool MatchesName(string receiverName) =>
            !IsSubMachine && (string.IsNullOrEmpty(receiverName) || _fsmName == receiverName);

        void IAIEventReceiver.ReceiveEvent(AIEvent aiEvent) => SendEvent(FsmEventData.From(aiEvent));

        /// <summary>Jumps straight to a state (by name or ID), like a transition.</summary>
        public bool GoToState(string stateName)
        {
            FsmState target = RunningGraph.FindState(stateName);
            if (target == null || !_started)
                return false;

            SwitchTo(target, new FsmEventData("(Go To State)"));
            return true;
        }

        /// <summary>A machine on an object by name (empty = the first one).</summary>
        public static StateMachineRunner Find(GameObject target, string fsmName = "")
        {
            if (target == null)
                return null;

            foreach (StateMachineRunner fsm in target.GetComponents<StateMachineRunner>())
            {
                if (string.IsNullOrEmpty(fsmName) || fsm._fsmName == fsmName)
                    return fsm;
            }

            return null;
        }

        public SharedVariable GetVariable(string variableName)
        {
            SharedVariable local = RunningGraph.FindVariable(variableName);
            if (local != null)
                return local;

            // Sub-machines can use their parent's variables
            if (_parent != null)
            {
                SharedVariable inherited = _parent.GetVariable(variableName);
                if (inherited != null)
                    return inherited;
            }

            return BehaviorGlobalVariables.FindGlobal(variableName);
        }

        public T GetVariableValue<T>(string variableName, T fallback = default) =>
            GetVariable(variableName) is SharedVariable<T> typed ? typed.Value : fallback;

        public bool SetVariableValue<T>(string variableName, T value)
        {
            if (!(GetVariable(variableName) is SharedVariable<T> typed))
                return false;
            typed.Value = value;
            return true;
        }

        // ---------- Sub-machines ----------

        /// <summary>
        /// Starts a machine nested inside <paramref name="parent"/> (used by Run Sub Machine). It lives on the same
        /// object (so it gets the same trigger and collision events), hidden from the Inspector.
        /// Give it an inline <paramref name="graph"/> or a <paramref name="template"/>.
        /// </summary>
        public static StateMachineRunner CreateSubMachine(StateMachineRunner parent, FsmGraph graph, StateMachineTemplate template, string machineName)
        {
            if (parent == null || (graph == null && template == null))
                return null;

            StateMachineRunner sub = parent.gameObject.AddComponent<StateMachineRunner>();
            sub.hideFlags = HideFlags.HideInInspector | HideFlags.DontSave;
            sub._startOnStart = false;
            sub._restartOnEnable = false;
            sub._logChanges = parent._logChanges;
            sub._fsmName = string.IsNullOrEmpty(machineName) ? parent._fsmName + " (sub)" : machineName;
            sub._parent = parent;
            sub._subGraph = graph;
            sub._template = graph == null ? template : null;
            sub.StartMachine();
            return sub;
        }

        /// <summary>Called by Finish Machine: tells the parent this sub-machine is done (handled next frame).</summary>
        public void FinishSubMachine(string eventToParent)
        {
            _finishRequested = true;
            _finishEvent = eventToParent;
        }

        private void AddLog(FsmLogEntry entry)
        {
            _log.Add(entry);
            if (_log.Count > MaxLog)
                _log.RemoveAt(0);
            LogVersion++;
        }

        public void ClearLog()
        {
            _log.Clear();
            LogVersion++;
        }

        // ---------- Unity ----------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            AllMachines.Clear();
#if UNITY_EDITOR
            BreakpointHit = null;
#endif
        }

        private void OnEnable()
        {
            if (!AllMachines.Contains(this))
                AllMachines.Add(this);
            BehaviorTreeRunner.GlobalAIEventSent += OnBehaviorGlobalEvent;

            if (_restartOnEnable && _started)
                RestartMachine();
        }

        private void OnDisable()
        {
            AllMachines.Remove(this);
            BehaviorTreeRunner.GlobalAIEventSent -= OnBehaviorGlobalEvent;
        }

        private void Start()
        {
            if (_startOnStart)
                StartMachine();
        }

        private void OnDestroy() => StopMachine();

        private void Update()
        {
            if (!_started || _current == null)
                return;

            RunActions(0);
        }

        private void FixedUpdate()
        {
            if (_started && _current != null)
                RunActions(1);
        }

        private void LateUpdate()
        {
            if (_started && _current != null)
                RunActions(2);
        }

        private void OnTriggerEnter(Collider other)
        {
            TriggerEntered?.Invoke(other);
            SendEvent(new FsmEventData(FsmEvents.TriggerEnter, gameObject) { Object = other.gameObject, Position = other.transform.position });
        }

        private void OnTriggerExit(Collider other)
        {
            TriggerExited?.Invoke(other);
            SendEvent(new FsmEventData(FsmEvents.TriggerExit, gameObject) { Object = other.gameObject, Position = other.transform.position });
        }

        private void OnCollisionEnter(Collision collision)
        {
            CollisionEntered?.Invoke(collision);
            SendEvent(new FsmEventData(FsmEvents.CollisionEnter, gameObject) { Object = collision.gameObject, Position = collision.contactCount > 0 ? collision.GetContact(0).point : collision.transform.position });
        }

        private void OnCollisionExit(Collision collision)
        {
            CollisionExited?.Invoke(collision);
            SendEvent(new FsmEventData(FsmEvents.CollisionExit, gameObject) { Object = collision.gameObject, Position = collision.transform.position });
        }

        private void OnBehaviorGlobalEvent(AIEvent aiEvent)
        {
            FsmEventData data = FsmEventData.From(aiEvent);
            data.IsGlobal = true;
            SendEvent(data);
        }

        // ---------- Running ----------

        private void Build()
        {
            // A template is copied so each object has its own running state; an inline graph is used as is
            if (_subGraph != null)
            {
                _runningCopy = null;
                _running = _subGraph;
            }
            else if (_template != null)
            {
                StateMachineTemplate copy = Instantiate(_template);
                copy.name = _template.name + " (running)";
                _runningCopy = copy;
                _running = copy.graph;
            }
            else
            {
                _runningCopy = null;
                _running = _graph;
            }

            ApplyOverrides();

            foreach (FsmState state in _running.states)
            {
                if (state == null)
                    continue;

                foreach (FsmAction action in state.actions)
                {
                    if (action == null)
                        continue;
                    action.Bind(this, state);
                    BindVariables(action);
                }
            }

            foreach (FsmState state in _running.states)
            {
                if (state == null)
                    continue;
                foreach (FsmAction action in state.actions)
                {
                    if (action == null)
                        continue;
                    try
                    {
                        action.OnAwake();
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception, this);
                    }
                }
            }
        }

        private void ApplyOverrides()
        {
            foreach (SharedVariable over in _variableOverrides)
            {
                if (over == null || string.IsNullOrEmpty(over.Name))
                    continue;

                SharedVariable existing = _running.FindVariable(over.Name);
                if (existing != null && existing.ValueType == over.ValueType)
                    existing.BoxedValue = over.BoxedValue;
            }
        }

        private void BindVariables(FsmAction action)
        {
            foreach (FieldInfo field in GetSharedFields(action.GetType()))
            {
                object value = field.GetValue(action);
                if (value is System.Collections.IList list)
                {
                    Type elementType = field.FieldType.IsGenericType ? field.FieldType.GetGenericArguments()[0] : typeof(SharedVariable);
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i] is SharedVariable element && Resolve(action, element, elementType) is SharedVariable bound)
                            list[i] = bound;
                    }

                    continue;
                }

                if (value is SharedVariable setting && Resolve(action, setting, field.FieldType) is SharedVariable variable)
                    field.SetValue(action, variable);
            }
        }

        private SharedVariable Resolve(FsmAction action, SharedVariable setting, Type expected)
        {
            if (setting == null || !setting.IsShared || string.IsNullOrEmpty(setting.Name))
                return null;

            SharedVariable variable = GetVariable(setting.Name);
            if (variable == null)
            {
                Debug.LogWarning($"[State Machine] '{name}': {action.DisplayName} uses variable '{setting.Name}', which doesn't exist. Using its own value.", this);
                return null;
            }

            if (!expected.IsInstanceOfType(variable))
            {
                Debug.LogWarning($"[State Machine] '{name}': {action.DisplayName} expects '{setting.Name}' to be a {expected.Name}.", this);
                return null;
            }

            return variable;
        }

        private static FieldInfo[] GetSharedFields(Type type)
        {
            if (SharedFields.TryGetValue(type, out FieldInfo[] cached))
                return cached;

            var list = new List<FieldInfo>();
            for (Type current = type; current != null && current != typeof(object); current = current.BaseType)
            {
                foreach (FieldInfo field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    Type fieldType = field.FieldType;
                    bool single = typeof(SharedVariable).IsAssignableFrom(fieldType);
                    bool listOf = fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(List<>) &&
                                  typeof(SharedVariable).IsAssignableFrom(fieldType.GetGenericArguments()[0]);
                    if (single || listOf)
                        list.Add(field);
                }
            }

            cached = list.ToArray();
            SharedFields[type] = cached;
            return cached;
        }

        /// <summary>Executes the current state's running actions for one phase (0 Update, 1 FixedUpdate, 2 LateUpdate).</summary>
        private void RunActions(int phase)
        {
            FsmState state = _current;
            _inStateCode = true;
            try
            {
                List<FsmAction> actions = state.actions;
                for (int i = 0; i < actions.Count; i++)
                {
                    FsmAction action = actions[i];
                    if (action == null || !action.Enabled || !action.IsStarted || action.IsFinished)
                        continue;

                    UpdateMode mode = action.Mode;
                    bool due = phase == 0 ? mode == UpdateMode.EveryFrame || mode == UpdateMode.UntilFinished
                             : phase == 1 ? mode == UpdateMode.FixedUpdate
                             : mode == UpdateMode.LateUpdate;
                    if (!due)
                        continue;

                    Run(action);
                    if (_current != state)
                        break;

                    // Sequence states: the next action starts when this one finishes
                    if (state.sequence && action.IsFinished)
                        StartActions(state, i + 1);
                    if (_current != state)
                        break;
                }
            }
            finally
            {
                _inStateCode = false;
            }

            if (_current == state && phase == 0)
                CheckFinished(state);

            ProcessQueue();
        }

        /// <summary>One Execute, with the bookkeeping: Once actions finish, finished actions get OnStop.</summary>
        private void Run(FsmAction action)
        {
            try
            {
                action.Execute();
                if (action.Mode == UpdateMode.Once)
                    action.ForceFinished();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                action.ForceFinished();
            }

            if (action.IsFinished)
                Stop(action);
        }

        private void Stop(FsmAction action)
        {
            try
            {
                action.OnStop();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        /// <summary>Starts actions from <paramref name="from"/>. In a sequence state, stops at the first one that keeps running.</summary>
        private void StartActions(FsmState state, int from)
        {
            for (int i = from; i < state.actions.Count; i++)
            {
                FsmAction action = state.actions[i];
                if (action == null || !action.Enabled || action.IsStarted)
                    continue;

                action.MarkStarted();
                bool ok;
                try
                {
                    ok = action.CanExecute();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, this);
                    ok = false;
                }

                if (!ok)
                {
                    Debug.LogWarning($"[State Machine] '{name}', state '{state.name}': {action.DisplayName} is missing a setting and was skipped.", this);
                    action.ForceFinished();
                    continue;
                }

                try
                {
                    action.OnStart();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, this);
                    action.ForceFinished();
                }

                // Once actions do their work right away
                if (!action.IsFinished && action.Mode == UpdateMode.Once)
                    Run(action);
                else if (action.IsFinished)
                    Stop(action);

                if (_current != state)
                    return;
                if (state.sequence && !action.IsFinished)
                    return;
            }
        }

        private void CheckFinished(FsmState state)
        {
            if (_finishedSent)
                return;

            foreach (FsmAction action in state.actions)
            {
                if (action != null && action.Enabled && !action.IsFinished)
                    return;
            }

            // Once per entry: everything is done
            _finishedSent = true;
            _queue.Enqueue(new FsmEventData(FsmEvents.Finished, gameObject));
        }

        private bool _finishedSent;

        private void EnterState(FsmState state)
        {
            _previous = _current;
            _current = state;
            _enterTime = Time.time;
            _finishedSent = false;

            _history.Add(state.name);
            if (_history.Count > 32)
                _history.RemoveAt(0);

            StateChanged?.Invoke(this, _previous, state);

#if UNITY_EDITOR
            if (state.breakpoint)
            {
                BreakpointHit?.Invoke(this, state);
                Debug.Break();
            }
#endif

            _inStateCode = true;
            try
            {
                foreach (FsmAction action in state.actions)
                {
                    if (action == null || !action.Enabled)
                        continue;

                    action.ResetRun();
                    try
                    {
                        action.OnStateEnter();
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception, this);
                    }
                }

                StartActions(state, 0);
            }
            finally
            {
                _inStateCode = false;
            }

            if (_current == state)
                CheckFinished(state);
        }

        private void ExitState(FsmState state)
        {
            _inStateCode = true;
            try
            {
                foreach (FsmAction action in state.actions)
                {
                    if (action == null || !action.Enabled)
                        continue;

                    if (action.IsStarted && !action.IsFinished)
                    {
                        action.ForceFinished();
                        Stop(action);
                    }

                    try
                    {
                        action.OnStateExit();
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception, this);
                    }
                }
            }
            finally
            {
                _inStateCode = false;
            }
        }

        private void ProcessQueue()
        {
            if (_inStateCode)
                return;

            while (_queue.Count > 0 && _started)
            {
                FsmEventData data = _queue.Dequeue();
                EventReceived?.Invoke(this, data);

                FsmTransition transition = _current != null ? _current.FindTransition(data.Name) : null;
                if (transition == null)
                {
                    foreach (FsmTransition global in _running.globalTransitions)
                    {
                        if (global != null && global.eventName == data.Name)
                        {
                            transition = global;
                            break;
                        }
                    }
                }

                if (transition == null)
                {
                    AddLog(new FsmLogEntry(data, CurrentStateName, null));
                    if (_logChanges)
                        Debug.Log($"[State Machine] {name}: event {data.Name} (no transition from {CurrentStateName})", this);
                    continue;
                }

                FsmState target = _running.FindState(transition.targetState);
                if (target == null)
                {
                    Debug.LogWarning($"[State Machine] '{name}': transition '{data.Name}' from '{CurrentStateName}' has no target state.", this);
                    continue;
                }

                SwitchTo(target, data);
            }
        }

        private void SwitchTo(FsmState target, FsmEventData cause)
        {
            if (_transitionFrame != Time.frameCount)
            {
                _transitionFrame = Time.frameCount;
                _transitionsThisFrame = 0;
            }

            if (++_transitionsThisFrame > MaxTransitionsPerFrame)
            {
                Debug.LogError($"[State Machine] '{name}' changed state {MaxTransitionsPerFrame} times in one frame (a loop?). Stopping it here: last event {cause.Name} → {target.name}.", this);
                _queue.Clear();
                return;
            }

            LastEvent = cause;
            AddLog(new FsmLogEntry(cause, CurrentStateName, target.name));
            if (_logChanges)
                Debug.Log($"[State Machine] {name}: {CurrentStateName} --{cause.Name}--> {target.name}", this);

            if (_current != null)
                ExitState(_current);
            EnterState(target);
        }
    }

    /// <summary>One line of a machine's log: an event and what it did.</summary>
    public readonly struct FsmLogEntry
    {
        public readonly float Time;
        public readonly int Frame;
        public readonly string EventName;
        public readonly string FromState;
        /// <summary>Null when the event changed nothing (no transition for it).</summary>
        public readonly string ToState;
        public readonly string Sender;
        public readonly bool IsGlobal;

        public FsmLogEntry(FsmEventData data, string from, string to)
        {
            Time = UnityEngine.Time.time;
            Frame = UnityEngine.Time.frameCount;
            EventName = data.Name;
            FromState = from;
            ToState = to;
            Sender = data.Origin != null ? data.Origin.FsmName : data.Sender != null ? data.Sender.name : "";
            IsGlobal = data.IsGlobal;
        }
    }
}
