// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
// Composite set modelled on Behavior Designer's (design reference only; code written for SazenEngine).
using System;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    // ======================================================================
    // Sequence / Selector (support conditional aborts)
    // ======================================================================

    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("Runs children left to right until one fails (an \"and\"). Succeeds if all succeed.")]
    public class Sequence : CompositeTask
    {
        [NonSerialized] private int _current;

        internal override void ResetRuntimeState()
        {
            base.ResetRuntimeState();
            _current = 0;
        }

        public override TaskStatus OnUpdate()
        {
            CheckForAbort();

            while (_current < Children.Count)
            {
                if (!IsChildActive(_current))
                {
                    _current++;
                    continue;
                }

                TaskStatus status = RunChild(_current);
                RecordResult(_current, status);

                if (status == TaskStatus.Running)
                    return TaskStatus.Running;

                if (status == TaskStatus.Failure)
                    return TaskStatus.Failure;

                _current++;
            }

            return TaskStatus.Success;
        }

        private void CheckForAbort()
        {
            if (_current <= 0 || _current >= Children.Count || Children[_current] == null || !Children[_current].IsRunning)
                return;

            int restart = CheckAborts(_current);
            if (restart < 0)
                return;

            AbortChild(_current);
            _current = restart;
        }
    }

    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("Runs children left to right until one succeeds (an \"or\"). Fails if all fail.")]
    public class Selector : CompositeTask
    {
        [NonSerialized] private int _current;

        internal override void ResetRuntimeState()
        {
            base.ResetRuntimeState();
            _current = 0;
        }

        public override TaskStatus OnUpdate()
        {
            if (_current > 0 && _current < Children.Count && Children[_current] != null && Children[_current].IsRunning)
            {
                int restart = CheckAborts(_current);
                if (restart >= 0)
                {
                    AbortChild(_current);
                    _current = restart;
                }
            }

            while (_current < Children.Count)
            {
                if (!IsChildActive(_current))
                {
                    _current++;
                    continue;
                }

                TaskStatus status = RunChild(_current);
                RecordResult(_current, status);

                if (status == TaskStatus.Running)
                    return TaskStatus.Running;

                if (status == TaskStatus.Success)
                    return TaskStatus.Success;

                _current++;
            }

            return TaskStatus.Failure;
        }
    }

    // ======================================================================
    // Parallel family
    // ======================================================================

    /// <summary>Base for composites that run all children at once.</summary>
    [Serializable]
    public abstract class ParallelBase : CompositeTask
    {
        [NonSerialized] protected TaskStatus[] ChildStatus;

        public override bool SupportsAborts => false;

        internal override void Initialize()
        {
            base.Initialize();
            ChildStatus = new TaskStatus[Children.Count];
        }

        internal override void ResetRuntimeState()
        {
            base.ResetRuntimeState();
            if (ChildStatus != null)
                Array.Clear(ChildStatus, 0, ChildStatus.Length);
        }

        /// <summary>Ticks every unfinished child once. Returns how many are still running.</summary>
        protected int TickChildren(out int successes, out int failures, out int firstFinished, out TaskStatus firstFinishedStatus)
        {
            int running = 0;
            successes = 0;
            failures = 0;
            firstFinished = -1;
            firstFinishedStatus = TaskStatus.Inactive;

            for (int i = 0; i < Children.Count; i++)
            {
                if (!IsChildActive(i))
                    continue;

                if (ChildStatus[i] != TaskStatus.Success && ChildStatus[i] != TaskStatus.Failure)
                {
                    TaskStatus status = RunChild(i);
                    ChildStatus[i] = status;

                    if (status != TaskStatus.Running && firstFinished < 0)
                    {
                        firstFinished = i;
                        firstFinishedStatus = status;
                    }
                }

                switch (ChildStatus[i])
                {
                    case TaskStatus.Running: running++; break;
                    case TaskStatus.Success: successes++; break;
                    case TaskStatus.Failure: failures++; break;
                }
            }

            return running;
        }
    }

    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("Runs all children at the same time. Fails as soon as one fails (the rest are stopped); succeeds when all succeed.")]
    public class Parallel : ParallelBase
    {
        public override TaskStatus OnUpdate()
        {
            int running = TickChildren(out _, out int failures, out _, out _);

            if (failures > 0)
            {
                AbortRunningChildren();
                return TaskStatus.Failure;
            }

            return running > 0 ? TaskStatus.Running : TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("Runs all children at the same time. Succeeds as soon as one succeeds (the rest are stopped); fails when all fail.")]
    public class ParallelSelector : ParallelBase
    {
        public override TaskStatus OnUpdate()
        {
            int running = TickChildren(out int successes, out _, out _, out _);

            if (successes > 0)
            {
                AbortRunningChildren();
                return TaskStatus.Success;
            }

            return running > 0 ? TaskStatus.Running : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("Runs all children at the same time and finishes with the result of whichever finishes first (the rest are stopped).")]
    public class ParallelComplete : ParallelBase
    {
        public override TaskStatus OnUpdate()
        {
            int running = TickChildren(out _, out _, out int first, out TaskStatus firstStatus);

            if (first >= 0)
            {
                AbortRunningChildren();
                return firstStatus;
            }

            return running > 0 ? TaskStatus.Running : TaskStatus.Failure;
        }
    }

    // ======================================================================
    // Ordered by something other than position
    // ======================================================================

    /// <summary>Base for Sequence / Selector variants that run children in a computed order.</summary>
    [Serializable]
    public abstract class OrderedCompositeBase : CompositeTask
    {
        [NonSerialized] protected int[] Order;
        [NonSerialized] protected int Current;

        public override bool SupportsAborts => false;

        /// <summary>True: stop at the first Success (selector). False: stop at the first Failure (sequence).</summary>
        protected abstract bool StopOnSuccess { get; }

        /// <summary>Fill <see cref="Order"/> for a new run.</summary>
        protected abstract void BuildOrder();

        internal override void Initialize()
        {
            base.Initialize();
            Order = new int[Children.Count];
        }

        internal override void ResetRuntimeState()
        {
            base.ResetRuntimeState();
            Current = 0;
            for (int i = 0; i < Order.Length; i++)
                Order[i] = i;
            BuildOrder();
        }

        public override TaskStatus OnUpdate()
        {
            while (Current < Order.Length)
            {
                int index = Order[Current];
                if (!IsChildActive(index))
                {
                    Current++;
                    continue;
                }

                TaskStatus status = RunChild(index);
                if (status == TaskStatus.Running)
                    return TaskStatus.Running;

                if (StopOnSuccess && status == TaskStatus.Success)
                    return TaskStatus.Success;

                if (!StopOnSuccess && status == TaskStatus.Failure)
                    return TaskStatus.Failure;

                Current++;
            }

            return StopOnSuccess ? TaskStatus.Failure : TaskStatus.Success;
        }

        protected void Shuffle()
        {
            for (int i = Order.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (Order[i], Order[j]) = (Order[j], Order[i]);
            }
        }
    }

    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("Like a Selector, but tries the children in a random order each time.")]
    public class RandomSelector : OrderedCompositeBase
    {
        protected override bool StopOnSuccess => true;
        protected override void BuildOrder() => Shuffle();
    }

    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("Like a Sequence, but runs the children in a random order each time.")]
    public class RandomSequence : OrderedCompositeBase
    {
        protected override bool StopOnSuccess => false;
        protected override void BuildOrder() => Shuffle();
    }

    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("Like a Selector, but tries children in order of their priority (highest first, from each task's GetPriority).")]
    public class PrioritySelector : OrderedCompositeBase
    {
        protected override bool StopOnSuccess => true;

        protected override void BuildOrder()
        {
            // Insertion sort, highest priority first (no allocations)
            for (int i = 1; i < Order.Length; i++)
            {
                int key = Order[i];
                float keyPriority = Priority(key);
                int j = i - 1;
                while (j >= 0 && Priority(Order[j]) < keyPriority)
                {
                    Order[j + 1] = Order[j];
                    j--;
                }

                Order[j + 1] = key;
            }
        }

        private float Priority(int index) => Children[index] != null ? Children[index].GetPriority() : float.MinValue;
    }

    // ======================================================================
    // Re-evaluating selectors
    // ======================================================================

    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("A Selector that re-tries the higher priority (left) children every tick, and switches to one as soon as it stops failing. Works with any task, not only conditionals.")]
    public class SelectorEvaluator : CompositeTask
    {
        [NonSerialized] private int _current = -1;

        public override bool SupportsAborts => false;

        internal override void ResetRuntimeState()
        {
            base.ResetRuntimeState();
            _current = -1;
        }

        public override TaskStatus OnUpdate()
        {
            for (int i = 0; i < Children.Count; i++)
            {
                if (!IsChildActive(i))
                    continue;

                bool isCurrent = i == _current;
                TaskStatus status = RunChild(i);

                if (status == TaskStatus.Failure)
                {
                    if (isCurrent)
                        _current = -1;
                    continue;
                }

                // A higher priority child is now running or succeeded: stop the lower one
                if (_current > i)
                    AbortChild(_current);

                _current = status == TaskStatus.Running ? i : -1;
                return status;
            }

            return TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("Runs the child with the highest utility (each task's GetUtility), re-checked every tick. Switches when another child becomes more useful.")]
    public class UtilitySelector : CompositeTask
    {
        [Tooltip("Utility must beat the running child's by this much to switch (prevents flip-flopping).")]
        [Min(0f)]
        [SerializeField] private float _switchMargin = 0.05f;

        [NonSerialized] private int _current = -1;
        [NonSerialized] private bool[] _failed;

        public override bool SupportsAborts => false;

        internal override void Initialize()
        {
            base.Initialize();
            _failed = new bool[Children.Count];
        }

        internal override void ResetRuntimeState()
        {
            base.ResetRuntimeState();
            _current = -1;
            if (_failed != null)
                Array.Clear(_failed, 0, _failed.Length);
        }

        public override TaskStatus OnUpdate()
        {
            while (true)
            {
                int best = PickBest();
                if (best < 0)
                    return TaskStatus.Failure;

                if (best != _current)
                {
                    AbortChild(_current);
                    _current = best;
                }

                TaskStatus status = RunChild(_current);
                if (status == TaskStatus.Failure)
                {
                    _failed[_current] = true;
                    _current = -1;
                    continue;
                }

                return status;
            }
        }

        private int PickBest()
        {
            int best = -1;
            float bestUtility = float.MinValue;

            for (int i = 0; i < Children.Count; i++)
            {
                if (!IsChildActive(i) || _failed[i])
                    continue;

                float utility = Children[i].GetUtility();
                if (i == _current)
                    utility += _switchMargin;

                if (utility > bestUtility)
                {
                    bestUtility = utility;
                    best = i;
                }
            }

            return best;
        }
    }
}
