// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>
    /// Picks one child at random by its weight (odds). Weights don't need to add up to anything:
    /// A 10, B 30, C 50 gives A 10/90, B 30/90, C 50/90. A weight of 0 means never.
    /// If the picked child fails, it rolls again among the remaining children (re-weighted), like a
    /// Selector; it succeeds as soon as one child succeeds. Weights can be variables, so other
    /// tasks or scripts can change the odds while the game runs.
    /// </summary>
    [Serializable]
    [TaskCategory("Composites")]
    [TaskDescription("Picks a child at random by weight (A 10, B 30, C 50 = 11% / 33% / 56%). If it fails, rolls again among the rest. Weights can be variables.")]
    public class WeightedRandomSelector : CompositeTask
    {
        [Tooltip("Don't pick the same child first twice in a row (it can still run if the others fail).")]
        public SharedBool noRepeat = true;

        // One weight per child, matched by the child's ID so moving children around keeps their odds
        [SerializeField, HideInInspector] private List<string> _weightIds = new List<string>();
        public List<SharedFloat> weights = new List<SharedFloat>();

        [NonSerialized] private int[] _order;
        [NonSerialized] private int _count;
        [NonSerialized] private int _current;
        [NonSerialized] private int _lastFirst = -1;
        [NonSerialized] private int _firstThisRun = -1;
        [NonSerialized] private float[] _scratch;

        public override bool SupportsAborts => false;

        public override string GetSummary() => noRepeat.Value && !noRepeat.IsShared ? "No repeats" : noRepeat.IsShared ? $"No repeats: {noRepeat}" : string.Empty;

        // ---------- Weights ----------

        /// <summary>The weight of a child (1 if it has none yet; never below 0).</summary>
        public float GetWeight(Task child)
        {
            if (child == null)
                return 0f;

            int index = _weightIds.IndexOf(child.Id);
            if (index < 0 || index >= weights.Count || weights[index] == null)
                return 1f;

            return Mathf.Max(0f, weights[index].Value);
        }

        /// <summary>The weight setting of a child (null if it has none yet).</summary>
        public SharedFloat GetWeightSetting(Task child)
        {
            if (child == null)
                return null;

            int index = _weightIds.IndexOf(child.Id);
            return index >= 0 && index < weights.Count ? weights[index] : null;
        }

        /// <summary>A child's chance (0..1) of being picked first, counting only enabled children.</summary>
        public float GetChance(Task child)
        {
            if (child == null || child.Disabled)
                return 0f;

            float total = 0f;
            foreach (Task other in Children)
            {
                if (other != null && !other.Disabled)
                    total += GetWeight(other);
            }

            return total > 0f ? GetWeight(child) / total : 0f;
        }

        /// <summary>True if every child has exactly one weight entry (editor sync check).</summary>
        public bool WeightsMatchChildren()
        {
            if (_weightIds.Count != Children.Count || weights.Count != Children.Count)
                return false;

            for (int i = 0; i < Children.Count; i++)
            {
                if (Children[i] == null || !_weightIds.Contains(Children[i].Id))
                    return false;
            }

            return true;
        }

        /// <summary>Adds weight 1 for new children and drops weights of children that are gone (editor use).</summary>
        public void SyncWeights()
        {
            var ids = new List<string>();
            var values = new List<SharedFloat>();

            foreach (Task child in Children)
            {
                if (child == null)
                    continue;

                ids.Add(child.Id);
                values.Add(GetWeightSetting(child) ?? new SharedFloat { Value = 1f });
            }

            _weightIds = ids;
            weights = values;
        }

        // ---------- Running ----------

        internal override void Initialize()
        {
            base.Initialize();
            _order = new int[Children.Count];
            _scratch = new float[Children.Count];
        }

        internal override void ResetRuntimeState()
        {
            base.ResetRuntimeState();
            _current = 0;
            _firstThisRun = -1;
            BuildOrder();
        }

        /// <summary>Weighted draw without replacement: the order children are tried in this run.</summary>
        private void BuildOrder()
        {
            if (_order == null || _order.Length != Children.Count)
            {
                _order = new int[Children.Count];
                _scratch = new float[Children.Count];
            }

            int candidates = 0;
            for (int i = 0; i < Children.Count; i++)
            {
                _scratch[i] = IsChildActive(i) ? GetWeight(Children[i]) : 0f;
                if (_scratch[i] > 0f)
                    candidates++;
            }

            _count = 0;
            bool blockLast = noRepeat.Value && candidates > 1 && _lastFirst >= 0 && _lastFirst < _scratch.Length && _scratch[_lastFirst] > 0f;

            while (_count < candidates)
            {
                float total = 0f;
                for (int i = 0; i < _scratch.Length; i++)
                {
                    if (blockLast && i == _lastFirst)
                        continue;
                    total += _scratch[i];
                }

                if (total <= 0f)
                {
                    // Only the blocked child is left: it may run as the last resort
                    if (blockLast)
                    {
                        blockLast = false;
                        continue;
                    }

                    break;
                }

                float roll = UnityEngine.Random.value * total;
                int picked = -1;
                for (int i = 0; i < _scratch.Length; i++)
                {
                    if ((blockLast && i == _lastFirst) || _scratch[i] <= 0f)
                        continue;

                    picked = i;
                    roll -= _scratch[i];
                    if (roll <= 0f)
                        break;
                }

                if (picked < 0)
                    break;

                _order[_count++] = picked;
                _scratch[picked] = 0f;

                // The "no repeat" rule only applies to the first pick
                blockLast = false;
            }
        }

        public override TaskStatus OnUpdate()
        {
            while (_current < _count)
            {
                int index = _order[_current];
                if (_firstThisRun < 0)
                    _firstThisRun = index;

                TaskStatus status = RunChild(index);
                if (status == TaskStatus.Running)
                    return TaskStatus.Running;

                if (status == TaskStatus.Success)
                {
                    _lastFirst = _firstThisRun;
                    return TaskStatus.Success;
                }

                _current++;
            }

            if (_firstThisRun >= 0)
                _lastFirst = _firstThisRun;
            return TaskStatus.Failure;
        }
    }
}
