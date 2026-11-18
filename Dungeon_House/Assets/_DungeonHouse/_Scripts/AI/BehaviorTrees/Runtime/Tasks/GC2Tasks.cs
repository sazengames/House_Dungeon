// Demon Incursion Behavior Trees: Game Creator 2 bridge. Runs GC2 Actions and checks GC2
// conditions that live on the AI, found by GameObject name (the tree editor can't show GC2's
// instruction lists, so they stay on the AI where GC2 draws them).
using System;
using DemonIncursion.AI;
using GameCreator.Runtime.Characters;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    [Serializable]
    [TaskCategory("Game Creator")]
    [TaskDescription("Runs a GC2 Actions component on this AI (or a child), found by its GameObject name. " +
                     "Self = the AI, Target = the target below. Waits for the instructions to finish if set. " +
                     "Use it for melee attacks, animations, inventory, stats... anything GC2 can do.")]
    public class RunGC2Actions : ActionTask
    {
        [Tooltip("Name of the GameObject with the GC2 Actions component, e.g. \"Melee Attack\".")]
        public SharedString actionsName = "Actions";
        [Tooltip("Who the instructions see as Target.")]
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        [Tooltip("Stay Running until the instructions finish (else succeed right away).")]
        public bool waitToFinish = true;
        [Tooltip("Cancel the instructions if the task is aborted before they finish.")]
        public bool cancelOnAbort = true;

        [NonSerialized] private GameCreator.Runtime.VisualScripting.Actions _actions;
        [NonSerialized] private string _cachedName;
        [NonSerialized] private AIPerception _perception;
        [NonSerialized] private bool _started;

        public override string GetSummary() => actionsName.ToString();

        public override void OnAwake() => _perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;

        public override void OnStart()
        {
            _started = false;
            if (_actions == null || _cachedName != actionsName.Value)
            {
                _cachedName = actionsName.Value;
                _actions = GC2Lookup.FindActions(Owner, _cachedName);
                if (_actions == null && Owner != null)
                    Debug.LogWarning($"[Behavior Tree] '{Owner.name}' has no GC2 Actions object named '{_cachedName}'.", Owner);
            }

            if (_actions == null)
                return;

            Character other = AITaskUtility.ResolveTarget(target, targetVariable, _perception, Character);
            GameObject self = GC2Lookup.Root(Owner);
            GameCreator.Runtime.Common.Args args = new GameCreator.Runtime.Common.Args(self, other != null ? other.gameObject : null);
            _ = _actions.Run(args);
            _started = true;
        }

        public override TaskStatus OnUpdate()
        {
            if (_actions == null || !_started)
                return TaskStatus.Failure;
            if (waitToFinish && _actions.IsRunning)
                return TaskStatus.Running;
            return TaskStatus.Success;
        }

        public override void OnEnd()
        {
            if (cancelOnAbort && waitToFinish && _started && _actions != null && _actions.IsRunning)
                _actions.Cancel();
            _started = false;
        }
    }

    [Serializable]
    [TaskCategory("Game Creator")]
    [TaskDescription("Checks an AI Condition Set (GC2 conditions) on this AI or a child, found by name. " +
                     "Self = the AI, Target = the target below. Works with conditional aborts.")]
    public class CheckGC2Conditions : ConditionalTask
    {
        [Tooltip("Set Name of the AI Condition Set (or its GameObject name).")]
        public SharedString conditionsName = "Conditions";
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        [Tooltip("Result when the set can't be found.")]
        public bool ifMissing = false;

        [NonSerialized] private AIConditionSet _set;
        [NonSerialized] private string _cachedName;
        [NonSerialized] private AIPerception _perception;

        public override string GetSummary() => conditionsName.ToString();

        public override void OnAwake() => _perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;

        public override TaskStatus OnUpdate()
        {
            if (_set == null || _cachedName != conditionsName.Value)
            {
                _cachedName = conditionsName.Value;
                _set = GC2Lookup.FindConditions(Owner, _cachedName);
            }

            if (_set == null)
                return ifMissing ? TaskStatus.Success : TaskStatus.Failure;

            Character other = AITaskUtility.ResolveTarget(target, targetVariable, _perception, Character);
            bool passed = _set.Check(GC2Lookup.Root(Owner), other != null ? other.gameObject : null);
            return passed ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("Game Creator")]
    [TaskDescription("Succeeds if a GC2 Stats attribute (default health) of the AI is below a ratio (0-1) or a value.")]
    public class AttributeBelow : ConditionalTask
    {
        public enum Compare { Ratio, Value }

        [Tooltip("Attribute ID, e.g. hp or stamina.")]
        public SharedString attributeId = "hp";
        public Compare compare = Compare.Ratio;
        public SharedFloat below = 0.3f;

        [NonSerialized] private GameCreator.Runtime.Stats.Traits _traits;

        public override string GetSummary() => compare == Compare.Ratio ? $"{attributeId} < {below} ratio" : $"{attributeId} < {below}";

        public override void OnAwake() => _traits = Owner != null ? Owner.GetComponentInParent<GameCreator.Runtime.Stats.Traits>() : null;

        public override TaskStatus OnUpdate()
        {
            if (_traits == null)
                return TaskStatus.Failure;

            GameCreator.Runtime.Stats.RuntimeAttributeData data;
            try
            {
                data = _traits.RuntimeAttributes.Get(attributeId.Value);
            }
            catch (Exception)
            {
                return TaskStatus.Failure;
            }

            if (data == null)
                return TaskStatus.Failure;

            double value = compare == Compare.Ratio ? data.Ratio : data.Value;
            return value < below.Value ? TaskStatus.Success : TaskStatus.Failure;
        }
    }
}
