// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): sub-machines (hierarchy) and controlling other machines.
using System;
using System.Collections.Generic;
using DemonIncursion.BehaviorTrees;
using UnityEngine;

namespace DemonIncursion.StateMachines
{
    /// <summary>
    /// Runs a whole state machine inside this state (a hierarchical state machine). The sub-machine starts
    /// when the state is entered and stops when it exits. Two of these in one state run side by side
    /// (parallel regions). In the editor, open the sub-machine from the state's menu, or double-click the state.
    /// </summary>
    [Serializable]
    [ActionCategory("State Machine")]
    [ActionDescription("Runs a state machine inside this state (open it with double-click). It stops when this state exits. " +
                       "Put Finish Machine in the sub-machine to finish this action (and send Finish Event). Several in one state run side by side.")]
    public class RunSubMachine : FsmAction
    {
        public enum Source
        {
            [Tooltip("The sub-machine is stored right here (edit it in the graph editor).")] Inline,
            [Tooltip("Use a State Machine Template asset.")] Template
        }

        public enum Forward
        {
            [Tooltip("The sub-machine only gets its own, global and trigger/collision events.")] None,
            [Tooltip("Every event this machine receives is passed down too.")] All,
            [Tooltip("Only the events in the list.")] Listed
        }

        public string machineName = "Sub Machine";
        public Source source = Source.Inline;
        [HideInInspector] public FsmGraph subMachine = new FsmGraph();
        public StateMachineTemplate template;
        public Forward forwardEvents = Forward.All;
        public List<string> forwardList = new List<string>();
        [Tooltip("Sent when the sub-machine runs Finish Machine (unless it names its own event).")]
        [FsmEvent] public string finishEvent = "";

        [NonSerialized] private StateMachineRunner _child;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;

        /// <summary>The running sub-machine (Play mode), or null.</summary>
        public StateMachineRunner Running => _child;

        public override string GetSummary()
        {
            if (source == Source.Template)
                return template != null ? $"{machineName} (template {template.name})" : "(no template)";
            return $"{machineName}: {subMachine.states.Count} states";
        }

        public override bool CanExecute() => source == Source.Inline || template != null;

        public override void OnStart()
        {
            _child = StateMachineRunner.CreateSubMachine(Fsm, source == Source.Inline ? subMachine : null, source == Source.Template ? template : null, machineName);
            Fsm.EventReceived += OnParentEvent;
        }

        public override void Execute()
        {
            if (_child == null)
            {
                Finish();
                return;
            }

            if (!_child.FinishRequested)
                return;

            string eventName = string.IsNullOrEmpty(_child.FinishEvent) ? finishEvent : _child.FinishEvent;
            StopChild();
            SendEvent(eventName);
            Finish();
        }

        public override void OnStop() => StopChild();

        private void OnParentEvent(StateMachineRunner fsm, FsmEventData data)
        {
            if (_child == null || forwardEvents == Forward.None || data.IsGlobal || data.Origin == _child)
                return;

            // The sub-machine already gets FINISHED from its own states and trigger / collision events from Unity
            if (data.Name == FsmEvents.Finished || Array.IndexOf(FsmEvents.BuiltIn, data.Name) >= 0)
                return;
            if (forwardEvents == Forward.Listed && !forwardList.Contains(data.Name))
                return;

            _child.SendEvent(data);
        }

        private void StopChild()
        {
            if (Fsm != null)
                Fsm.EventReceived -= OnParentEvent;

            if (_child == null)
                return;

            StateMachineRunner child = _child;
            _child = null;
            child.StopMachine();
            UnityEngine.Object.Destroy(child);
        }
    }

    [Serializable]
    [ActionCategory("State Machine")]
    [ActionDescription("Inside a sub-machine: ends it. The parent's Run Sub Machine finishes and sends this event (or its own Finish Event).")]
    public class FinishMachine : FsmAction
    {
        [FsmEvent] public string eventToParent = "";

        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override string GetSummary() => string.IsNullOrEmpty(eventToParent) ? "" : $"→ parent: {eventToParent}";

        public override void Execute()
        {
            if (Fsm.IsSubMachine)
                Fsm.FinishSubMachine(eventToParent);
            else
                Debug.LogWarning("[State Machine] Finish Machine only works inside a sub-machine (Run Sub Machine).", gameObject);
        }
    }

    [Serializable]
    [ActionCategory("State Machine")]
    [ActionDescription("Starts, stops or restarts another state machine, or makes it jump to a state.")]
    public class ControlMachine : FsmAction
    {
        public enum Command { Start, Stop, Restart, GoToState }

        [Tooltip("Object with the machine. Empty = this object.")]
        public SharedGameObject target = new SharedGameObject();
        [Tooltip("The machine's name (empty = the first one on the object).")]
        public string fsmName = "";
        public Command command = Command.Restart;
        [Tooltip("For Go To State.")]
        public string stateName = "";

        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override string GetSummary()
        {
            string who = target.IsShared || target.Value != null ? target.ToString() : "self";
            return command == Command.GoToState ? $"{who} → {stateName}" : $"{command} {who}";
        }

        public override void Execute()
        {
            StateMachineRunner other = StateMachineRunner.Find(OwnerOr(target), fsmName);
            if (other == null)
            {
                Debug.LogWarning($"[State Machine] Control Machine: no state machine found.", gameObject);
                return;
            }

            if (other == Fsm && command != Command.GoToState)
            {
                Debug.LogWarning("[State Machine] Control Machine can't start/stop its own machine.", gameObject);
                return;
            }

            switch (command)
            {
                case Command.Start: other.StartMachine(); break;
                case Command.Stop: other.StopMachine(); break;
                case Command.Restart: other.RestartMachine(); break;
                case Command.GoToState: other.GoToState(stateName); break;
            }
        }
    }
}
