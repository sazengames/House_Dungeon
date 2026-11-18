// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): math, random, switches, watchers and timers.
using System;
using System.Collections.Generic;
using DemonIncursion.BehaviorTrees;
using UnityEngine;

namespace DemonIncursion.StateMachines
{
    // ======================================================================
    // Math
    // ======================================================================

    public enum FloatOp { Add, Subtract, Multiply, Divide, Min, Max, Power, Modulo }

    [Serializable]
    [ActionCategory("Math")]
    [ActionDescription("Result = A (op) B. Every Frame keeps it updated.")]
    public class FloatOperation : FsmAction
    {
        public SharedFloat a = 0f;
        public FloatOp operation = FloatOp.Add;
        public SharedFloat b = 1f;
        public SharedFloat storeResult = new SharedFloat();

        public override string GetSummary() => $"{storeResult} = {a} {Symbol(operation)} {b}";

        public override void Execute()
        {
            float x = a.Value, y = b.Value;
            switch (operation)
            {
                case FloatOp.Add: storeResult.Value = x + y; break;
                case FloatOp.Subtract: storeResult.Value = x - y; break;
                case FloatOp.Multiply: storeResult.Value = x * y; break;
                case FloatOp.Divide: storeResult.Value = Mathf.Approximately(y, 0f) ? 0f : x / y; break;
                case FloatOp.Min: storeResult.Value = Mathf.Min(x, y); break;
                case FloatOp.Max: storeResult.Value = Mathf.Max(x, y); break;
                case FloatOp.Power: storeResult.Value = Mathf.Pow(x, y); break;
                case FloatOp.Modulo: storeResult.Value = Mathf.Approximately(y, 0f) ? 0f : Mathf.Repeat(x, y); break;
            }
        }

        internal static string Symbol(FloatOp op)
        {
            switch (op)
            {
                case FloatOp.Add: return "+";
                case FloatOp.Subtract: return "−";
                case FloatOp.Multiply: return "×";
                case FloatOp.Divide: return "÷";
                case FloatOp.Power: return "^";
                case FloatOp.Modulo: return "mod";
                default: return op.ToString().ToLowerInvariant();
            }
        }
    }

    [Serializable]
    [ActionCategory("Math")]
    [ActionDescription("Result = A (op) B for whole numbers. Every Frame keeps it updated.")]
    public class IntOperation : FsmAction
    {
        public SharedInt a = 0;
        public FloatOp operation = FloatOp.Add;
        public SharedInt b = 1;
        public SharedInt storeResult = new SharedInt();

        public override string GetSummary() => $"{storeResult} = {a} {FloatOperation.Symbol(operation)} {b}";

        public override void Execute()
        {
            int x = a.Value, y = b.Value;
            switch (operation)
            {
                case FloatOp.Add: storeResult.Value = x + y; break;
                case FloatOp.Subtract: storeResult.Value = x - y; break;
                case FloatOp.Multiply: storeResult.Value = x * y; break;
                case FloatOp.Divide: storeResult.Value = y == 0 ? 0 : x / y; break;
                case FloatOp.Min: storeResult.Value = Mathf.Min(x, y); break;
                case FloatOp.Max: storeResult.Value = Mathf.Max(x, y); break;
                case FloatOp.Power: storeResult.Value = Mathf.RoundToInt(Mathf.Pow(x, y)); break;
                case FloatOp.Modulo: storeResult.Value = y == 0 ? 0 : ((x % y) + y) % y; break;
            }
        }
    }

    [Serializable]
    [ActionCategory("Math")]
    [ActionDescription("Keeps a float variable between Min and Max.")]
    public class FloatClamp : FsmAction
    {
        public SharedFloat variable = new SharedFloat();
        public SharedFloat min = 0f;
        public SharedFloat max = 1f;

        public override string GetSummary() => $"{variable} in {min}..{max}";
        public override void Execute() => variable.Value = Mathf.Clamp(variable.Value, min.Value, max.Value);
    }

    [Serializable]
    [ActionCategory("Math")]
    [ActionDescription("Changes a float from one value to another over time (fades, timers, meters).")]
    public class FloatInterpolate : FsmAction
    {
        public SharedFloat from = 0f;
        public SharedFloat to = 1f;
        public SharedFloat time = 1f;
        public Ease ease = Ease.Linear;
        public SharedFloat storeResult = new SharedFloat();
        [FsmEvent] public string finishEvent = "";

        [NonSerialized] private float _start;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;
        public override string GetSummary() => $"{storeResult}: {from} → {to} in {time} s";

        public override void OnStart() => _start = Time.time;

        public override void Execute()
        {
            float t = Mathf.Clamp01((Time.time - _start) / Mathf.Max(0.0001f, time.Value));
            Progress = t;
            storeResult.Value = Mathf.LerpUnclamped(from.Value, to.Value, EaseUtility.Apply(ease, t));
            if (t >= 1f)
            {
                SendEvent(finishEvent);
                Finish();
            }
        }
    }

    public enum VectorOp { Add, Subtract, Scale, Normalize, Lerp, Cross, ClampLength }

    [Serializable]
    [ActionCategory("Math")]
    [ActionDescription("Result = A (op) B for positions and directions. Scale, Lerp and Clamp Length use Amount.")]
    public class Vector3Operation : FsmAction
    {
        public SharedVector3 a = new SharedVector3();
        public VectorOp operation = VectorOp.Add;
        public SharedVector3 b = new SharedVector3();
        public SharedFloat amount = 1f;
        public SharedVector3 storeResult = new SharedVector3();

        public override string GetSummary() => $"{storeResult} = {a} {operation} {b}";

        public override void Execute()
        {
            Vector3 x = a.Value, y = b.Value;
            switch (operation)
            {
                case VectorOp.Add: storeResult.Value = x + y; break;
                case VectorOp.Subtract: storeResult.Value = x - y; break;
                case VectorOp.Scale: storeResult.Value = x * amount.Value; break;
                case VectorOp.Normalize: storeResult.Value = x.normalized; break;
                case VectorOp.Lerp: storeResult.Value = Vector3.Lerp(x, y, amount.Value); break;
                case VectorOp.Cross: storeResult.Value = Vector3.Cross(x, y); break;
                case VectorOp.ClampLength: storeResult.Value = Vector3.ClampMagnitude(x, amount.Value); break;
            }
        }
    }

    [Serializable]
    [ActionCategory("Math")]
    [ActionDescription("Distance between two objects. Can send Near / Far events against a limit (Every Frame keeps checking).")]
    public class GetDistance : FsmAction
    {
        [Tooltip("Empty = this object.")]
        public SharedGameObject from = new SharedGameObject();
        public SharedGameObject to = new SharedGameObject();
        public SharedFloat storeDistance = new SharedFloat();
        [Tooltip("0 = don't compare.")]
        public SharedFloat limit = 0f;
        [FsmEvent] public string nearEvent = "";
        [FsmEvent] public string farEvent = "";

        public override string GetSummary() => $"to {to}" + (limit.IsShared || limit.Value > 0f ? $" (limit {limit})" : "");
        public override bool CanExecute() => to.Value != null || to.IsShared;

        public override void Execute()
        {
            if (to.Value == null)
                return;

            float d = Vector3.Distance(OwnerOr(from).transform.position, to.Value.transform.position);
            storeDistance.Value = d;
            if (limit.Value > 0f)
                SendEvent(d <= limit.Value ? nearEvent : farEvent);
        }
    }

    // ======================================================================
    // Random
    // ======================================================================

    [Serializable]
    [ActionCategory("Random")]
    [ActionDescription("Picks a random number between Min and Max.")]
    public class RandomFloat : FsmAction
    {
        public SharedFloat min = 0f;
        public SharedFloat max = 1f;
        public SharedFloat storeResult = new SharedFloat();

        public override string GetSummary() => $"{storeResult} = {min}..{max}";
        public override void Execute() => storeResult.Value = UnityEngine.Random.Range(min.Value, max.Value);
    }

    [Serializable]
    [ActionCategory("Random")]
    [ActionDescription("Picks a random whole number from Min to Max (both included).")]
    public class RandomInt : FsmAction
    {
        public SharedInt min = 1;
        public SharedInt max = 6;
        public SharedInt storeResult = new SharedInt();

        public override string GetSummary() => $"{storeResult} = {min}..{max}";
        public override void Execute() => storeResult.Value = UnityEngine.Random.Range(min.Value, max.Value + 1);
    }

    [Serializable]
    [ActionCategory("Random")]
    [ActionDescription("Rolls a chance (0 to 1, e.g. 0.25 = 25%) and sends Success or Fail.")]
    public class RandomChance : FsmAction
    {
        [Tooltip("0 = never, 1 = always.")]
        public SharedFloat chance = 0.5f;
        [FsmEvent] public string successEvent = "";
        [FsmEvent] public string failEvent = "";
        public SharedBool storeResult = new SharedBool();

        public override string GetSummary() => chance.IsShared ? chance.ToString() : (chance.Value * 100f).ToString("0.#") + "%";

        public override void Execute()
        {
            bool hit = UnityEngine.Random.value < chance.Value;
            storeResult.Value = hit;
            SendEvent(hit ? successEvent : failEvent);
        }
    }

    // ======================================================================
    // Switches & watchers
    // ======================================================================

    [Serializable]
    [ActionCategory("Logic")]
    [ActionDescription("Sends the event matching a whole number (e.g. 1 → ONE, 2 → TWO), or Default Event.")]
    public class IntSwitch : FsmAction
    {
        [Serializable]
        public class Case
        {
            public int value;
            [FsmEvent] public string eventName = "";
        }

        public SharedInt value = new SharedInt();
        public List<Case> cases = new List<Case>();
        [FsmEvent] public string defaultEvent = "";

        public override string GetSummary() => $"{value}: {cases.Count} cases";

        public override void Execute()
        {
            foreach (Case c in cases)
            {
                if (c != null && c.value == value.Value)
                {
                    SendEvent(c.eventName);
                    return;
                }
            }

            SendEvent(defaultEvent);
        }
    }

    [Serializable]
    [ActionCategory("Logic")]
    [ActionDescription("Sends the event matching a text value (e.g. \"red\" → RED), or Default Event.")]
    public class StringSwitch : FsmAction
    {
        [Serializable]
        public class Case
        {
            public string value = "";
            [FsmEvent] public string eventName = "";
        }

        public SharedString value = new SharedString();
        public bool ignoreCase = true;
        public List<Case> cases = new List<Case>();
        [FsmEvent] public string defaultEvent = "";

        public override string GetSummary() => $"{value}: {cases.Count} cases";

        public override void Execute()
        {
            StringComparison comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            foreach (Case c in cases)
            {
                if (c != null && string.Equals(c.value, value.Value, comparison))
                {
                    SendEvent(c.eventName);
                    return;
                }
            }

            SendEvent(defaultEvent);
        }
    }

    [Serializable]
    [ActionCategory("Logic")]
    [ActionDescription("Sends True Event if all (or any) of the bools are true, otherwise False Event.")]
    public class BoolAllTrue : FsmAction
    {
        public List<SharedBool> bools = new List<SharedBool>();
        [Tooltip("Any one true is enough.")]
        public bool any = false;
        [FsmEvent] public string trueEvent = "";
        [FsmEvent] public string falseEvent = "";

        public override string GetSummary() => $"{(any ? "any" : "all")} of {bools.Count}";

        public override void Execute()
        {
            bool result = !any;
            foreach (SharedBool b in bools)
            {
                if (b == null)
                    continue;
                if (any && b.Value) { result = true; break; }
                if (!any && !b.Value) { result = false; break; }
            }

            SendEvent(result ? trueEvent : falseEvent);
        }
    }

    /// <summary>Base for "watch a variable and send an event when it changes".</summary>
    [Serializable]
    public abstract class VariableChanged<TShared, TValue> : FsmAction where TShared : SharedVariable<TValue>, new()
    {
        public TShared variable = new TShared();
        [FsmEvent] public string changedEvent = "";

        [NonSerialized] private TValue _last;

        public override UpdateMode DefaultMode => UpdateMode.EveryFrame;
        public override UpdateModes SupportedModes => UpdateModes.EveryFrame | UpdateModes.LateUpdate;
        public override string GetSummary() => $"{variable} → {changedEvent}";

        public override void OnStart() => _last = variable.Value;

        public override void Execute()
        {
            TValue now = variable.Value;
            if (EqualityComparer<TValue>.Default.Equals(now, _last))
                return;
            _last = now;
            SendEvent(changedEvent);
        }
    }

    [Serializable]
    [ActionCategory("Logic")]
    [ActionDescription("Sends an event when a bool variable changes.")]
    public class BoolChanged : VariableChanged<SharedBool, bool> { }

    [Serializable]
    [ActionCategory("Logic")]
    [ActionDescription("Sends an event when an int variable changes.")]
    public class IntChanged : VariableChanged<SharedInt, int> { }

    [Serializable]
    [ActionCategory("Logic")]
    [ActionDescription("Sends an event when a float variable changes.")]
    public class FloatChanged : VariableChanged<SharedFloat, float> { }

    // ======================================================================
    // Time
    // ======================================================================

    [Serializable]
    [ActionCategory("Time")]
    [ActionDescription("Counts every Interval seconds while the state is active: adds 1 to Count and sends Tick Event. " +
                       "With Repeat > 0, sends Finish Event (or just finishes) after that many ticks.")]
    public class RepeatTimer : FsmAction
    {
        public SharedFloat interval = 1f;
        [Tooltip("0 = forever.")]
        public SharedInt repeat = 0;
        [FsmEvent] public string tickEvent = "";
        [FsmEvent] public string finishEvent = "";
        public SharedInt storeCount = new SharedInt();

        [NonSerialized] private float _next;
        [NonSerialized] private int _count;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;
        public override string GetSummary() => $"every {interval} s" + (repeat.IsShared || repeat.Value > 0 ? $", {repeat}×" : "");

        public override void OnStart()
        {
            _count = 0;
            storeCount.Value = 0;
            _next = Time.time + Mathf.Max(0.01f, interval.Value);
        }

        public override void Execute()
        {
            Progress = repeat.Value > 0 ? (float)_count / repeat.Value : 0f;
            if (Time.time < _next)
                return;

            _next += Mathf.Max(0.01f, interval.Value);
            _count++;
            storeCount.Value = _count;
            SendEvent(tickEvent);

            if (repeat.Value > 0 && _count >= repeat.Value)
            {
                SendEvent(finishEvent);
                Finish();
            }
        }
    }

    [Serializable]
    [ActionCategory("Time")]
    [ActionDescription("Sets the game speed (1 = normal, 0.2 = slow motion, 0 = paused). Optionally puts it back when the state exits.")]
    public class SetTimeScale : FsmAction
    {
        public SharedFloat timeScale = 1f;
        public bool resetOnExit = true;

        [NonSerialized] private float _previous = 1f;

        public override string GetSummary() => $"×{timeScale}";
        public override UpdateModes SupportedModes => UpdateModes.Once;

        public override void Execute()
        {
            _previous = Time.timeScale;
            Time.timeScale = Mathf.Max(0f, timeScale.Value);
        }

        public override void OnStateExit()
        {
            if (resetOnExit)
                Time.timeScale = _previous;
        }
    }

    [Serializable]
    [ActionCategory("Time")]
    [ActionDescription("Stores how long the machine has been in this state (Every Frame keeps it updated).")]
    public class GetTimeInState : FsmAction
    {
        public SharedFloat storeTime = new SharedFloat();

        public override UpdateMode DefaultMode => UpdateMode.EveryFrame;
        public override void Execute() => storeTime.Value = TimeInState;
    }
}
