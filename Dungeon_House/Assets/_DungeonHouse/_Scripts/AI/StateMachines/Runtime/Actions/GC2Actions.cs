// Demon Incursion State Machines: Game Creator 2 bridge. Runs GC2 Actions and checks GC2
// conditions that live on the machine's object (or its character), found by GameObject name.
using System;
using DemonIncursion.AI;
using DemonIncursion.BehaviorTrees;
using UnityEngine;

namespace DemonIncursion.StateMachines
{
    [Serializable]
    [ActionCategory("Game Creator")]
    [ActionDescription("Runs a GC2 Actions component (found by GameObject name on this object, its character, or the object below). " +
                       "Self = the machine's character/object, Target = Target. Sends Finish Event when the instructions are done.")]
    public class RunGC2Actions : FsmAction
    {
        [Tooltip("Name of the GameObject with the GC2 Actions component.")]
        public SharedString actionsName = "Actions";
        [Tooltip("Look under this object instead. Empty = this machine's object.")]
        public SharedGameObject searchIn = new SharedGameObject();
        [Tooltip("GC2 Target. Empty = the object of the last event (e.g. who stepped in).")]
        public SharedGameObject target = new SharedGameObject();
        [Tooltip("Wait for the instructions to finish before the action finishes.")]
        public bool waitToFinish = true;
        [FsmEvent] public string finishEvent = "";

        [NonSerialized] private GameCreator.Runtime.VisualScripting.Actions _actions;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;

        public override string GetSummary() => actionsName.ToString() + (string.IsNullOrEmpty(finishEvent) ? "" : $" → {finishEvent}");

        public override void OnStart()
        {
            GameObject host = OwnerOr(searchIn);
            _actions = host != null ? GC2Lookup.FindActions(host.transform, actionsName.Value) : null;
            if (_actions == null)
            {
                Debug.LogWarning($"[State Machine] Run GC2 Actions: no Actions object named '{actionsName.Value}'.", gameObject);
                return;
            }

            GameObject other = target.Value != null ? target.Value : Fsm.LastEvent.Object;
            _ = _actions.Run(new GameCreator.Runtime.Common.Args(GC2Lookup.Root(host.transform), other));
        }

        public override void Execute()
        {
            if (_actions != null && waitToFinish && _actions.IsRunning)
                return;

            SendEvent(finishEvent);
            Finish();
        }
    }

    [Serializable]
    [ActionCategory("Game Creator")]
    [ActionDescription("Checks an AI Condition Set (GC2 conditions) by name and sends True Event or False Event.")]
    public class CheckGC2Conditions : FsmAction
    {
        public SharedString conditionsName = "Conditions";
        [Tooltip("Look under this object instead. Empty = this machine's object.")]
        public SharedGameObject searchIn = new SharedGameObject();
        [Tooltip("GC2 Target. Empty = the object of the last event.")]
        public SharedGameObject target = new SharedGameObject();
        [FsmEvent] public string trueEvent = "";
        [FsmEvent] public string falseEvent = "";
        public SharedBool storeResult = new SharedBool();

        public override string GetSummary() => conditionsName.ToString();

        public override void Execute()
        {
            GameObject host = OwnerOr(searchIn);
            AIConditionSet set = host != null ? GC2Lookup.FindConditions(host.transform, conditionsName.Value) : null;
            GameObject other = target.Value != null ? target.Value : Fsm.LastEvent.Object;
            bool passed = set != null && set.Check(GC2Lookup.Root(host.transform), other);

            storeResult.Value = passed;
            SendEvent(passed ? trueEvent : falseEvent);
        }
    }
}
