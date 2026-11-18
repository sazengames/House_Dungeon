// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    [Serializable]
    [TaskCategory("Conditionals")]
    [TaskDescription("Compares two numbers.")]
    public class CompareFloat : ConditionalTask
    {
        public SharedFloat a = 0f;
        public Comparison comparison = Comparison.Greater;
        public SharedFloat b = 0f;

        public override string GetSummary() => $"{a} {comparison.Symbol()} {b}";

        public override TaskStatus OnUpdate() => comparison.Evaluate(a.Value, b.Value) ? TaskStatus.Success : TaskStatus.Failure;
    }

    [Serializable]
    [TaskCategory("Conditionals")]
    [TaskDescription("Compares two whole numbers.")]
    public class CompareInt : ConditionalTask
    {
        public SharedInt a = 0;
        public Comparison comparison = Comparison.Greater;
        public SharedInt b = 0;

        public override string GetSummary() => $"{a} {comparison.Symbol()} {b}";

        public override TaskStatus OnUpdate() => comparison.Evaluate(a.Value, b.Value) ? TaskStatus.Success : TaskStatus.Failure;
    }

    [Serializable]
    [TaskCategory("Conditionals")]
    [TaskDescription("Succeeds when the bool equals the expected value.")]
    public class CheckBool : ConditionalTask
    {
        public SharedBool value = false;
        public bool expected = true;

        public override string GetSummary() => $"{value} is {expected}";

        public override TaskStatus OnUpdate() => value.Value == expected ? TaskStatus.Success : TaskStatus.Failure;
    }

    [Serializable]
    [TaskCategory("Conditionals")]
    [TaskDescription("Succeeds when the GameObject variable is set (not None).")]
    public class IsGameObjectSet : ConditionalTask
    {
        public SharedGameObject value;

        public override string GetSummary() => $"{value} is set";

        public override TaskStatus OnUpdate() => value != null && value.Value != null ? TaskStatus.Success : TaskStatus.Failure;
    }

    [Serializable]
    [TaskCategory("Conditionals")]
    [TaskDescription("Succeeds with the given chance (0..1).")]
    public class RandomProbability : ConditionalTask
    {
        [Tooltip("0 = never, 0.5 = half the time, 1 = always.")]
        public SharedFloat chance = 0.5f;

        public override string GetSummary() => $"{Mathf.RoundToInt(chance.Value * 100f)}%";

        public override TaskStatus OnUpdate() => UnityEngine.Random.value < chance.Value ? TaskStatus.Success : TaskStatus.Failure;

        // A coin flip shouldn't trigger conditional aborts every time it's re-checked
        public override TaskStatus Reevaluate() => Status == TaskStatus.Success ? TaskStatus.Success : TaskStatus.Failure;
    }

    [Serializable]
    [TaskCategory("Events")]
    [TaskDescription("Succeeds if the event was received since this task last ran. Gameplay events sent automatically: Damaged (number = damage, object = attacker), Died, Revived.")]
    public class HasReceivedEvent : ConditionalTask
    {
        public string eventName = "Damaged";
        [Tooltip("Optional: store the event's number here.")]
        public SharedFloat storeNumber;
        [Tooltip("Optional: store the event's GameObject here.")]
        public SharedGameObject storeObject;
        [Tooltip("Optional: store the event's text here.")]
        public SharedString storeText;
        [Tooltip("Optional: store the event's position here.")]
        public SharedVector3 storePosition;
        [Tooltip("Optional: store who sent it (the object whose tree or machine sent the event).")]
        public SharedGameObject storeSender;

        [NonSerialized] private bool _received;

        public override string GetSummary() => eventName;

        public override void OnAwake() => Owner.AddEventListener(eventName, this);

        internal void Receive(in BehaviorEvent behaviorEvent)
        {
            _received = true;

            if (storeNumber != null)
                storeNumber.Value = behaviorEvent.Number;

            if (storeObject != null)
                storeObject.Value = behaviorEvent.Object;

            if (storeText != null)
                storeText.Value = behaviorEvent.Text ?? "";

            if (storePosition != null)
                storePosition.Value = behaviorEvent.Position;

            if (storeSender != null)
                storeSender.Value = behaviorEvent.Sender;
        }

        public override TaskStatus OnUpdate() => _received ? TaskStatus.Success : TaskStatus.Failure;

        // Re-checking (conditional aborts) doesn't use the event up; running the task does
        public override void OnEnd() => _received = false;
    }

    [Serializable]
    [TaskCategory("Conditionals")]
    [TaskDescription("Several conditions inside one node: All must pass, or Any one.")]
    public class StackedConditional : ConditionalTask
    {
        [SerializeReference] public List<ConditionalTask> conditions = new List<ConditionalTask>();
        public StackMode mode = StackMode.All;

        public override string GetSummary() => $"{conditions.Count} conditions ({mode})";

        internal override void CollectOwnedTasks(List<Task> results)
        {
            for (int i = 0; i < conditions.Count; i++)
            {
                if (conditions[i] != null)
                    results.Add(conditions[i]);
            }
        }

        public override TaskStatus OnUpdate()
        {
            bool any = false;

            for (int i = 0; i < conditions.Count; i++)
            {
                ConditionalTask condition = conditions[i];
                if (condition == null || condition.Disabled)
                    continue;

                bool passed = TaskRunner.Execute(condition) == TaskStatus.Success;

                if (mode == StackMode.All && !passed)
                    return TaskStatus.Failure;

                if (mode == StackMode.Any && passed)
                    return TaskStatus.Success;

                any = true;
            }

            return mode == StackMode.All && any ? TaskStatus.Success : TaskStatus.Failure;
        }

        public override TaskStatus Reevaluate()
        {
            for (int i = 0; i < conditions.Count; i++)
            {
                ConditionalTask condition = conditions[i];
                if (condition == null || condition.Disabled)
                    continue;

                bool passed = condition.Reevaluate() == TaskStatus.Success;

                if (mode == StackMode.All && !passed)
                    return TaskStatus.Failure;

                if (mode == StackMode.Any && passed)
                    return TaskStatus.Success;
            }

            return mode == StackMode.All ? TaskStatus.Success : TaskStatus.Failure;
        }
    }
}
