// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): core actions (time, events, logic, variables).
using System;
using System.Collections.Generic;
using DemonIncursion.BehaviorTrees;
using UnityEngine;

namespace DemonIncursion.StateMachines
{
    // ======================================================================
    // Time
    // ======================================================================

    [Serializable]
    [ActionCategory("Time")]
    [ActionDescription("Waits, then finishes (and sends Finish Event if set). With Random, waits between Min and Max.")]
    public class Wait : FsmAction
    {
        [Tooltip("Seconds.")]
        public SharedFloat time = 1f;
        public bool random = false;
        public SharedFloat min = 1f;
        public SharedFloat max = 2f;
        [Tooltip("Ignore time scale (keeps counting while the game is paused or in slow motion).")]
        public bool realTime = false;
        [Tooltip("Event to send when the wait is over. Empty = just finish (the state sends FINISHED when all its actions are done).")]
        [FsmEvent] public string finishEvent = "";

        [NonSerialized] private float _end;
        [NonSerialized] private float _length;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;

        private float Now => realTime ? Time.unscaledTime : Time.time;

        public override string GetSummary() =>
            (random ? $"Wait {min}–{max} s" : $"Wait {time} s") + (string.IsNullOrEmpty(finishEvent) ? "" : $" → {finishEvent}");

        public override void OnStart()
        {
            _length = random ? UnityEngine.Random.Range(min.Value, max.Value) : time.Value;
            _end = Now + _length;
        }

        public override void Execute()
        {
            Progress = _length > 0f ? Mathf.Clamp01(1f - (_end - Now) / _length) : 1f;
            if (Now < _end)
                return;

            SendEvent(finishEvent);
            Finish();
        }
    }

    [Serializable]
    [ActionCategory("Time")]
    [ActionDescription("Sends an event on the next frame (useful to break loops or let other objects update first).")]
    public class NextFrameEvent : FsmAction
    {
        [FsmEvent] public string eventName = "";

        [NonSerialized] private int _frame;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;
        public override string GetSummary() => $"→ {eventName}";
        public override bool CanExecute() => !string.IsNullOrEmpty(eventName);
        public override void OnStart() => _frame = Time.frameCount;

        public override void Execute()
        {
            if (Time.frameCount <= _frame)
                return;
            SendEvent(eventName);
            Finish();
        }
    }

    // ======================================================================
    // Events
    // ======================================================================

    [Serializable]
    [ActionCategory("Events")]
    [ActionDescription("Sends an event to this machine, another object's machine, every machine, or every machine and behavior tree. Can wait first and carry data.")]
    public class SendEventAction : FsmAction
    {
        public enum Target
        {
            [Tooltip("This state machine.")] Self,
            [Tooltip("The state machine on another object (optionally by name).")] OtherObject,
            [Tooltip("Every state machine.")] AllStateMachines,
            [Tooltip("Every state machine AND every behavior tree (their global events).")] Everything,
            [Tooltip("The machine that started this one (inside a Run Sub Machine).")] Parent
        }

        [FsmEvent] public string eventName = "";
        public Target target = Target.Self;
        public SharedGameObject otherObject = new SharedGameObject();
        [Tooltip("Only for Other Object: who on it gets the event (its state machines, its behavior trees, or both).")]
        public ReceiverKind receivers = ReceiverKind.StateMachines;
        [Tooltip("Only for Other Object: the machine's FSM Name or the tree asset's name (empty = all of them).")]
        public string fsmName = "";
        [Tooltip("Seconds to wait before sending (cancelled if the state exits first).")]
        public SharedFloat delay = 0f;

        [Header("Data (optional)")]
        public SharedFloat number = 0f;
        public SharedString text = "";
        public SharedGameObject dataObject = new SharedGameObject();
        [Tooltip("Send this position instead of this object's position.")]
        public SharedBool customPosition = false;
        public SharedVector3 position = new SharedVector3();

        [NonSerialized] private float _sendTime;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;

        public override string GetSummary()
        {
            string where = target == Target.Self ? "" : target == Target.OtherObject ? $" to {otherObject}" : target == Target.AllStateMachines ? " to all machines" : target == Target.Parent ? " to parent" : " to everything";
            string when = delay.IsShared || delay.Value > 0f ? $" after {delay} s" : "";
            return $"{eventName}{where}{when}";
        }

        public override bool CanExecute() => !string.IsNullOrEmpty(eventName);

        public override void OnStart() => _sendTime = Time.time + Mathf.Max(0f, delay.Value);

        public override void Execute()
        {
            if (Time.time < _sendTime)
                return;

            var data = new FsmEventData(eventName, gameObject)
            {
                Number = number.Value,
                Text = text.Value,
                Object = dataObject.Value,
                Position = customPosition.Value ? position.Value : transform.position
            };

            switch (target)
            {
                case Target.OtherObject:
                    if (AIEvents.Send(otherObject.Value, data.ToShared(), receivers, fsmName) == 0)
                        Debug.LogWarning($"[State Machine] Send Event: nothing on '{(otherObject.Value != null ? otherObject.Value.name : "nothing")}' to receive it ({receivers}{(string.IsNullOrEmpty(fsmName) ? "" : $" named '{fsmName}'")}).", gameObject);
                    break;
                case Target.AllStateMachines:
                    StateMachineRunner.SendGlobalEvent(data);
                    break;
                case Target.Parent:
                    if (Fsm.Parent != null)
                    {
                        data.Origin = Fsm;
                        Fsm.Parent.SendEvent(data);
                    }
                    else
                        Debug.LogWarning("[State Machine] Send Event to Parent: this machine isn't a sub-machine.", gameObject);
                    break;
                case Target.Everything:
                    // Behavior trees' global events also reach every state machine
                    BehaviorTreeRunner.SendGlobalEvent(data.ToShared());
                    break;
                default:
                    SendEvent(data);
                    break;
            }

            Finish();
        }
    }

    [Serializable]
    [ActionCategory("Events")]
    [ActionDescription("Picks one of several events at random by weight (A 10, B 30, C 50 = 11% / 33% / 56%) and sends it. Optionally never the same twice in a row.")]
    public class RandomEvent : FsmAction
    {
        [Serializable]
        public class Option
        {
            [FsmEvent] public string eventName = "";
            public SharedFloat weight = 1f;
        }

        public List<Option> options = new List<Option>();
        public bool noRepeat = true;

        [NonSerialized] private int _last = -1;

        public override string GetSummary() => $"{options.Count} events";
        public override UpdateModes SupportedModes => UpdateModes.Once;

        public override void Execute()
        {
            float total = 0f;
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i] != null && !(noRepeat && i == _last && options.Count > 1))
                    total += Mathf.Max(0f, options[i].weight.Value);
            }

            if (total <= 0f)
                return;

            float roll = UnityEngine.Random.value * total;
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i] == null || (noRepeat && i == _last && options.Count > 1))
                    continue;

                roll -= Mathf.Max(0f, options[i].weight.Value);
                if (roll <= 0f)
                {
                    _last = i;
                    SendEvent(options[i].eventName);
                    return;
                }
            }
        }
    }

    [Serializable]
    [ActionCategory("Events")]
    [ActionDescription("Stores the data of the event that entered this state (number, text, object, position, sender) in variables.")]
    public class GetEventData : FsmAction
    {
        public SharedFloat storeNumber = new SharedFloat();
        public SharedString storeText = new SharedString();
        public SharedGameObject storeObject = new SharedGameObject();
        public SharedVector3 storePosition = new SharedVector3();
        public SharedGameObject storeSender = new SharedGameObject();

        public override UpdateModes SupportedModes => UpdateModes.Once;

        public override void Execute()
        {
            FsmEventData data = Fsm.LastEvent;
            storeNumber.Value = data.Number;
            storeText.Value = data.Text ?? "";
            storeObject.Value = data.Object;
            storePosition.Value = data.Position;
            storeSender.Value = data.Sender;
        }
    }

    [Serializable]
    [ActionCategory("Variables")]
    [ActionDescription("Copies a variable from another object's state machine or behavior tree into one of this machine's variables.")]
    public class GetVariableOnOther : FsmAction
    {
        [Tooltip("The object whose machine or tree has the variable.")]
        public SharedGameObject otherObject = new SharedGameObject();
        public ReceiverKind from = ReceiverKind.Both;
        [Tooltip("Only the machine with this FSM Name, or the tree with this tree asset name. Empty = the first that has the variable.")]
        public string receiverName = "";
        [Tooltip("The variable's name over there.")]
        public string otherVariable = "";
        [Tooltip("This machine's variable to copy it into.")]
        public string storeIn = "";
        [Tooltip("Sent when the variable isn't found or the types don't fit.")]
        [FsmEvent] public string failedEvent = "";

        public override string GetSummary() => $"{otherObject}.{otherVariable} → {storeIn}";
        public override UpdateModes SupportedModes => UpdateModes.Once | UpdateModes.EveryFrame;

        public override void Execute()
        {
            SharedVariable source = AIEvents.FindVariable(otherObject.Value, otherVariable, from, receiverName);
            if (!AIEvents.Copy(source, Fsm.GetVariable(storeIn)) && !string.IsNullOrEmpty(failedEvent))
                SendEvent(failedEvent);
        }
    }

    [Serializable]
    [ActionCategory("Variables")]
    [ActionDescription("Sets a variable on another object's state machine or behavior tree to the value of one of this machine's variables.")]
    public class SetVariableOnOther : FsmAction
    {
        [Tooltip("The object whose machine or tree has the variable.")]
        public SharedGameObject otherObject = new SharedGameObject();
        public ReceiverKind on = ReceiverKind.Both;
        [Tooltip("Only the machine with this FSM Name, or the tree with this tree asset name. Empty = the first that has the variable.")]
        public string receiverName = "";
        [Tooltip("The variable's name over there.")]
        public string otherVariable = "";
        [Tooltip("This machine's variable whose value is sent.")]
        public string valueFrom = "";
        [Tooltip("Sent when the variable isn't found or the types don't fit.")]
        [FsmEvent] public string failedEvent = "";

        public override string GetSummary() => $"{otherObject}.{otherVariable} = {valueFrom}";
        public override UpdateModes SupportedModes => UpdateModes.Once | UpdateModes.EveryFrame;

        public override void Execute()
        {
            SharedVariable destination = AIEvents.FindVariable(otherObject.Value, otherVariable, on, receiverName);
            if (!AIEvents.Copy(Fsm.GetVariable(valueFrom), destination) && !string.IsNullOrEmpty(failedEvent))
                SendEvent(failedEvent);
        }
    }

    [Serializable]
    [ActionCategory("Debug")]
    [ActionDescription("Writes a message to the Console.")]
    public class Log : FsmAction
    {
        public SharedString message = "Hello from the state machine";
        public LogType type = LogType.Log;

        public override string GetSummary() => message.ToString();

        public override void Execute()
        {
            string text = $"[{gameObject.name} : {State.name}] {message.Value}";
            if (type == LogType.Warning) Debug.LogWarning(text, gameObject);
            else if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Debug.LogError(text, gameObject);
            else Debug.Log(text, gameObject);
        }
    }

    // ======================================================================
    // Logic (tests send an event depending on the result)
    // ======================================================================

    [Serializable]
    [ActionCategory("Logic")]
    [ActionDescription("Sends True Event or False Event depending on a bool. Every Frame keeps checking.")]
    public class BoolTest : FsmAction
    {
        public SharedBool value = false;
        [FsmEvent] public string trueEvent = "";
        [FsmEvent] public string falseEvent = "";

        public override string GetSummary() => $"{value}? {trueEvent} : {falseEvent}";

        public override void Execute() => SendEvent(value.Value ? trueEvent : falseEvent);
    }

    [Serializable]
    [ActionCategory("Logic")]
    [ActionDescription("Compares two numbers and sends True Event or False Event.")]
    public class FloatCompare : FsmAction
    {
        public SharedFloat a = 0f;
        public Comparison comparison = Comparison.GreaterOrEqual;
        public SharedFloat b = 0f;
        [FsmEvent] public string trueEvent = "";
        [FsmEvent] public string falseEvent = "";

        public override string GetSummary() => $"{a} {comparison.Symbol()} {b}";

        public override void Execute() => SendEvent(comparison.Evaluate(a.Value, b.Value) ? trueEvent : falseEvent);
    }

    [Serializable]
    [ActionCategory("Logic")]
    [ActionDescription("Compares two whole numbers and sends True Event or False Event.")]
    public class IntCompare : FsmAction
    {
        public SharedInt a = 0;
        public Comparison comparison = Comparison.GreaterOrEqual;
        public SharedInt b = 0;
        [FsmEvent] public string trueEvent = "";
        [FsmEvent] public string falseEvent = "";

        public override string GetSummary() => $"{a} {comparison.Symbol()} {b}";

        public override void Execute() => SendEvent(comparison.Evaluate(a.Value, b.Value) ? trueEvent : falseEvent);
    }

    [Serializable]
    [ActionCategory("Logic")]
    [ActionDescription("Sends Equal Event or Not Equal Event depending on whether two texts match.")]
    public class StringCompare : FsmAction
    {
        public SharedString a = "";
        public SharedString b = "";
        public bool ignoreCase = true;
        [FsmEvent] public string equalEvent = "";
        [FsmEvent] public string notEqualEvent = "";

        public override string GetSummary() => $"{a} = {b}";

        public override void Execute()
        {
            bool equal = string.Equals(a.Value, b.Value, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            SendEvent(equal ? equalEvent : notEqualEvent);
        }
    }

    // ======================================================================
    // Variables
    // ======================================================================

    /// <summary>Base for "Set X" actions: writes Value into a variable.</summary>
    [Serializable]
    public abstract class SetVariableAction<TShared, TValue> : FsmAction where TShared : SharedVariable<TValue>, new()
    {
        [Tooltip("The variable to change (use the V button to pick it).")]
        public TShared variable = new TShared();
        public TShared value = new TShared();

        public override string GetSummary() => $"{variable} = {value}";
        public override void Execute() => variable.Value = value.Value;
    }

    [Serializable, ActionCategory("Variables"), ActionDescription("Sets a bool variable.")]
    public class SetBool : SetVariableAction<SharedBool, bool> { }

    [Serializable, ActionCategory("Variables"), ActionDescription("Sets a number variable.")]
    public class SetFloat : SetVariableAction<SharedFloat, float> { }

    [Serializable, ActionCategory("Variables"), ActionDescription("Sets a whole-number variable.")]
    public class SetInt : SetVariableAction<SharedInt, int> { }

    [Serializable, ActionCategory("Variables"), ActionDescription("Sets a text variable.")]
    public class SetString : SetVariableAction<SharedString, string> { }

    [Serializable, ActionCategory("Variables"), ActionDescription("Sets a Vector3 variable.")]
    public class SetVector3 : SetVariableAction<SharedVector3, Vector3> { }

    [Serializable, ActionCategory("Variables"), ActionDescription("Sets a GameObject variable.")]
    public class SetGameObject : SetVariableAction<SharedGameObject, GameObject> { }

    [Serializable]
    [ActionCategory("Variables")]
    [ActionDescription("Flips a bool variable (true becomes false and back).")]
    public class BoolFlip : FsmAction
    {
        public SharedBool variable = new SharedBool();
        public override string GetSummary() => $"flip {variable}";
        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override void Execute() => variable.Value = !variable.Value;
    }

    [Serializable]
    [ActionCategory("Variables")]
    [ActionDescription("Adds to a number variable. Per Second makes it a rate (use with Every Frame).")]
    public class FloatAdd : FsmAction
    {
        public SharedFloat variable = new SharedFloat();
        public SharedFloat add = 1f;
        public bool perSecond = false;

        public override string GetSummary() => $"{variable} += {add}" + (perSecond ? "/s" : "");
        public override void Execute() => variable.Value += perSecond ? add.Value * Time.deltaTime : add.Value;
    }

    [Serializable]
    [ActionCategory("Variables")]
    [ActionDescription("Adds to a whole-number variable (use a negative number to subtract). Optionally sends an event when it reaches a value (counters).")]
    public class IntAdd : FsmAction
    {
        public SharedInt variable = new SharedInt();
        public SharedInt add = 1;
        [Tooltip("Optional: send Reached Event when the variable gets to (or past) this.")]
        public bool useTarget = false;
        public SharedInt target = 3;
        [FsmEvent] public string reachedEvent = "";

        public override string GetSummary() => $"{variable} += {add}" + (useTarget ? $" (at {target} → {reachedEvent})" : "");
        public override UpdateModes SupportedModes => UpdateModes.Once;

        public override void Execute()
        {
            variable.Value += add.Value;
            bool reached = add.Value >= 0 ? variable.Value >= target.Value : variable.Value <= target.Value;
            if (useTarget && reached)
                SendEvent(reachedEvent);
        }
    }
}
