// SazenEngine: one event package shared by behavior trees and state machines.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>
    /// What travels with an event, the same for behavior trees and state machines:
    /// a name and five data slots (number, text, object, position, who sent it).
    /// </summary>
    public struct AIEvent
    {
        public string Name;
        public float Number;
        public string Text;
        public GameObject Object;
        public Vector3 Position;
        public GameObject Sender;

        public AIEvent(string name, GameObject sender = null)
        {
            Name = name;
            Number = 0f;
            Text = null;
            Object = null;
            Position = sender != null ? sender.transform.position : Vector3.zero;
            Sender = sender;
        }
    }

    /// <summary>Which kind of receiver an event or variable lookup should reach on an object.</summary>
    public enum ReceiverKind
    {
        [Tooltip("Behavior trees and state machines.")] Both,
        [Tooltip("Only behavior trees.")] BehaviorTrees,
        [Tooltip("Only state machines.")] StateMachines
    }

    /// <summary>Anything that can receive a <see cref="AIEvent"/> (Behavior Tree Runner, Demon Incursion FSM).</summary>
    public interface IAIEventReceiver
    {
        bool IsStateMachine { get; }

        /// <summary>True if this receiver answers to <paramref name="receiverName"/> (empty = any).</summary>
        bool MatchesName(string receiverName);

        void ReceiveEvent(AIEvent aiEvent);
    }

    /// <summary>Anything that has named variables other objects may read or change.</summary>
    public interface IBehaviorVariableHost
    {
        bool IsStateMachine { get; }
        bool MatchesName(string receiverName);
        SharedVariable GetVariable(string variableName);
    }

    /// <summary>Helpers to reach the trees and machines on an object.</summary>
    public static class AIEvents
    {
        private static readonly List<MonoBehaviour> Buffer = new List<MonoBehaviour>();

        /// <summary>
        /// Sends an event to the trees and/or machines on <paramref name="target"/> (and its children).
        /// <paramref name="receiverName"/> picks a state machine by FSM Name (empty = all). Returns how many received it.
        /// </summary>
        public static int Send(GameObject target, AIEvent aiEvent, ReceiverKind kind = ReceiverKind.Both, string receiverName = "")
        {
            if (target == null || string.IsNullOrEmpty(aiEvent.Name))
                return 0;

            int count = 0;
            Buffer.Clear();
            target.GetComponentsInChildren(Buffer);
            for (int i = 0; i < Buffer.Count; i++)
            {
                if (Buffer[i] is IAIEventReceiver receiver && Accepts(receiver.IsStateMachine, kind) && receiver.MatchesName(receiverName))
                {
                    receiver.ReceiveEvent(aiEvent);
                    count++;
                }
            }

            Buffer.Clear();
            return count;
        }

        /// <summary>The first tree or machine on <paramref name="target"/> that has this variable, or null.</summary>
        public static SharedVariable FindVariable(GameObject target, string variableName, ReceiverKind kind = ReceiverKind.Both, string receiverName = "")
        {
            if (target == null || string.IsNullOrEmpty(variableName))
                return null;

            SharedVariable found = null;
            Buffer.Clear();
            target.GetComponentsInChildren(Buffer);
            for (int i = 0; i < Buffer.Count && found == null; i++)
            {
                if (Buffer[i] is IBehaviorVariableHost host && Accepts(host.IsStateMachine, kind) && host.MatchesName(receiverName))
                    found = host.GetVariable(variableName);
            }

            Buffer.Clear();
            return found;
        }

        /// <summary>
        /// Copies a variable's value into another variable. Same type, or a number into a number (int / float).
        /// Returns false (and leaves <paramref name="to"/> alone) if the types don't fit.
        /// </summary>
        public static bool Copy(SharedVariable from, SharedVariable to)
        {
            if (from == null || to == null)
                return false;

            object value = from.BoxedValue;
            Type target = to.ValueType;

            if (value == null)
            {
                if (target.IsValueType)
                    return false;
                to.BoxedValue = null;
                return true;
            }

            if (target.IsInstanceOfType(value))
            {
                to.BoxedValue = value;
                return true;
            }

            if (target == typeof(float) && value is int i)
            {
                to.BoxedValue = (float)i;
                return true;
            }

            if (target == typeof(int) && value is float f)
            {
                to.BoxedValue = Mathf.RoundToInt(f);
                return true;
            }

            if (target == typeof(string))
            {
                to.BoxedValue = value.ToString();
                return true;
            }

            // A GameObject variable can take a component's object, and the other way round
            if (target == typeof(GameObject) && value is Component component)
            {
                to.BoxedValue = component.gameObject;
                return true;
            }

            if (typeof(Component).IsAssignableFrom(target) && value is GameObject go)
            {
                Component match = go.GetComponent(target);
                if (match != null)
                {
                    to.BoxedValue = match;
                    return true;
                }
            }

            return false;
        }

        private static bool Accepts(bool isStateMachine, ReceiverKind kind) =>
            kind == ReceiverKind.Both || (kind == ReceiverKind.StateMachines) == isStateMachine;
    }
}
