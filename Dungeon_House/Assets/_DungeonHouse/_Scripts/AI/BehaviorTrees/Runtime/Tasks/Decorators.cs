// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
// Decorator set modelled on Behavior Designer's (design reference only; code written for SazenEngine).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("Flips the child's result: Success becomes Failure and Failure becomes Success.")]
    public class Inverter : DecoratorTask
    {
        public override TaskStatus OnUpdate()
        {
            TaskStatus status = RunDecoratedChild();
            if (status == TaskStatus.Success) return TaskStatus.Failure;
            if (status == TaskStatus.Failure) return TaskStatus.Success;
            return status;
        }
    }

    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("Always succeeds once the child finishes, whatever the child returned.")]
    public class ReturnSuccess : DecoratorTask
    {
        public override TaskStatus OnUpdate()
        {
            TaskStatus status = RunDecoratedChild();
            return status == TaskStatus.Running ? TaskStatus.Running : TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("Always fails once the child finishes, whatever the child returned.")]
    public class ReturnFailure : DecoratorTask
    {
        public override TaskStatus OnUpdate()
        {
            TaskStatus status = RunDecoratedChild();
            return status == TaskStatus.Running ? TaskStatus.Running : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("Runs the child several times, or forever. The child restarts on the next tick each time.")]
    public class Repeater : DecoratorTask
    {
        [Tooltip("How many times to run the child (ignored when Repeat Forever is on).")]
        public SharedInt count = 2;
        public SharedBool repeatForever = true;
        [Tooltip("Stop (and fail) as soon as the child fails.")]
        public SharedBool endOnFailure = false;

        [NonSerialized] private int _done;

        internal override void ResetRuntimeState() => _done = 0;

        public override string GetSummary() => repeatForever.Value && !repeatForever.IsShared ? "Forever" : $"× {count}";

        public override TaskStatus OnUpdate()
        {
            TaskStatus status = RunDecoratedChild();
            if (status == TaskStatus.Running)
                return TaskStatus.Running;

            if (status == TaskStatus.Failure && endOnFailure.Value)
                return TaskStatus.Failure;

            _done++;
            if (!repeatForever.Value && _done >= count.Value)
                return TaskStatus.Success;

            // Restart the child next tick (also keeps an instant child from looping forever in one tick)
            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("Runs the child again and again until it succeeds.")]
    public class UntilSuccess : DecoratorTask
    {
        public override TaskStatus OnUpdate()
        {
            TaskStatus status = RunDecoratedChild();
            return status == TaskStatus.Success ? TaskStatus.Success : TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("Runs the child again and again until it fails, then succeeds.")]
    public class UntilFailure : DecoratorTask
    {
        public override TaskStatus OnUpdate()
        {
            TaskStatus status = RunDecoratedChild();
            return status == TaskStatus.Failure ? TaskStatus.Success : TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("After the child finishes, it can't run again until the cooldown is over (fails meanwhile). E.g. \"attack at most every 2 seconds\".")]
    public class Cooldown : DecoratorTask
    {
        [Tooltip("Seconds.")]
        public SharedFloat duration = 2f;
        [Tooltip("Only start the cooldown after the child succeeded.")]
        public SharedBool onlyAfterSuccess = false;

        [NonSerialized] private float _readyAt = float.NegativeInfinity;

        public override string GetSummary() => $"{duration} s";

        /// <summary>Seconds left (0 = ready).</summary>
        public float Remaining => Mathf.Max(0f, _readyAt - TreeTime);

        public override TaskStatus OnUpdate()
        {
            bool childRunning = Child != null && Child.IsRunning;
            if (!childRunning && TreeTime < _readyAt)
                return TaskStatus.Failure;

            TaskStatus status = RunDecoratedChild();
            if (status != TaskStatus.Running && (!onlyAfterSuccess.Value || status == TaskStatus.Success))
                _readyAt = TreeTime + duration.Value;

            return status;
        }
    }

    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("Stops the child if it runs longer than the time limit.")]
    public class TimeLimit : DecoratorTask
    {
        [Tooltip("Seconds.")]
        public SharedFloat limit = 5f;
        [Tooltip("What to return when time runs out.")]
        public TaskStatus resultOnTimeout = TaskStatus.Failure;

        [NonSerialized] private float _endTime;

        public override string GetSummary() => $"{limit} s";

        public override void OnStart() => _endTime = TreeTime + limit.Value;

        public override TaskStatus OnUpdate()
        {
            if (TreeTime >= _endTime)
            {
                AbortRunningChildren();
                return resultOnTimeout == TaskStatus.Success ? TaskStatus.Success : TaskStatus.Failure;
            }

            return RunDecoratedChild();
        }
    }

    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("Only runs the child while its Condition passes. With Reevaluate on, the condition is checked every tick and the child is stopped when it fails.")]
    public class ConditionalEvaluator : DecoratorTask
    {
        [SerializeReference] public ConditionalTask condition;
        [Tooltip("Check the condition every tick while the child runs (not only at the start).")]
        public SharedBool reevaluate = true;

        public override string GetSummary() => condition != null ? (reevaluate.Value ? "While " : "If ") + condition.DisplayName : "No condition";

        internal override void CollectOwnedTasks(List<Task> results)
        {
            if (condition != null)
                results.Add(condition);
        }

        public override TaskStatus OnUpdate()
        {
            bool childRunning = Child != null && Child.IsRunning;

            if (!childRunning || reevaluate.Value)
            {
                TaskStatus check = condition != null ? TaskRunner.Execute(condition) : TaskStatus.Success;
                if (check == TaskStatus.Running)
                    return TaskStatus.Running;

                if (check != TaskStatus.Success)
                {
                    AbortRunningChildren();
                    return TaskStatus.Failure;
                }
            }

            return RunDecoratedChild();
        }

        internal override void AbortRunningChildren()
        {
            base.AbortRunningChildren();
            if (condition != null && condition.IsRunning)
                TaskRunner.Abort(condition);
        }
    }

    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("Runs the child until a Perform Interruption task (anywhere in this tree) interrupts it by name; then stops the child and returns the interruption's result.")]
    public class Interrupt : DecoratorTask
    {
        [Tooltip("Perform Interruption tasks with this name stop this branch.")]
        public string interruptName = "Interrupt";

        [NonSerialized] private bool _interrupted;
        [NonSerialized] private TaskStatus _interruptStatus;

        public override string GetSummary() => interruptName;

        public override void OnAwake() => Owner.RegisterInterrupt(interruptName, this);

        internal override void ResetRuntimeState() => _interrupted = false;

        /// <summary>Stop the child on this branch's next tick and return <paramref name="status"/>.</summary>
        public void DoInterrupt(TaskStatus status)
        {
            if (!IsRunning)
                return;

            _interrupted = true;
            _interruptStatus = status == TaskStatus.Success ? TaskStatus.Success : TaskStatus.Failure;
        }

        public override TaskStatus OnUpdate()
        {
            if (_interrupted)
            {
                _interrupted = false;
                AbortRunningChildren();
                return _interruptStatus;
            }

            return RunDecoratedChild();
        }
    }

    [Serializable]
    [TaskCategory("Decorators")]
    [TaskDescription("Limits how many AIs (or branches) can run this child at the same time, e.g. \"at most 2 enemies attack at once\". Guards with the same name share the limit across all trees.")]
    public class TaskGuard : DecoratorTask
    {
        [Tooltip("Guards with the same name share one limit, across every AI.")]
        public string guardName = "Attack";
        [Min(1)]
        public int maxAtOnce = 2;
        [Tooltip("When full: keep waiting (Running) instead of failing straight away.")]
        public bool waitUntilAvailable;

        private static readonly Dictionary<string, int> InUse = new Dictionary<string, int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => InUse.Clear();

        [NonSerialized] private bool _holding;

        public override string GetSummary() => $"{guardName} (max {maxAtOnce})";

        /// <summary>How many are currently using this guard name.</summary>
        public static int CountInUse(string name) => InUse.TryGetValue(name, out int count) ? count : 0;

        public override TaskStatus OnUpdate()
        {
            if (!_holding)
            {
                int used = CountInUse(guardName);
                if (used >= maxAtOnce)
                    return waitUntilAvailable ? TaskStatus.Running : TaskStatus.Failure;

                InUse[guardName] = used + 1;
                _holding = true;
            }

            return RunDecoratedChild();
        }

        public override void OnEnd() => Release();

        private void Release()
        {
            if (!_holding)
                return;

            _holding = false;
            int used = CountInUse(guardName);
            InUse[guardName] = Mathf.Max(0, used - 1);
        }
    }
}
