// DEMON INCURSION AI: Game Creator 2 instructions, conditions and properties that talk to the
// behavior trees, state machines and AI perception.
using System;
using System.Threading.Tasks;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;
using AIEvent = DemonIncursion.BehaviorTrees.AIEvent;
using AIEvents = DemonIncursion.BehaviorTrees.AIEvents;
using ReceiverKind = DemonIncursion.BehaviorTrees.ReceiverKind;
using BehaviorTreeRunner = DemonIncursion.BehaviorTrees.BehaviorTreeRunner;
using StateMachineRunner = DemonIncursion.StateMachines.StateMachineRunner;

namespace DemonIncursion.AI
{
    // ---------- Instructions ----------

    [Title("Send AI Event")]
    [Category("Demon Incursion/AI/Send AI Event")]
    [Description("Sends an event to the behavior trees and/or state machines on an object (e.g. \"Alarm\")")]
    [Parameter("Target", "Object with the Behavior Tree Runner or State Machine")]
    [Parameter("Event Name", "Name the tree (Has Received Event) or machine (transition) listens for")]
    [Parameter("Number", "Optional number carried by the event")]
    [Parameter("Object", "Optional object carried by the event")]
    [Parameter("Receivers", "Trees, machines or both")]
    [Keywords("Behavior", "Tree", "State", "Machine", "FSM", "Event", "Signal", "AI")]
    [Image(typeof(IconBoltSolid), ColorTheme.Type.Blue)]
    [Serializable]
    public class InstructionSendAIEvent : Instruction
    {
        [SerializeField] private PropertyGetGameObject _target = GetGameObjectSelf.Create();
        [SerializeField] private string _eventName = "Alarm";
        [SerializeField] private PropertyGetDecimal _number = GetDecimalDecimal.Create(0);
        [SerializeField] private PropertyGetGameObject _object = GetGameObjectNone.Create();
        [SerializeField] private ReceiverKind _receivers = ReceiverKind.Both;

        public override string Title => $"Send AI event {_eventName} to {_target}";

        protected override Task Run(Args args)
        {
            GameObject target = _target.Get(args);
            if (target == null || string.IsNullOrEmpty(_eventName))
                return DefaultResult;

            AIEvent data = new AIEvent(_eventName, args.Self)
            {
                Number = (float)_number.Get(args),
                Object = _object.Get(args)
            };

            AIEvents.Send(target, data, _receivers);
            return DefaultResult;
        }
    }

    [Title("Emit AI Noise")]
    [Category("Demon Incursion/AI/Emit AI Noise")]
    [Description("Makes a noise the AI Perception of nearby AI can hear (explosion, door, footsteps, " +
                 "a gun's On Shoot). Gunshots of GC2 Shooter weapons are already heard automatically")]
    [Parameter("Position", "Where the noise comes from")]
    [Parameter("Radius", "How far it carries, in metres")]
    [Parameter("Instigator", "Who made it (optional)")]
    [Keywords("Sound", "Noise", "Hear", "Alert", "Perception", "AI")]
    [Image(typeof(IconBoltSolid), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionEmitAINoise : Instruction
    {
        [SerializeField] private PropertyGetPosition _position = GetPositionCharactersPlayer.Create;
        [SerializeField] private PropertyGetDecimal _radius = GetDecimalDecimal.Create(15);
        [SerializeField] private PropertyGetGameObject _instigator = GetGameObjectPlayer.Create();

        public override string Title => $"Emit AI noise at {_position} ({_radius} m)";

        protected override Task Run(Args args)
        {
            AINoise.Emit(_position.Get(args), (float)_radius.Get(args), _instigator.Get(args));
            return DefaultResult;
        }
    }

    [Title("Control Behavior Tree")]
    [Category("Demon Incursion/AI/Control Behavior Tree")]
    [Description("Starts, stops, restarts, pauses or resumes the Behavior Tree Runner on an object")]
    [Parameter("Target", "Object with the Behavior Tree Runner")]
    [Parameter("Command", "What to do")]
    [Keywords("Behavior", "Tree", "AI", "Pause", "Stop", "Start", "Restart")]
    [Image(typeof(IconCharacterRun), ColorTheme.Type.Blue)]
    [Serializable]
    public class InstructionControlBehaviorTree : Instruction
    {
        public enum Command { Start, Stop, Restart, Pause, Resume }

        [SerializeField] private PropertyGetGameObject _target = GetGameObjectSelf.Create();
        [SerializeField] private Command _command = Command.Pause;

        public override string Title => $"{_command} behavior tree on {_target}";

        protected override Task Run(Args args)
        {
            GameObject target = _target.Get(args);
            if (target == null)
                return DefaultResult;

            foreach (BehaviorTreeRunner runner in target.GetComponentsInChildren<BehaviorTreeRunner>())
            {
                switch (_command)
                {
                    case Command.Start: runner.StartTree(); break;
                    case Command.Stop: runner.StopTree(); break;
                    case Command.Restart: runner.RestartTree(); break;
                    case Command.Pause: runner.Pause(true); break;
                    case Command.Resume: runner.Pause(false); break;
                }
            }

            return DefaultResult;
        }
    }

    [Title("Set AI Target")]
    [Category("Demon Incursion/AI/Set AI Target")]
    [Description("Makes an AI's perception target a character right away (e.g. when the player opens a " +
                 "door it guards). None = forget the target")]
    [Parameter("AI", "The AI with the AI Perception")]
    [Parameter("Target", "The character to target")]
    [Keywords("Perception", "Target", "Aggro", "Alert", "Forget", "AI")]
    [Image(typeof(IconSkull), ColorTheme.Type.Red)]
    [Serializable]
    public class InstructionSetAITarget : Instruction
    {
        [SerializeField] private PropertyGetGameObject _ai = GetGameObjectSelf.Create();
        [SerializeField] private PropertyGetGameObject _target = GetGameObjectPlayer.Create();

        public override string Title => $"{_ai} targets {_target}";

        protected override Task Run(Args args)
        {
            GameObject ai = _ai.Get(args);
            AIPerception perception = ai != null ? ai.GetComponentInChildren<AIPerception>() : null;
            if (perception == null)
                return DefaultResult;

            GameObject target = _target.Get(args);
            Character character = target != null ? target.GetComponentInParent<Character>() : null;
            if (character != null)
                perception.SetTarget(character);
            else
                perception.ForgetTarget();
            return DefaultResult;
        }
    }

    // ---------- Conditions ----------

    [Title("AI Has Target")]
    [Category("Demon Incursion/AI/AI Has Target")]
    [Description("True if the AI Perception has a target (seen, or remembered). With Must See, only while it's in sight")]
    [Parameter("AI", "The AI with the AI Perception")]
    [Parameter("Must See", "Only true while the target is visible")]
    [Keywords("Perception", "Target", "See", "Aggro", "Alert", "AI")]
    [Image(typeof(IconSkull), ColorTheme.Type.Green)]
    [Serializable]
    public class ConditionAIHasTarget : Condition
    {
        [SerializeField] private PropertyGetGameObject _ai = GetGameObjectSelf.Create();
        [SerializeField] private bool _mustSee = false;

        protected override string Summary => _mustSee ? $"{_ai} can see its target" : $"{_ai} has a target";

        protected override bool Run(Args args)
        {
            GameObject ai = _ai.Get(args);
            AIPerception perception = ai != null ? ai.GetComponentInChildren<AIPerception>() : null;
            if (perception == null)
                return false;
            return _mustSee ? perception.CanSeeTarget : perception.HasTarget;
        }
    }

    [Title("State Machine In State")]
    [Category("Demon Incursion/AI/State Machine In State")]
    [Description("True if a State Machine on the object is currently in the named state")]
    [Parameter("Target", "Object with the State Machine")]
    [Parameter("State", "State name")]
    [Parameter("Machine Name", "Optional: which machine (empty = any)")]
    [Keywords("FSM", "State", "Machine", "Current")]
    [Image(typeof(IconBoltSolid), ColorTheme.Type.Green)]
    [Serializable]
    public class ConditionStateMachineInState : Condition
    {
        [SerializeField] private PropertyGetGameObject _target = GetGameObjectSelf.Create();
        [SerializeField] private string _state = "Open";
        [SerializeField] private string _machineName = "";

        protected override string Summary => $"{_target} is in state {_state}";

        protected override bool Run(Args args)
        {
            StateMachineRunner machine = StateMachineRunner.Find(_target.Get(args), _machineName);
            return machine != null && machine.CurrentStateName == _state;
        }
    }

    // ---------- Properties ----------

    [Title("AI Perception Target")]
    [Category("Demon Incursion/AI/AI Perception Target")]
    [Description("The character an AI's perception is targeting (seen or remembered), or none")]
    [Image(typeof(IconSkull), ColorTheme.Type.Red)]
    [Serializable]
    public class GetGameObjectAIPerceptionTarget : PropertyTypeGetGameObject
    {
        [SerializeField] private PropertyGetGameObject _ai = GetGameObjectSelf.Create();

        public override GameObject Get(Args args)
        {
            GameObject ai = _ai.Get(args);
            AIPerception perception = ai != null ? ai.GetComponentInChildren<AIPerception>() : null;
            return perception != null && perception.Target != null ? perception.Target.gameObject : null;
        }

        public static PropertyGetGameObject Create => new PropertyGetGameObject(new GetGameObjectAIPerceptionTarget());

        public override string String => $"{_ai} Perception Target";
    }
}
