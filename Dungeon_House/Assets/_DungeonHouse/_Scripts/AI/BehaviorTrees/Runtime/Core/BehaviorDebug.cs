// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    public enum BehaviorDebugEntryKind { Started, Finished, Aborted }

    /// <summary>One line of a tree's execution history.</summary>
    public readonly struct BehaviorDebugEntry
    {
        public readonly int Frame;
        public readonly float TreeTime;
        public readonly string TaskId;
        public readonly string TaskName;
        public readonly TaskStatus Status;
        public readonly BehaviorDebugEntryKind Kind;

        public BehaviorDebugEntry(int frame, float treeTime, string taskId, string taskName, TaskStatus status, BehaviorDebugEntryKind kind)
        {
            Frame = frame;
            TreeTime = treeTime;
            TaskId = taskId;
            TaskName = taskName;
            Status = status;
            Kind = kind;
        }
    }

    /// <summary>
    /// A fixed-size history of task starts, finishes and aborts for one runner. The graph editor
    /// attaches one to the AI it is watching; runners without a log record nothing (no cost).
    /// </summary>
    public class BehaviorDebugLog
    {
        private readonly BehaviorDebugEntry[] _entries;
        private int _next;
        private int _count;

        public BehaviorDebugLog(int capacity = 300) => _entries = new BehaviorDebugEntry[Mathf.Max(16, capacity)];

        public int Count => _count;

        /// <summary>Goes up by one every time an entry is added (for repaint checks).</summary>
        public int Version { get; private set; }

        /// <summary>When true, nothing new is recorded.</summary>
        public bool Paused { get; set; }

        /// <summary>Entry by age: 0 is the newest.</summary>
        public BehaviorDebugEntry this[int index]
        {
            get
            {
                if (index < 0 || index >= _count)
                    throw new ArgumentOutOfRangeException(nameof(index));
                int slot = (_next - 1 - index + _entries.Length) % _entries.Length;
                return _entries[slot];
            }
        }

        public void Add(Task task, TaskStatus status, BehaviorDebugEntryKind kind)
        {
            if (Paused || task == null || task is EntryTask)
                return;

            float treeTime = task.Owner != null ? task.Owner.TreeTime : 0f;
            _entries[_next] = new BehaviorDebugEntry(Time.frameCount, treeTime, task.Id, task.DisplayName, status, kind);
            _next = (_next + 1) % _entries.Length;
            if (_count < _entries.Length)
                _count++;
            Version++;
        }

        public void Clear()
        {
            _next = 0;
            _count = 0;
            Version++;
        }
    }

    /// <summary>Debugger hooks.</summary>
    public static class BehaviorDebug
    {
        /// <summary>Raised when a task with a breakpoint starts (just before the editor pauses).</summary>
        public static event Action<BehaviorTreeRunner, Task> BreakpointHit;

        internal static void RaiseBreakpoint(BehaviorTreeRunner runner, Task task)
        {
            try
            {
                BreakpointHit?.Invoke(runner, task);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }
    }
}
