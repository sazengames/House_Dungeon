// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
// Execution ideas from MonoBehaviourTree by Qriva (MIT) and Behavior Designer (design reference only).
using System;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>
    /// Base of every node in a behavior tree. Write a new task like a small MonoBehaviour:
    /// override <see cref="OnStart"/>, <see cref="OnUpdate"/> (return Running, Success or Failure)
    /// and <see cref="OnEnd"/>. Public / [SerializeField] fields become the node's settings;
    /// use SharedFloat, SharedBool... for settings that can come from a variable.
    ///
    /// Tasks are plain C# objects stored in a <see cref="BehaviorTreeAsset"/>. Each AI gets its own
    /// copy when it starts, so fields can hold per-AI state.
    /// </summary>
    [Serializable]
    public abstract class Task
    {
        [SerializeField, HideInInspector] private string _id = Guid.NewGuid().ToString("N");
        [SerializeField, HideInInspector] private Vector2 _position;
        [SerializeField, HideInInspector] private string _comment = "";
        [SerializeField, HideInInspector] private bool _breakpoint;
        [SerializeField, HideInInspector] private bool _collapsed;

        [Tooltip("Name shown on the node. Empty = the task type.")]
        [SerializeField] private string _name = "";

        [Tooltip("Skip this task as if it weren't there.")]
        [SerializeField] private bool _disabled;

        // ---------- Authoring data (editor) ----------

        /// <summary>Unique ID (stable across saves). Used by the editor and debugger.</summary>
        public string Id => _id;

        public Vector2 Position { get => _position; set => _position = value; }
        public string Comment { get => _comment; set => _comment = value ?? ""; }
        public bool Breakpoint { get => _breakpoint; set => _breakpoint = value; }

        /// <summary>Editor: the node's children are hidden in the graph.</summary>
        public bool Collapsed { get => _collapsed; set => _collapsed = value; }
        public string CustomName { get => _name; set => _name = value ?? ""; }
        public bool Disabled { get => _disabled; set => _disabled = value; }

        /// <summary>Gives the task a new ID (used when duplicating in the editor).</summary>
        public void RegenerateId() => _id = Guid.NewGuid().ToString("N");

        public string DisplayName => string.IsNullOrEmpty(_name) ? Nicify(GetType().Name) : _name;

        // ---------- Runtime ----------

        [NonSerialized] private BehaviorTreeRunner _owner;
        [NonSerialized] private ParentTask _parent;
        [NonSerialized] private TaskStatus _status;
        [NonSerialized] private bool _isRunning;
        [NonSerialized] private TaskStatus _lastResult;
        [NonSerialized] private int _lastChangeFrame = -1000;

        /// <summary>The Behavior Tree Runner running this task.</summary>
        public BehaviorTreeRunner Owner => _owner;

        public ParentTask Parent => _parent;

        /// <summary>Last result (Running while running; Inactive if never run or aborted).</summary>
        public TaskStatus Status => _status;

        public bool IsRunning => _isRunning;

        /// <summary>The last finished result (Success/Failure), kept after the task resets. Inactive if it never finished.</summary>
        public TaskStatus LastResult => _lastResult;

        /// <summary>Time.frameCount when this task last started, finished or was aborted (debugger highlight).</summary>
        public int LastChangeFrame => _lastChangeFrame;

        public GameObject gameObject => _owner != null ? _owner.gameObject : null;
        public Transform transform => _owner != null ? _owner.transform : null;

        /// <summary>The Character this tree drives (on the runner's object or a parent), or null.</summary>
        public Character Character => _owner != null ? _owner.Character : null;

        /// <summary>The tree's clock in seconds (doesn't advance while the tree is paused).</summary>
        public float TreeTime => _owner != null ? _owner.TreeTime : Time.time;

        /// <summary>Seconds since the tree's previous tick.</summary>
        public float DeltaTime => _owner != null ? _owner.DeltaTime : Time.deltaTime;

        // ---------- Overridables ----------

        /// <summary>Once, when the AI's tree is created. Cache components here.</summary>
        public virtual void OnAwake() { }

        /// <summary>Each time the task starts running.</summary>
        public virtual void OnStart() { }

        /// <summary>Every tick while running. Return Running to continue next tick.</summary>
        public abstract TaskStatus OnUpdate();

        /// <summary>When the task finishes or is aborted.</summary>
        public virtual void OnEnd() { }

        /// <summary>The tree was paused (true) or resumed (false) while this task was running.</summary>
        public virtual void OnPause(bool paused) { }

        /// <summary>For the Utility Selector: how much this branch wants to run right now.</summary>
        public virtual float GetUtility() => 0f;

        /// <summary>For the Priority Selector: higher runs first.</summary>
        public virtual float GetPriority() => 0f;

        /// <summary>One short line describing the settings, shown on the node (e.g. "2 s").</summary>
        public virtual string GetSummary() => string.Empty;

        // ---------- Internals (used by the runner) ----------

        internal void Bind(BehaviorTreeRunner owner, ParentTask parent)
        {
            _owner = owner;
            _parent = parent;
        }

        /// <summary>Set up runtime arrays etc. before OnAwake. Called once.</summary>
        internal virtual void Initialize() { }

        /// <summary>Reset per-run state before OnStart.</summary>
        internal virtual void ResetRuntimeState() { }

        /// <summary>Extra tasks owned by this one that aren't children (e.g. a Conditional Evaluator's condition).</summary>
        internal virtual void CollectOwnedTasks(List<Task> results) { }

        /// <summary>Abort running children (parents and task containers override).</summary>
        internal virtual void AbortRunningChildren() { }

        internal void SetStatus(TaskStatus status) => _status = status;
        internal void MarkChanged() => _lastChangeFrame = Time.frameCount;
        internal void SetLastResult(TaskStatus result) => _lastResult = result;
        internal void SetRunning(bool running) => _isRunning = running;

        private static string Nicify(string typeName)
        {
            var chars = new System.Text.StringBuilder(typeName.Length + 4);
            for (int i = 0; i < typeName.Length; i++)
            {
                char c = typeName[i];
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(typeName[i - 1]))
                    chars.Append(' ');
                chars.Append(c);
            }

            return chars.ToString();
        }
    }

    /// <summary>A task that does something (move, shoot, wait). No children.</summary>
    [Serializable]
    public abstract class ActionTask : Task
    {
    }

    /// <summary>
    /// A task that checks something and returns Success (true) or Failure (false). No children.
    /// Composites with Conditional Aborts re-check these while other tasks run, so keep them quick
    /// and side-effect free.
    /// </summary>
    [Serializable]
    public abstract class ConditionalTask : Task
    {
        /// <summary>Re-check without the start/end lifecycle (used by conditional aborts).</summary>
        public virtual TaskStatus Reevaluate()
        {
            TaskStatus status = OnUpdate();
            return status == TaskStatus.Success ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    /// <summary>A task with children: composites (Sequence, Selector...) and decorators (Inverter, Repeater...).</summary>
    [Serializable]
    public abstract class ParentTask : Task
    {
        // Not [HideInInspector]: that would hide the settings of every connected child in the editors
        [SerializeReference] private List<Task> _children = new List<Task>();

        /// <summary>Children in run order (left to right in the graph).</summary>
        public List<Task> Children => _children;

        /// <summary>How many children this task can have.</summary>
        public virtual int MaxChildren => int.MaxValue;

        protected bool IsChildActive(int index)
        {
            Task child = _children[index];
            return child != null && !child.Disabled;
        }

        protected TaskStatus RunChild(int index) => TaskRunner.Execute(_children[index]);

        protected void AbortChild(int index)
        {
            if (index >= 0 && index < _children.Count)
                TaskRunner.Abort(_children[index]);
        }

        internal override void AbortRunningChildren()
        {
            for (int i = 0; i < _children.Count; i++)
            {
                if (_children[i] != null && _children[i].IsRunning)
                    TaskRunner.Abort(_children[i]);
            }
        }
    }

    /// <summary>
    /// Runs several children in some order (Sequence, Selector, Parallel...).
    /// Sequence and Selector support Conditional Aborts.
    /// </summary>
    [Serializable]
    public abstract class CompositeTask : ParentTask
    {
        [Tooltip("React while other tasks run: re-check this composite's Conditional children and restart here if one changes.")]
        [SerializeField] private AbortType _abortType = AbortType.None;

        [NonSerialized] private TaskStatus[] _conditionalStatus;
        [NonSerialized] internal CompositeTask[][] LowerPriorityWatchers;

        public AbortType AbortType
        {
            get => _abortType;
            set => _abortType = value;
        }

        /// <summary>False for composites whose order isn't fixed (random, utility), which don't use aborts.</summary>
        public virtual bool SupportsAborts => true;

        public override string GetSummary() => _abortType != AbortType.None && SupportsAborts ? $"Abort: {_abortType}" : string.Empty;

        internal override void Initialize()
        {
            _conditionalStatus = new TaskStatus[Children.Count];
        }

        internal override void ResetRuntimeState()
        {
            if (_conditionalStatus != null)
                Array.Clear(_conditionalStatus, 0, _conditionalStatus.Length);
        }

        /// <summary>Remember what a Conditional child answered, for conditional aborts.</summary>
        protected void RecordResult(int index, TaskStatus status)
        {
            if (_conditionalStatus != null && index < _conditionalStatus.Length && Children[index] is ConditionalTask)
                _conditionalStatus[index] = status;
        }

        /// <summary>
        /// While child <paramref name="runningIndex"/> runs: should an earlier branch take over?
        /// Returns the index to restart from, or -1.
        /// </summary>
        protected int CheckAborts(int runningIndex)
        {
            if (!SupportsAborts || runningIndex <= 0)
                return -1;

            // Self: my own earlier conditionals
            if ((_abortType & AbortType.Self) != 0)
            {
                for (int i = 0; i < runningIndex; i++)
                {
                    if (ConditionalChanged(i))
                        return i;
                }
            }

            // Lower Priority: composites inside my earlier branches that watch the branches after them
            if (LowerPriorityWatchers != null)
            {
                for (int j = 0; j < runningIndex && j < LowerPriorityWatchers.Length; j++)
                {
                    CompositeTask[] watchers = LowerPriorityWatchers[j];
                    if (watchers == null)
                        continue;

                    for (int w = 0; w < watchers.Length; w++)
                    {
                        if (watchers[w].AnyConditionalChanged())
                            return j;
                    }
                }
            }

            return -1;
        }

        internal bool AnyConditionalChanged()
        {
            if (_conditionalStatus == null)
                return false;

            for (int i = 0; i < _conditionalStatus.Length; i++)
            {
                if (ConditionalChanged(i))
                    return true;
            }

            return false;
        }

        private bool ConditionalChanged(int index)
        {
            if (_conditionalStatus == null || index >= _conditionalStatus.Length)
                return false;

            TaskStatus previous = _conditionalStatus[index];
            if (previous == TaskStatus.Inactive)
                return false; // never evaluated, nothing to compare with

            if (!(Children[index] is ConditionalTask conditional) || conditional.Disabled)
                return false;

            return conditional.Reevaluate() != previous;
        }
    }

    /// <summary>Changes how exactly one child runs or what it returns (Inverter, Repeater, Cooldown...).</summary>
    [Serializable]
    public abstract class DecoratorTask : ParentTask
    {
        public override int MaxChildren => 1;

        protected Task Child => Children.Count > 0 ? Children[0] : null;

        protected bool HasActiveChild => Children.Count > 0 && IsChildActive(0);

        /// <summary>Runs the child (Failure if there's no enabled child).</summary>
        protected TaskStatus RunDecoratedChild() => HasActiveChild ? RunChild(0) : TaskStatus.Failure;
    }

    /// <summary>The root of every tree (the "Entry" node). Runs its single child.</summary>
    [Serializable]
    [HideInTaskMenu]
    [TaskDescription("Where the tree starts.")]
    public sealed class EntryTask : ParentTask
    {
        public override int MaxChildren => 1;

        public override TaskStatus OnUpdate()
        {
            if (Children.Count == 0 || !IsChildActive(0))
                return TaskStatus.Failure;

            return RunChild(0);
        }
    }

    /// <summary>Starts, runs and aborts tasks with the right lifecycle calls.</summary>
    public static class TaskRunner
    {
        /// <summary>Runs a task for one tick (calls OnStart the first time). Inactive for disabled tasks.</summary>
        public static TaskStatus Execute(Task task)
        {
            if (task == null || task.Disabled)
                return TaskStatus.Inactive;

            if (!task.IsRunning)
            {
                task.SetRunning(true);
                task.SetStatus(TaskStatus.Running);
                task.ResetRuntimeState();
                task.MarkChanged();
                task.OnStart();
                task.Owner?.DebugLog?.Add(task, TaskStatus.Running, BehaviorDebugEntryKind.Started);

                if (task.Breakpoint)
                {
                    Debug.Log($"[Behavior Tree] Breakpoint: {task.DisplayName}", task.Owner);
                    BehaviorDebug.RaiseBreakpoint(task.Owner, task);
                    Debug.Break();
                }
            }

            TaskStatus status = task.OnUpdate();
            if (status == TaskStatus.Inactive)
                status = TaskStatus.Failure;

            task.SetStatus(status);

            if (status != TaskStatus.Running)
            {
                task.SetRunning(false);
                task.SetLastResult(status);
                task.MarkChanged();
                task.OnEnd();
                task.Owner?.DebugLog?.Add(task, status, BehaviorDebugEntryKind.Finished);
            }

            return status;
        }

        /// <summary>Stops a running task (and its running children). Its status becomes Inactive.</summary>
        public static void Abort(Task task)
        {
            if (task == null || !task.IsRunning)
                return;

            task.AbortRunningChildren();
            task.SetRunning(false);
            task.SetStatus(TaskStatus.Inactive);
            task.MarkChanged();
            task.OnEnd();
            task.Owner?.DebugLog?.Add(task, TaskStatus.Inactive, BehaviorDebugEntryKind.Aborted);
        }
    }
}
