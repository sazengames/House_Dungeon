// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    // ======================================================================
    // Basic
    // ======================================================================

    [Serializable]
    [TaskCategory("Actions")]
    [TaskDescription("Waits, then succeeds. Paused time doesn't count.")]
    public class Wait : ActionTask
    {
        [Tooltip("Seconds.")]
        public SharedFloat duration = 1f;
        [Tooltip("Wait a random time between Min and Max instead.")]
        public SharedBool randomize = false;
        public SharedFloat min = 1f;
        public SharedFloat max = 2f;

        [NonSerialized] private float _endTime;
        [NonSerialized] private float _length;

        public override string GetSummary() => randomize.Value && !randomize.IsShared ? $"{min}–{max} s" : $"{duration} s";

        /// <summary>0..1 progress through the wait.</summary>
        public float Progress => _length > 0f ? Mathf.Clamp01(1f - (_endTime - TreeTime) / _length) : 1f;

        public override void OnStart()
        {
            _length = randomize.Value ? UnityEngine.Random.Range(min.Value, max.Value) : duration.Value;
            _endTime = TreeTime + _length;
        }

        public override TaskStatus OnUpdate() => TreeTime >= _endTime ? TaskStatus.Success : TaskStatus.Running;
    }

    [Serializable]
    [TaskCategory("Actions")]
    [TaskDescription("Runs forever (never finishes). Useful as a placeholder, or under a Parallel.")]
    public class Idle : ActionTask
    {
        public override TaskStatus OnUpdate() => TaskStatus.Running;
    }

    [Serializable]
    [TaskCategory("Actions")]
    [TaskDescription("Writes a message to the Console and succeeds.")]
    public class Log : ActionTask
    {
        public enum Level { Info, Warning, Error }

        public SharedString message = "Hello from the behavior tree";
        public Level level = Level.Info;
        [Tooltip("Put the AI's name in front of the message.")]
        public bool includeName = true;

        public override string GetSummary() => message.ToString();

        public override TaskStatus OnUpdate()
        {
            string text = includeName ? $"[{Owner.name}] {message.Value}" : message.Value;

            switch (level)
            {
                case Level.Warning: Debug.LogWarning(text, Owner); break;
                case Level.Error: Debug.LogError(text, Owner); break;
                default: Debug.Log(text, Owner); break;
            }

            return TaskStatus.Success;
        }
    }

    // ======================================================================
    // Variables
    // ======================================================================

    /// <summary>Base for "Set X": copies a value (or another variable) into a variable.</summary>
    [Serializable]
    public abstract class SetVariableTask<TShared, TValue> : ActionTask where TShared : SharedVariable<TValue>
    {
        [Tooltip("The variable to change (switch it to a variable with the small button).")]
        public TShared variable;
        [Tooltip("The new value.")]
        public TShared value;

        public override string GetSummary() => $"{variable} = {value}";

        public override TaskStatus OnUpdate()
        {
            if (variable == null || value == null)
                return TaskStatus.Failure;

            variable.Value = value.Value;
            return TaskStatus.Success;
        }
    }

    [Serializable] [TaskCategory("Variables")] [TaskDescription("Sets a bool variable.")]
    public class SetBool : SetVariableTask<SharedBool, bool> { }

    [Serializable] [TaskCategory("Variables")] [TaskDescription("Sets an int variable.")]
    public class SetInt : SetVariableTask<SharedInt, int> { }

    [Serializable] [TaskCategory("Variables")] [TaskDescription("Sets a float variable.")]
    public class SetFloat : SetVariableTask<SharedFloat, float> { }

    [Serializable] [TaskCategory("Variables")] [TaskDescription("Sets a string variable.")]
    public class SetString : SetVariableTask<SharedString, string> { }

    [Serializable] [TaskCategory("Variables")] [TaskDescription("Sets a Vector3 variable.")]
    public class SetVector3 : SetVariableTask<SharedVector3, Vector3> { }

    [Serializable] [TaskCategory("Variables")] [TaskDescription("Sets a GameObject variable.")]
    public class SetGameObject : SetVariableTask<SharedGameObject, GameObject> { }

    [Serializable]
    [TaskCategory("Variables")]
    [TaskDescription("Adds to an int or float variable (use a negative amount to subtract).")]
    public class AddToFloat : ActionTask
    {
        public SharedFloat variable;
        public SharedFloat amount = 1f;

        public override string GetSummary() => $"{variable} += {amount}";

        public override TaskStatus OnUpdate()
        {
            if (variable == null)
                return TaskStatus.Failure;

            variable.Value += amount.Value;
            return TaskStatus.Success;
        }
    }

    // ======================================================================
    // Events and tree control
    // ======================================================================

    [Serializable]
    [TaskCategory("Events")]
    [TaskDescription("Sends an event to this tree, to the trees and state machines on another object, or to everything. Carries a number, text, object and position.")]
    public class SendEvent : ActionTask
    {
        public enum Target
        {
            [Tooltip("This behavior tree.")] ThisTree,
            [Tooltip("The behavior trees and/or state machines on Target Object.")] OtherObject,
            [Tooltip("Every behavior tree and every state machine (a global event).")] AllTrees
        }

        public string eventName = "MyEvent";
        public Target target = Target.ThisTree;
        [Tooltip("Other Object: the object to send to (its trees and machines, children included).")]
        public SharedGameObject targetObject;
        [Tooltip("Other Object: which receivers on it get the event.")]
        public ReceiverKind receivers = ReceiverKind.Both;
        [Tooltip("Other Object: only the state machine with this FSM Name, or the tree with this tree asset name. Empty = all of them.")]
        public string receiverName = "";

        [Header("Data (optional)")]
        [Tooltip("A number sent with the event.")]
        public SharedFloat number = 0f;
        [Tooltip("Text sent with the event.")]
        public SharedString text = "";
        [Tooltip("An object sent with the event (default: this AI).")]
        [UnityEngine.Serialization.FormerlySerializedAs("sender")]
        public SharedGameObject dataObject;
        [Tooltip("Send this position instead of this AI's position.")]
        public SharedBool customPosition = false;
        public SharedVector3 position;

        public override string GetSummary()
        {
            string to = target == Target.OtherObject ? $"{targetObject}{(receivers == ReceiverKind.Both ? "" : $" ({receivers})")}" : target == Target.AllTrees ? "everything" : "this tree";
            return $"{eventName} → {to}";
        }

        public override TaskStatus OnUpdate()
        {
            var data = new AIEvent(eventName, gameObject)
            {
                Number = number != null ? number.Value : 0f,
                Text = text != null ? text.Value : null,
                Object = dataObject != null && dataObject.Value != null ? dataObject.Value : gameObject,
                Position = customPosition != null && customPosition.Value && position != null ? position.Value : transform.position
            };

            switch (target)
            {
                case Target.AllTrees:
                    BehaviorTreeRunner.SendGlobalEvent(data);
                    return TaskStatus.Success;

                case Target.OtherObject:
                    GameObject other = targetObject != null ? targetObject.Value : null;
                    return AIEvents.Send(other, data, receivers, receiverName) > 0 ? TaskStatus.Success : TaskStatus.Failure;

                default:
                    Owner.SendEvent(data);
                    return TaskStatus.Success;
            }
        }
    }

    [Serializable]
    [TaskCategory("Events")]
    [TaskDescription("Stores the data of the last event this tree received (number, text, object, position, sender) in variables.")]
    public class GetEventData : ActionTask
    {
        [Tooltip("Only if the last event had this name (empty = any).")]
        public string eventName = "";
        public SharedFloat storeNumber;
        public SharedString storeText;
        public SharedGameObject storeObject;
        public SharedVector3 storePosition;
        public SharedGameObject storeSender;

        public override string GetSummary() => string.IsNullOrEmpty(eventName) ? "last event" : eventName;

        public override TaskStatus OnUpdate()
        {
            BehaviorEvent last = Owner.LastEvent;
            if (string.IsNullOrEmpty(last.Name) || (!string.IsNullOrEmpty(eventName) && last.Name != eventName))
                return TaskStatus.Failure;

            if (storeNumber != null) storeNumber.Value = last.Number;
            if (storeText != null) storeText.Value = last.Text ?? "";
            if (storeObject != null) storeObject.Value = last.Object;
            if (storePosition != null) storePosition.Value = last.Position;
            if (storeSender != null) storeSender.Value = last.Sender;
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("Variables")]
    [TaskDescription("Copies a variable from another object's behavior tree or state machine into one of this tree's variables.")]
    public class GetVariableOnOther : ActionTask
    {
        [Tooltip("The object whose tree or state machine has the variable.")]
        public SharedGameObject targetObject;
        public ReceiverKind from = ReceiverKind.Both;
        [Tooltip("Only the state machine with this FSM Name, or the tree with this tree asset name. Empty = the first that has the variable.")]
        public string receiverName = "";
        [Tooltip("The variable's name over there.")]
        public string otherVariable = "";
        [Tooltip("This tree's variable to copy it into.")]
        public string storeIn = "";

        public override string GetSummary() => $"{targetObject}.{otherVariable} → {storeIn}";

        public override TaskStatus OnUpdate()
        {
            SharedVariable source = AIEvents.FindVariable(targetObject != null ? targetObject.Value : null, otherVariable, from, receiverName);
            SharedVariable destination = Owner.GetVariable(storeIn);
            return AIEvents.Copy(source, destination) ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("Variables")]
    [TaskDescription("Sets a variable on another object's behavior tree or state machine to the value of one of this tree's variables.")]
    public class SetVariableOnOther : ActionTask
    {
        [Tooltip("The object whose tree or state machine has the variable.")]
        public SharedGameObject targetObject;
        public ReceiverKind on = ReceiverKind.Both;
        [Tooltip("Only the state machine with this FSM Name, or the tree with this tree asset name. Empty = the first that has the variable.")]
        public string receiverName = "";
        [Tooltip("The variable's name over there.")]
        public string otherVariable = "";
        [Tooltip("This tree's variable whose value is sent.")]
        public string valueFrom = "";

        public override string GetSummary() => $"{targetObject}.{otherVariable} = {valueFrom}";

        public override TaskStatus OnUpdate()
        {
            SharedVariable destination = AIEvents.FindVariable(targetObject != null ? targetObject.Value : null, otherVariable, on, receiverName);
            SharedVariable source = Owner.GetVariable(valueFrom);
            return AIEvents.Copy(source, destination) ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("Tree")]
    [TaskDescription("Triggers the Interrupt decorators with this name in this tree, stopping their branches.")]
    public class PerformInterruption : ActionTask
    {
        public string interruptName = "Interrupt";
        [Tooltip("What the interrupted branches return.")]
        public TaskStatus result = TaskStatus.Failure;

        public override string GetSummary() => interruptName;

        public override TaskStatus OnUpdate()
        {
            Owner.PerformInterruption(interruptName, result);
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("Tree")]
    [TaskDescription("Restarts this tree from the top on the next tick.")]
    public class RestartTree : ActionTask
    {
        public override TaskStatus OnUpdate()
        {
            Owner.RequestRestart();
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("Tree")]
    [TaskDescription("Stops this tree after this tick.")]
    public class StopTree : ActionTask
    {
        public override TaskStatus OnUpdate()
        {
            Owner.RequestStop();
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("Tree")]
    [TaskDescription("Runs another behavior tree asset here, as if its tasks were part of this tree. Its variables are added to this tree's (same names are shared).")]
    public class BehaviorTreeReference : ActionTask
    {
        public BehaviorTreeAsset tree;

        [NonSerialized] internal Task SubtreeRoot;

        public override string GetSummary() => tree != null ? tree.name : "No tree";

        public override TaskStatus OnUpdate() => SubtreeRoot != null ? TaskRunner.Execute(SubtreeRoot) : TaskStatus.Failure;

        internal override void AbortRunningChildren()
        {
            if (SubtreeRoot != null && SubtreeRoot.IsRunning)
                TaskRunner.Abort(SubtreeRoot);
        }
    }

    // ======================================================================
    // Stacked
    // ======================================================================

    public enum StackMode
    {
        [Tooltip("Run them in order; succeed when all succeed (stop at the first failure).")]
        All,
        [Tooltip("Run them in order; succeed at the first success.")]
        Any
    }

    [Serializable]
    [TaskCategory("Actions")]
    [TaskDescription("Several actions inside one node, run in order. Keeps trees small.")]
    public class StackedAction : ActionTask
    {
        [SerializeReference] public List<ActionTask> actions = new List<ActionTask>();
        public StackMode mode = StackMode.All;

        [NonSerialized] private int _current;

        public override string GetSummary() => $"{actions.Count} actions ({mode})";

        internal override void CollectOwnedTasks(List<Task> results)
        {
            for (int i = 0; i < actions.Count; i++)
            {
                if (actions[i] != null)
                    results.Add(actions[i]);
            }
        }

        internal override void ResetRuntimeState() => _current = 0;

        public override TaskStatus OnUpdate()
        {
            while (_current < actions.Count)
            {
                ActionTask action = actions[_current];
                if (action == null || action.Disabled)
                {
                    _current++;
                    continue;
                }

                TaskStatus status = TaskRunner.Execute(action);
                if (status == TaskStatus.Running)
                    return TaskStatus.Running;

                if (mode == StackMode.All && status == TaskStatus.Failure)
                    return TaskStatus.Failure;

                if (mode == StackMode.Any && status == TaskStatus.Success)
                    return TaskStatus.Success;

                _current++;
            }

            return mode == StackMode.All ? TaskStatus.Success : TaskStatus.Failure;
        }

        internal override void AbortRunningChildren()
        {
            for (int i = 0; i < actions.Count; i++)
            {
                if (actions[i] != null && actions[i].IsRunning)
                    TaskRunner.Abort(actions[i]);
            }
        }
    }
}
