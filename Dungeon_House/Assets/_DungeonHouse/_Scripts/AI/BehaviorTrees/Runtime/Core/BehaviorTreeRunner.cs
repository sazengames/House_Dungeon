// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using System.Reflection;
using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using Unity.Profiling;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>An event sent to behavior trees (see Send Event / Has Received Event). Same slots as <see cref="AIEvent"/>.</summary>
    public readonly struct BehaviorEvent
    {
        public readonly string Name;
        public readonly float Number;
        public readonly GameObject Object;
        public readonly string Text;
        public readonly Vector3 Position;
        public readonly GameObject Sender;

        public BehaviorEvent(string name, float number, GameObject obj)
        {
            Name = name;
            Number = number;
            Object = obj;
            Text = null;
            Position = obj != null ? obj.transform.position : Vector3.zero;
            Sender = obj;
        }

        public BehaviorEvent(in AIEvent e)
        {
            Name = e.Name;
            Number = e.Number;
            Object = e.Object;
            Text = e.Text;
            Position = e.Position;
            Sender = e.Sender;
        }

        public AIEvent ToShared() => new AIEvent
        {
            Name = Name, Number = Number, Object = Object, Text = Text, Position = Position, Sender = Sender
        };
    }

    /// <summary>
    /// Runs a <see cref="BehaviorTreeAsset"/> on this AI (Behavior Designer's "Behavior Tree" component).
    /// Makes its own copy of the tree when it starts, binds the tree's variables (with this AI's
    /// overrides and the global variables), and is ticked by the <see cref="BehaviorTreeManager"/>
    /// at Tick Rate decisions per second.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Demon Incursion/AI/Behavior Tree Runner")]
    public class BehaviorTreeRunner : MonoBehaviour, IAIEventReceiver, IBehaviorVariableHost
    {
        private static readonly ProfilerMarker TickMarker = new ProfilerMarker("Demon Incursion Behavior Tree.Tick");
        private static readonly Dictionary<Type, FieldInfo[]> SharedFieldCache = new Dictionary<Type, FieldInfo[]>();
        private const int MaxReferenceDepth = 8;

        [SerializeField] private BehaviorTreeAsset _tree;

        [Header("Running")]
        [SerializeField] private bool _startWhenEnabled = true;
        [Tooltip("When the tree finishes (Success or Failure), start again from the top.")]
        [SerializeField] private bool _restartWhenComplete = true;
        [Tooltip("Put variables back to their starting values on every restart.")]
        [SerializeField] private bool _resetVariablesOnRestart;
        [Tooltip("On: disabling this component pauses the tree, enabling resumes it. Off: disabling stops and resets it.")]
        [SerializeField] private bool _pauseWhenDisabled = true;

        [Header("Ticking")]
        [Tooltip("Decisions per second (movement and aiming stay smooth every frame). 0 = every frame.")]
        [Min(0f)]
        [SerializeField] private float _tickRate = 10f;
        [Tooltip("Don't think while the character is Dead, Stunned, Frozen or Paused.")]
        [SerializeField] private bool _pauseWhileIncapacitated = true;

        [Header("Level Of Detail")]
        [Tooltip("Think less often while every player is far away (and nothing is being chased).")]
        [SerializeField] private bool _distanceLod = true;
        [Tooltip("Beyond this distance from every player, use Far Tick Rate.")]
        [Min(0f)]
        [SerializeField] private float _lodDistance = 35f;
        [Tooltip("Ticks per second while far away.")]
        [Min(0.1f)]
        [SerializeField] private float _farTickRate = 2f;

        [Header("Gameplay Events")]
        [Tooltip("Send Damaged (number = damage, object = attacker), Died and Revived events from the Health on this AI.")]
        [SerializeField] private bool _sendHealthEvents = true;
        [Tooltip("Send TargetSpotted / TargetLost (object = the target) and HeardNoise (object = who made it) events from the AI Perception on this AI.")]
        [SerializeField] private bool _sendPerceptionEvents = true;

        [Header("Variable Overrides")]
        [Tooltip("Values for this AI only, replacing the tree's variables with the same name (e.g. this guard's patrol route).")]
        [SerializeReference] private List<SharedVariable> _variableOverrides = new List<SharedVariable>();

        /// <summary>The tree started (or restarted after being stopped).</summary>
        public event Action<BehaviorTreeRunner> TreeStarted;

        /// <summary>The whole tree finished with this result.</summary>
        public event Action<BehaviorTreeRunner, TaskStatus> TreeFinished;

        /// <summary>Any event this tree received.</summary>
        public event Action<BehaviorTreeRunner, BehaviorEvent> EventReceived;

        private BehaviorTreeAsset _instance;
        private readonly List<BehaviorTreeAsset> _subtreeInstances = new List<BehaviorTreeAsset>();
        private readonly List<Task> _tasks = new List<Task>();
        private readonly Dictionary<string, SharedVariable> _variables = new Dictionary<string, SharedVariable>();
        private readonly Dictionary<string, List<HasReceivedEvent>> _listeners = new Dictionary<string, List<HasReceivedEvent>>();
        private readonly Dictionary<string, List<Interrupt>> _interrupts = new Dictionary<string, List<Interrupt>>();

        private Character _character;
        private AIHealth _health;
        private DemonIncursion.AI.AIPerception _perception;
        private bool _built;
        private bool _running;
        private bool _manualPause;
        private bool _pausedState;
        private bool _restartRequested;
        private bool _stopRequested;
        private float _treeTime;
        private float _lastClock;
        private float _deltaTime;

        // ---------- State ----------

        public BehaviorTreeAsset Tree => _tree;

        /// <summary>This AI's runtime copy of the tree (null until started).</summary>
        public BehaviorTreeAsset Instance => _instance;

        public Character Character => _character;

        /// <summary>True while the tree is started (even if currently paused).</summary>
        public bool IsRunning => _running;

        public bool IsPaused => _pausedState;

        /// <summary>The result the tree last finished with (Inactive if it hasn't finished yet).</summary>
        public TaskStatus LastResult { get; private set; }

        /// <summary>The tree's own clock: seconds of running time, not counting pauses.</summary>
        public float TreeTime => _treeTime;

        /// <summary>Seconds between this tick and the previous one.</summary>
        public float DeltaTime => _deltaTime;

        public float TickRate
        {
            get => _tickRate;
            set => _tickRate = Mathf.Max(0f, value);
        }

        /// <summary>Seconds between ticks right now (slower while far from every player, see Level Of Detail).</summary>
        public float TickInterval
        {
            get
            {
                if (_tickRate <= 0f)
                    return 0f;

                IsFar = _distanceLod && IsFarFromPlayers();
                float rate = IsFar ? Mathf.Min(_tickRate, _farTickRate) : _tickRate;
                return 1f / rate;
            }
        }

        /// <summary>True while thinking at the far (slow) rate.</summary>
        public bool IsFar { get; private set; }

        private bool IsFarFromPlayers()
        {
            // Never slow down while fighting or searching
            if (_perception != null && _perception.HasTarget)
                return false;

            IReadOnlyList<Vector3> players = BehaviorTreeManager.PlayerPositions;
            if (players.Count == 0)
                return false;

            Vector3 position = transform.position;
            float limit = _lodDistance * _lodDistance;
            for (int i = 0; i < players.Count; i++)
            {
                if ((players[i] - position).sqrMagnitude <= limit)
                    return false;
            }

            return true;
        }

        /// <summary>Every task in this AI's copy of the tree (empty until started).</summary>
        public IReadOnlyList<Task> Tasks => _tasks;

        /// <summary>When set (by the graph editor's debugger), every task start, finish and abort is recorded here.</summary>
        public BehaviorDebugLog DebugLog { get; set; }

        /// <summary>Every enabled runner (used by the debugger's AI picker).</summary>
        public static IReadOnlyList<BehaviorTreeRunner> All => AllRunners;
        private static readonly List<BehaviorTreeRunner> AllRunners = new List<BehaviorTreeRunner>();

        /// <summary>This AI's variables by name (local + overrides; globals aren't listed).</summary>
        public IReadOnlyDictionary<string, SharedVariable> Variables => _variables;

        public List<SharedVariable> VariableOverrides => _variableOverrides;

        internal float NextTickTime { get; set; }

        internal bool ShouldPause =>
            _manualPause || (_pauseWhileIncapacitated && _character != null && _character.IsDead);

        // ---------- Control ----------

        /// <summary>Starts (or resumes) the tree.</summary>
        public void StartTree()
        {
            if (_tree == null)
            {
                Debug.LogWarning($"[Behavior Tree] '{name}' has no Behavior Tree asset.", this);
                return;
            }

            if (!_built)
                Build();

            if (!_built || _running)
                return;

            _running = true;
            _lastClock = Time.time;
            TreeStarted?.Invoke(this);
        }

        /// <summary>Stops the tree; running tasks are aborted. StartTree starts it again from the top.</summary>
        public void StopTree()
        {
            if (!_built)
                return;

            AbortAll();
            _running = false;
        }

        /// <summary>Stops everything and starts again from the top.</summary>
        public void RestartTree()
        {
            if (!_built)
            {
                StartTree();
                return;
            }

            AbortAll();

            if (_resetVariablesOnRestart)
            {
                Teardown();
                Build();
            }

            _running = _built;
        }

        /// <summary>Swaps to another tree (stops the current one).</summary>
        public void SetTree(BehaviorTreeAsset tree, bool start = true)
        {
            Teardown();
            _tree = tree;
            if (start && isActiveAndEnabled)
                StartTree();
        }

        /// <summary>Pause or resume by hand (on top of the automatic pause rules).</summary>
        public void Pause(bool paused) => _manualPause = paused;

        /// <summary>Restart at the end of this tick (safe to call from a task).</summary>
        public void RequestRestart() => _restartRequested = true;

        /// <summary>Stop at the end of this tick (safe to call from a task).</summary>
        public void RequestStop() => _stopRequested = true;

        // ---------- Variables ----------

        /// <summary>A variable by name: this AI's variables first, then the global variables. Null if none.</summary>
        public SharedVariable GetVariable(string variableName)
        {
            EnsureBuilt();
            if (_variables.TryGetValue(variableName, out SharedVariable variable))
                return variable;

            return BehaviorGlobalVariables.FindGlobal(variableName);
        }

        public T GetVariableValue<T>(string variableName, T fallback = default)
        {
            return GetVariable(variableName) is SharedVariable<T> typed ? typed.Value : fallback;
        }

        /// <summary>Sets a variable's value. Returns false if there's no variable of that name and type.</summary>
        public bool SetVariableValue<T>(string variableName, T value)
        {
            if (GetVariable(variableName) is SharedVariable<T> typed)
            {
                typed.Value = value;
                return true;
            }

            return false;
        }

        // ---------- Events ----------

        /// <summary>The last event this tree received (Get Event Data reads it).</summary>
        public BehaviorEvent LastEvent { get; private set; }

        /// <summary>Sends an event to this tree (Has Received Event tasks with that name react).</summary>
        public void SendEvent(string eventName, float number = 0f, GameObject obj = null)
        {
            SendEvent(new AIEvent(eventName, obj) { Number = number, Object = obj });
        }

        /// <summary>Sends an event with all its data (number, text, object, position, sender).</summary>
        public void SendEvent(AIEvent aiEvent)
        {
            if (string.IsNullOrEmpty(aiEvent.Name))
                return;

            var behaviorEvent = new BehaviorEvent(aiEvent);
            LastEvent = behaviorEvent;

            if (_listeners.TryGetValue(aiEvent.Name, out List<HasReceivedEvent> list))
            {
                for (int i = 0; i < list.Count; i++)
                    list[i].Receive(behaviorEvent);
            }

            EventReceived?.Invoke(this, behaviorEvent);
        }

        // ---------- Shared with state machines ----------

        bool IAIEventReceiver.IsStateMachine => false;
        bool IBehaviorVariableHost.IsStateMachine => false;

        /// <summary>Trees answer to their tree asset's name (or any name when empty).</summary>
        public bool MatchesName(string receiverName) =>
            string.IsNullOrEmpty(receiverName) || (_tree != null && _tree.name == receiverName);

        void IAIEventReceiver.ReceiveEvent(AIEvent aiEvent) => SendEvent(aiEvent);

        /// <summary>Raised for every global event (state machines listen to this, so trees and machines share global events).</summary>
        public static event Action<string, float, GameObject> GlobalEventSent;

        /// <summary>Same as <see cref="GlobalEventSent"/>, with all the data. State machines listen to this one.</summary>
        public static event Action<AIEvent> GlobalAIEventSent;

        /// <summary>Sends an event to every running tree and every state machine.</summary>
        public static void SendGlobalEvent(string eventName, float number = 0f, GameObject obj = null)
        {
            SendGlobalEvent(new AIEvent(eventName, obj) { Number = number, Object = obj });
        }

        public static void SendGlobalEvent(AIEvent aiEvent)
        {
            if (string.IsNullOrEmpty(aiEvent.Name))
                return;

            GlobalEventSent?.Invoke(aiEvent.Name, aiEvent.Number, aiEvent.Object);
            GlobalAIEventSent?.Invoke(aiEvent);

            IReadOnlyList<BehaviorTreeRunner> runners = BehaviorTreeManager.Runners;
            for (int i = runners.Count - 1; i >= 0; i--)
            {
                if (i < runners.Count && runners[i] != null)
                    runners[i].SendEvent(aiEvent);
            }
        }

        internal void AddEventListener(string eventName, HasReceivedEvent listener)
        {
            if (string.IsNullOrEmpty(eventName))
                return;

            if (!_listeners.TryGetValue(eventName, out List<HasReceivedEvent> list))
                _listeners[eventName] = list = new List<HasReceivedEvent>();

            list.Add(listener);
        }

        internal void RegisterInterrupt(string interruptName, Interrupt interrupt)
        {
            if (!_interrupts.TryGetValue(interruptName, out List<Interrupt> list))
                _interrupts[interruptName] = list = new List<Interrupt>();

            list.Add(interrupt);
        }

        internal void PerformInterruption(string interruptName, TaskStatus status)
        {
            if (!_interrupts.TryGetValue(interruptName, out List<Interrupt> list))
                return;

            for (int i = 0; i < list.Count; i++)
                list[i].DoInterrupt(status);
        }

        // ---------- Ticking ----------

        /// <summary>Runs the tree once. Normally called by the BehaviorTreeManager.</summary>
        public void Tick()
        {
            if (!_running || _instance == null)
                return;

            TickMarker.Begin();

            TaskStatus status = TaskRunner.Execute(_instance.Entry);

            if (status != TaskStatus.Running)
            {
                LastResult = status;
                TreeFinished?.Invoke(this, status);

                if (!_restartWhenComplete)
                    _running = false;
                else if (_resetVariablesOnRestart)
                    _restartRequested = true;
            }

            if (_stopRequested)
            {
                _stopRequested = false;
                _restartRequested = false;
                StopTree();
            }
            else if (_restartRequested)
            {
                _restartRequested = false;
                RestartTree();
            }

            TickMarker.End();
        }

        /// <summary>Called by the manager each frame the tree is due: advances the clock and ticks.</summary>
        internal void ManagerTick(float now)
        {
            _deltaTime = Mathf.Max(0f, now - _lastClock);
            _lastClock = now;
            _treeTime += _deltaTime;
            Tick();
        }

        /// <summary>Called by the manager while paused, so paused time isn't counted.</summary>
        internal void ManagerSkip(float now) => _lastClock = now;

        internal void UpdatePauseState(bool paused)
        {
            if (paused == _pausedState)
                return;

            _pausedState = paused;

            if (!_running)
                return;

            for (int i = 0; i < _tasks.Count; i++)
            {
                if (_tasks[i].IsRunning)
                    _tasks[i].OnPause(paused);
            }
        }

        // ---------- Building ----------

        private void EnsureBuilt()
        {
            if (!_built && _tree != null && Application.isPlaying)
                Build();
        }

        private void Build()
        {
            if (_tree == null)
                return;

            _instance = Instantiate(_tree);
            _instance.name = _tree.name + " (" + name + ")";

            _variables.Clear();
            AddVariables(_instance.Variables);

            _tasks.Clear();
            Collect(_instance.Entry, null, 0);

            // Per-AI overrides replace tree variables of the same name and type
            for (int i = 0; i < _variableOverrides.Count; i++)
            {
                SharedVariable overrideVariable = _variableOverrides[i];
                if (overrideVariable == null || string.IsNullOrEmpty(overrideVariable.Name))
                    continue;

                if (_variables.TryGetValue(overrideVariable.Name, out SharedVariable existing) && existing.GetType() != overrideVariable.GetType())
                {
                    Debug.LogWarning($"[Behavior Tree] Override '{overrideVariable.Name}' on '{name}' is a {overrideVariable.ValueType.Name}, but the tree's variable is a {existing.ValueType.Name}. Ignored.", this);
                    continue;
                }

                _variables[overrideVariable.Name] = overrideVariable.CloneVariable();
            }

            for (int i = 0; i < _tasks.Count; i++)
                _tasks[i].Initialize();

            for (int i = 0; i < _tasks.Count; i++)
                BindSharedFields(_tasks[i]);

            BuildAbortWatchers();

            _listeners.Clear();
            _interrupts.Clear();

            for (int i = 0; i < _tasks.Count; i++)
                _tasks[i].OnAwake();

            _built = true;
        }

        private void AddVariables(List<SharedVariable> variables)
        {
            for (int i = 0; i < variables.Count; i++)
            {
                SharedVariable variable = variables[i];
                if (variable != null && !string.IsNullOrEmpty(variable.Name) && !_variables.ContainsKey(variable.Name))
                    _variables.Add(variable.Name, variable);
            }
        }

        private void Collect(Task task, ParentTask parent, int depth)
        {
            if (task == null)
                return;

            task.Bind(this, parent);
            _tasks.Add(task);

            if (task is BehaviorTreeReference reference)
            {
                reference.SubtreeRoot = null;

                if (reference.tree != null)
                {
                    if (depth >= MaxReferenceDepth)
                    {
                        Debug.LogWarning($"[Behavior Tree] Behavior Tree Reference to '{reference.tree.name}' is nested too deep (a tree referencing itself?).", this);
                    }
                    else
                    {
                        BehaviorTreeAsset subtree = Instantiate(reference.tree);
                        _subtreeInstances.Add(subtree);
                        AddVariables(subtree.Variables); // same names are shared with this tree
                        reference.SubtreeRoot = subtree.Entry;
                        Collect(subtree.Entry, null, depth + 1);
                    }
                }
            }

            if (task is ParentTask parentTask)
            {
                for (int i = 0; i < parentTask.Children.Count; i++)
                    Collect(parentTask.Children[i], parentTask, depth);
            }

            var owned = new List<Task>();
            task.CollectOwnedTasks(owned);
            for (int i = 0; i < owned.Count; i++)
                Collect(owned[i], null, depth);
        }

        private void BindSharedFields(Task task)
        {
            FieldInfo[] fields = GetSharedFields(task.GetType());

            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo field = fields[i];
                object value = field.GetValue(task);

                // A list of settings (e.g. a Weighted Random Selector's weights): bind each element
                if (value is System.Collections.IList list)
                {
                    Type elementType = field.FieldType.IsGenericType ? field.FieldType.GetGenericArguments()[0] : typeof(SharedVariable);
                    for (int e = 0; e < list.Count; e++)
                    {
                        if (list[e] is SharedVariable element && Resolve(task, element, elementType) is SharedVariable bound)
                            list[e] = bound;
                    }

                    continue;
                }

                if (value is SharedVariable setting && Resolve(task, setting, field.FieldType) is SharedVariable variable)
                    field.SetValue(task, variable);
            }
        }

        /// <summary>The variable a setting points to, or null if it's a plain value (or the variable is missing / wrong type).</summary>
        private SharedVariable Resolve(Task task, SharedVariable setting, Type expected)
        {
            if (setting == null || !setting.IsShared || string.IsNullOrEmpty(setting.Name))
                return null;

            SharedVariable variable = _variables.TryGetValue(setting.Name, out SharedVariable local)
                ? local
                : BehaviorGlobalVariables.FindGlobal(setting.Name);

            if (variable == null)
            {
                Debug.LogWarning($"[Behavior Tree] '{task.DisplayName}' uses variable '{setting.Name}', which '{_tree.name}' doesn't have. Using the setting's own value.", this);
                return null;
            }

            if (!expected.IsInstanceOfType(variable))
            {
                Debug.LogWarning($"[Behavior Tree] '{task.DisplayName}' expects '{setting.Name}' to be a {expected.Name}, but it's a {variable.GetType().Name}.", this);
                return null;
            }

            return variable;
        }

        private static FieldInfo[] GetSharedFields(Type type)
        {
            if (SharedFieldCache.TryGetValue(type, out FieldInfo[] cached))
                return cached;

            var list = new List<FieldInfo>();
            for (Type current = type; current != null && current != typeof(object); current = current.BaseType)
            {
                FieldInfo[] declared = current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int i = 0; i < declared.Length; i++)
                {
                    Type fieldType = declared[i].FieldType;
                    bool single = typeof(SharedVariable).IsAssignableFrom(fieldType);
                    bool listOfSettings = fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(List<>) &&
                                          typeof(SharedVariable).IsAssignableFrom(fieldType.GetGenericArguments()[0]);
                    if (single || listOfSettings)
                        list.Add(declared[i]);
                }
            }

            cached = list.ToArray();
            SharedFieldCache[type] = cached;
            return cached;
        }

        private void BuildAbortWatchers()
        {
            var watchers = new List<CompositeTask>();

            for (int i = 0; i < _tasks.Count; i++)
            {
                if (!(_tasks[i] is CompositeTask composite))
                    continue;

                composite.LowerPriorityWatchers = new CompositeTask[composite.Children.Count][];

                for (int j = 0; j < composite.Children.Count; j++)
                {
                    watchers.Clear();
                    CollectWatchers(composite.Children[j], watchers);
                    composite.LowerPriorityWatchers[j] = watchers.Count > 0 ? watchers.ToArray() : null;
                }
            }
        }

        private static void CollectWatchers(Task task, List<CompositeTask> results)
        {
            if (task == null || task.Disabled)
                return;

            if (task is CompositeTask composite && composite.SupportsAborts && (composite.AbortType & AbortType.LowerPriority) != 0)
                results.Add(composite);

            if (task is ParentTask parent)
            {
                for (int i = 0; i < parent.Children.Count; i++)
                    CollectWatchers(parent.Children[i], results);
            }
        }

        private void AbortAll()
        {
            if (_instance != null)
                TaskRunner.Abort(_instance.Entry);
        }

        private void Teardown()
        {
            AbortAll();
            _running = false;
            _built = false;
            _tasks.Clear();
            _variables.Clear();
            _listeners.Clear();
            _interrupts.Clear();

            if (_instance != null)
                Destroy(_instance);
            _instance = null;

            for (int i = 0; i < _subtreeInstances.Count; i++)
            {
                if (_subtreeInstances[i] != null)
                    Destroy(_subtreeInstances[i]);
            }

            _subtreeInstances.Clear();
        }

        // ---------- Gameplay events ----------

        private void OnDamaged(DamageInfo info, float taken) => SendEvent("Damaged", taken, info.Instigator);
        private void OnDied(DamageInfo info) => SendEvent("Died", 0f, info.Instigator);
        private void OnRevived() => SendEvent("Revived");
        private void OnTargetSpotted(Character target) => SendEvent("TargetSpotted", 0f, target != null ? target.gameObject : null);
        private void OnTargetLost(Character target) => SendEvent("TargetLost", 0f, target != null ? target.gameObject : null);
        private void OnNoiseHeard(Vector3 position, GameObject instigator) => SendEvent("HeardNoise", 0f, instigator);

        // ---------- Unity ----------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            AllRunners.Clear();
            GlobalEventSent = null;
            GlobalAIEventSent = null;
        }

        private void Awake()
        {
            _character = GetComponentInParent<Character>();
            _health = this.FindAIHealth();
            _perception = GetComponentInParent<DemonIncursion.AI.AIPerception>();
        }

        private void OnEnable()
        {
            if (_health != null && _sendHealthEvents)
            {
                _health.Damaged += OnDamaged;
                _health.Died += OnDied;
                _health.Revived += OnRevived;
            }

            if (_perception != null && _sendPerceptionEvents)
            {
                _perception.TargetSpotted += OnTargetSpotted;
                _perception.TargetLost += OnTargetLost;
                _perception.NoiseHeard += OnNoiseHeard;
            }

            BehaviorTreeManager.Register(this);
            if (!AllRunners.Contains(this))
                AllRunners.Add(this);
            _lastClock = Time.time;

            if (!_built && _startWhenEnabled)
                StartTree();
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.Damaged -= OnDamaged;
                _health.Died -= OnDied;
                _health.Revived -= OnRevived;
            }

            if (_perception != null)
            {
                _perception.TargetSpotted -= OnTargetSpotted;
                _perception.TargetLost -= OnTargetLost;
                _perception.NoiseHeard -= OnNoiseHeard;
            }

            BehaviorTreeManager.Unregister(this);
            AllRunners.Remove(this);

            if (_pauseWhenDisabled)
            {
                // Running tasks get OnPause(true) now and OnPause(false) when the manager resumes the tree
                UpdatePauseState(true);
            }
            else
            {
                Teardown();
            }
        }

        private void OnDestroy()
        {
            Teardown();
        }
    }
}
