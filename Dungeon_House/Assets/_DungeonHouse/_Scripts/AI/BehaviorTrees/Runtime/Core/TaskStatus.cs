// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
// Execution ideas from MonoBehaviourTree by Qriva (MIT) and Behavior Designer (design reference only).
using System;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>The result of running a task.</summary>
    public enum TaskStatus
    {
        /// <summary>Hasn't run yet, was skipped, or was aborted.</summary>
        Inactive,
        Running,
        Success,
        Failure
    }

    /// <summary>
    /// Set on a Sequence or Selector to make it react while something else is running
    /// (Behavior Designer's "conditional aborts", Unreal's "observer aborts").
    /// The composite re-checks its <b>Conditional</b> children each tick; if one of them gives a
    /// different answer than last time, the running task is stopped and the composite restarts there.
    /// </summary>
    [Flags]
    public enum AbortType
    {
        [Tooltip("Never re-check.")]
        None = 0,
        [Tooltip("Re-check while one of this composite's own later children is running.")]
        Self = 1,
        [Tooltip("Re-check while a lower priority branch (one to the right) is running.")]
        LowerPriority = 2,
        [Tooltip("Self and Lower Priority.")]
        Both = 3
    }

    public enum Comparison
    {
        Equal,
        NotEqual,
        Less,
        LessOrEqual,
        Greater,
        GreaterOrEqual
    }

    public static class ComparisonExtensions
    {
        public static bool Evaluate(this Comparison comparison, float a, float b)
        {
            switch (comparison)
            {
                case Comparison.Equal: return Mathf.Approximately(a, b);
                case Comparison.NotEqual: return !Mathf.Approximately(a, b);
                case Comparison.Less: return a < b;
                case Comparison.LessOrEqual: return a <= b;
                case Comparison.Greater: return a > b;
                case Comparison.GreaterOrEqual: return a >= b;
                default: return false;
            }
        }

        public static string Symbol(this Comparison comparison)
        {
            switch (comparison)
            {
                case Comparison.Equal: return "=";
                case Comparison.NotEqual: return "≠";
                case Comparison.Less: return "<";
                case Comparison.LessOrEqual: return "≤";
                case Comparison.Greater: return ">";
                case Comparison.GreaterOrEqual: return "≥";
                default: return "?";
            }
        }
    }

    /// <summary>Where a task appears in the Add Task menu, e.g. "Movement" or "Combat/Weapons".</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class TaskCategoryAttribute : Attribute
    {
        public string Category { get; }
        public TaskCategoryAttribute(string category) => Category = category;
    }

    /// <summary>Help text shown for the task in the editor.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class TaskDescriptionAttribute : Attribute
    {
        public string Description { get; }
        public TaskDescriptionAttribute(string description) => Description = description;
    }

    /// <summary>Icon for the task's node: a path under a Resources folder (without extension) or an editor icon name.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class TaskIconAttribute : Attribute
    {
        public string Icon { get; }
        public TaskIconAttribute(string icon) => Icon = icon;
    }

    /// <summary>Hides a task type from the Add Task menu (still usable from code).</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class HideInTaskMenuAttribute : Attribute
    {
    }
}
