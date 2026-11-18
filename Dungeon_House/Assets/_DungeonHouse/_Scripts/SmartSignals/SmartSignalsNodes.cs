using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;
using Event = GameCreator.Runtime.VisualScripting.Event;

namespace SmartSignals
{
    // ============================================================================================
    // WRITE
    // ============================================================================================

    [Serializable]
    public abstract class TInstructionSignalWrite : Instruction
    {
        [SerializeField] protected Signal m_Signal;

        [Tooltip("Also raise the classic GC2 signal, so 'On Receive Signal' Triggers hear it")]
        [SerializeField] protected bool m_RaiseGC2Signal = true;
    }

    [Title("Set Signal Number")]
    [Description("Stores a number in a Smart Signal. Listeners hear it only when the value changes")]
    [Category("Signals/Set Signal Number")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Value", "The number to store")]
    [Keywords("Signal", "Number", "Value", "Set", "Write", "Broadcast", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Blue)]
    [Serializable]
    public class InstructionSignalSetNumber : TInstructionSignalWrite
    {
        [SerializeField] private PropertyGetDecimal m_Value = GetDecimalDecimal.Create(0);

        public override string Title => $"Set signal {this.m_Signal} to {this.m_Value}";

        protected override Task Run(Args args)
        {
            SignalHub.Set(this.m_Signal, this.m_Value.Get(args), args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    [Title("Change Signal Number")]
    [Description("Adds to, subtracts from, multiplies or divides a Smart Signal's stored number")]
    [Category("Signals/Change Signal Number")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Operation", "What to do with the stored value")]
    [Parameter("Value", "The other number")]
    [Keywords("Signal", "Number", "Add", "Subtract", "Increase", "Decrease", "Change", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Blue)]
    [Serializable]
    public class InstructionSignalChangeNumber : TInstructionSignalWrite
    {
        public enum Operations { Add, Subtract, Multiply, Divide }

        [SerializeField] private Operations m_Operation = Operations.Add;
        [SerializeField] private PropertyGetDecimal m_Value = GetDecimalDecimal.Create(1);

        public override string Title => $"{this.m_Operation} {this.m_Value} on signal {this.m_Signal}";

        protected override Task Run(Args args)
        {
            double current = SignalValue.ToNumber(SignalHub.GetStored(this.m_Signal));
            double value = this.m_Value.Get(args);

            double result = this.m_Operation switch
            {
                Operations.Add => current + value,
                Operations.Subtract => current - value,
                Operations.Multiply => current * value,
                _ => Math.Abs(value) > double.Epsilon ? current / value : current
            };

            SignalHub.Set(this.m_Signal, result, args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    [Title("Set Signal Bool")]
    [Description("Stores true or false in a Smart Signal")]
    [Category("Signals/Set Signal Bool")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Value", "True or false")]
    [Keywords("Signal", "Bool", "Flag", "Toggle", "Set", "Write", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Green)]
    [Serializable]
    public class InstructionSignalSetBool : TInstructionSignalWrite
    {
        [SerializeField] private PropertyGetBool m_Value = GetBoolValue.Create(true);

        public override string Title => $"Set signal {this.m_Signal} to {this.m_Value}";

        protected override Task Run(Args args)
        {
            SignalHub.Set(this.m_Signal, this.m_Value.Get(args), args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    [Title("Set Signal Text")]
    [Description("Stores text in a Smart Signal")]
    [Category("Signals/Set Signal Text")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Value", "The text to store")]
    [Keywords("Signal", "Text", "String", "Set", "Write", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionSignalSetText : TInstructionSignalWrite
    {
        [SerializeField] private PropertyGetString m_Value = new PropertyGetString(string.Empty);

        public override string Title => $"Set signal {this.m_Signal} to {this.m_Value}";

        protected override Task Run(Args args)
        {
            SignalHub.Set(this.m_Signal, this.m_Value.Get(args), args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    [Title("Set Signal Object")]
    [Description("Stores a game object in a Smart Signal")]
    [Category("Signals/Set Signal Object")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Value", "The object to store")]
    [Keywords("Signal", "Object", "GameObject", "Target", "Set", "Write", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Purple)]
    [Serializable]
    public class InstructionSignalSetObject : TInstructionSignalWrite
    {
        [SerializeField] private PropertyGetGameObject m_Value = GetGameObjectSelf.Create();

        public override string Title => $"Set signal {this.m_Signal} to {this.m_Value}";

        protected override Task Run(Args args)
        {
            SignalHub.Set(this.m_Signal, this.m_Value.Get(args), args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    // ============================================================================================
    // CONTRIBUTE
    // ============================================================================================

    [Serializable]
    public abstract class TInstructionSignalContribute : TInstructionSignalWrite
    {
        [Tooltip("Who this contribution belongs to. Contributing again from the same object and key replaces it")]
        [SerializeField] protected PropertyGetGameObject m_Contributor = GetGameObjectSelf.Create();

        [Tooltip("Optional. A different key gives the same contributor a separate value, e.g. helmet and chest")]
        [SerializeField] protected PropertyGetString m_Key = new PropertyGetString(string.Empty);

        protected string KeyText(Args args) => this.m_Key.Get(args) ?? string.Empty;
    }

    [Title("Contribute Number To Signal")]
    [Description("Adds this object's number to a Smart Signal. Read the signal with Sum, Average, " +
                 "Min or Max to combine every contributor's number into one result")]
    [Category("Signals/Contribute Number To Signal")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Contributor", "Who the value belongs to. Usually Self")]
    [Parameter("Key", "Optional. Give one contributor several separate values, e.g. helmet and chest")]
    [Parameter("Value", "The number this contributor adds")]
    [Keywords("Signal", "Contribute", "Add", "Compound", "Combine", "Sum", "Total", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class InstructionSignalContributeNumber : TInstructionSignalContribute
    {
        [SerializeField] private PropertyGetDecimal m_Value = GetDecimalDecimal.Create(1);

        public override string Title => $"{this.m_Contributor} contributes {this.m_Value} to {this.m_Signal}";

        protected override Task Run(Args args)
        {
            SignalHub.Contribute(this.m_Signal, this.m_Contributor.Get(args), this.KeyText(args),
                this.m_Value.Get(args), args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    [Title("Contribute Bool To Signal")]
    [Description("Adds this object's true / false vote to a Smart Signal. Read it with All, Any or None")]
    [Category("Signals/Contribute Bool To Signal")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Contributor", "Who the vote belongs to. Usually Self")]
    [Parameter("Value", "This contributor's vote")]
    [Keywords("Signal", "Contribute", "Vote", "All", "Any", "Compound", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class InstructionSignalContributeBool : TInstructionSignalContribute
    {
        [SerializeField] private PropertyGetBool m_Value = GetBoolValue.Create(true);

        public override string Title => $"{this.m_Contributor} votes {this.m_Value} on {this.m_Signal}";

        protected override Task Run(Args args)
        {
            SignalHub.Contribute(this.m_Signal, this.m_Contributor.Get(args), this.KeyText(args),
                this.m_Value.Get(args), args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    [Title("Contribute Object To Signal")]
    [Description("Adds an object to a Smart Signal, e.g. every enemy that sees the player adds " +
                 "itself. Read it with First, Last or Nearest")]
    [Category("Signals/Contribute Object To Signal")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Contributor", "Who the value belongs to. Usually Self")]
    [Parameter("Value", "The object this contributor adds")]
    [Keywords("Signal", "Contribute", "Object", "Register", "Nearest", "Compound", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class InstructionSignalContributeObject : TInstructionSignalContribute
    {
        [SerializeField] private PropertyGetGameObject m_Value = GetGameObjectSelf.Create();

        public override string Title => $"{this.m_Contributor} adds {this.m_Value} to {this.m_Signal}";

        protected override Task Run(Args args)
        {
            SignalHub.Contribute(this.m_Signal, this.m_Contributor.Get(args), this.KeyText(args),
                this.m_Value.Get(args), args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    // ============================================================================================
    // EMIT (contribute as Self)
    // ============================================================================================

    [Serializable]
    public abstract class TInstructionSignalEmit : TInstructionSignalWrite
    {
        [Tooltip("Optional. Name this value so it can be read on its own, e.g. uno or dos. " +
                 "Emitting again with the same key replaces it")]
        [SerializeField] protected PropertyGetString m_Key = new PropertyGetString(string.Empty);

        protected string KeyText(Args args) => this.m_Key.Get(args) ?? string.Empty;
    }

    [Title("Emit Signal Number")]
    [Description("Sends a number on a Smart Signal from this object (Self). Many objects can emit on " +
                 "the same signal; read them combined (Sum, Max…) or one at a time by key")]
    [Category("Signals/Emit Signal Number")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Key", "Optional name for this value, e.g. uno. The same key replaces it")]
    [Parameter("Value", "The number to send")]
    [Keywords("Signal", "Emit", "Send", "Broadcast", "Number", "Contribute", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class InstructionSignalEmitNumber : TInstructionSignalEmit
    {
        [SerializeField] private PropertyGetDecimal m_Value = GetDecimalDecimal.Create(1);

        public override string Title => $"Emit {this.m_Value} on {this.m_Signal}" + KeySuffix(this.m_Key);

        protected override Task Run(Args args)
        {
            SignalHub.Contribute(this.m_Signal, args.Self, this.KeyText(args), this.m_Value.Get(args),
                args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }

        internal static string KeySuffix(PropertyGetString key) => $" as {key}";
    }

    [Title("Emit Signal Bool")]
    [Description("Sends a true / false vote on a Smart Signal from this object (Self)")]
    [Category("Signals/Emit Signal Bool")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Key", "Optional name for this value. The same key replaces it")]
    [Parameter("Value", "True or false")]
    [Keywords("Signal", "Emit", "Send", "Vote", "Bool", "Contribute", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class InstructionSignalEmitBool : TInstructionSignalEmit
    {
        [SerializeField] private PropertyGetBool m_Value = GetBoolValue.Create(true);

        public override string Title => $"Emit {this.m_Value} on {this.m_Signal}" +
                                        InstructionSignalEmitNumber.KeySuffix(this.m_Key);

        protected override Task Run(Args args)
        {
            SignalHub.Contribute(this.m_Signal, args.Self, this.KeyText(args), this.m_Value.Get(args),
                args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    [Title("Emit Signal Object")]
    [Description("Sends a game object on a Smart Signal from this object (Self)")]
    [Category("Signals/Emit Signal Object")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Key", "Optional name for this value. The same key replaces it")]
    [Parameter("Value", "The object to send (Self by default)")]
    [Keywords("Signal", "Emit", "Send", "Object", "Register", "Contribute", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class InstructionSignalEmitObject : TInstructionSignalEmit
    {
        [SerializeField] private PropertyGetGameObject m_Value = GetGameObjectSelf.Create();

        public override string Title => $"Emit {this.m_Value} on {this.m_Signal}" +
                                        InstructionSignalEmitNumber.KeySuffix(this.m_Key);

        protected override Task Run(Args args)
        {
            SignalHub.Contribute(this.m_Signal, args.Self, this.KeyText(args), this.m_Value.Get(args),
                args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    [Title("Stop Emitting Signal")]
    [Description("Takes back what this object (Self) emitted on a Smart Signal: one key, or everything")]
    [Category("Signals/Stop Emitting Signal")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Key", "Which value to take back (ignored with All Keys)")]
    [Parameter("All Keys", "Take back everything this object emitted on the signal")]
    [Keywords("Signal", "Stop", "Withdraw", "Remove", "Emit", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Red)]
    [Serializable]
    public class InstructionSignalStopEmitting : TInstructionSignalEmit
    {
        [SerializeField] private bool m_AllKeys = false;

        public override string Title => this.m_AllKeys
            ? $"Stop emitting on {this.m_Signal}"
            : $"Stop emitting {this.m_Key} on {this.m_Signal}";

        protected override Task Run(Args args)
        {
            SignalHub.Withdraw(this.m_Signal, args.Self, this.KeyText(args), this.m_AllKeys,
                args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    [Title("Withdraw From Signal")]
    [Description("Removes a contributor's value from a Smart Signal: the one with this key, or " +
                 "every value it contributed")]
    [Category("Signals/Withdraw From Signal")]
    [Parameter("Signal", "The signal's name")]
    [Parameter("Contributor", "Whose value to remove. Usually Self")]
    [Parameter("Key", "Which of its values to remove (ignored with All Keys)")]
    [Parameter("All Keys", "Remove every value this contributor gave the signal")]
    [Keywords("Signal", "Withdraw", "Remove", "Unregister", "Leave", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Red)]
    [Serializable]
    public class InstructionSignalWithdraw : TInstructionSignalContribute
    {
        [SerializeField] private bool m_AllKeys = true;

        public override string Title => $"{this.m_Contributor} leaves {this.m_Signal}";

        protected override Task Run(Args args)
        {
            SignalHub.Withdraw(this.m_Signal, this.m_Contributor.Get(args), this.KeyText(args),
                this.m_AllKeys, args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    [Title("Clear Signal")]
    [Description("Removes a Smart Signal's stored value and every contribution. Live Signal " +
                 "Contributor components keep answering")]
    [Category("Signals/Clear Signal")]
    [Parameter("Signal", "The signal's name")]
    [Keywords("Signal", "Clear", "Reset", "Empty", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Red)]
    [Serializable]
    public class InstructionSignalClear : TInstructionSignalWrite
    {
        public override string Title => $"Clear signal {this.m_Signal}";

        protected override Task Run(Args args)
        {
            SignalHub.Clear(this.m_Signal, args.Self, this.m_RaiseGC2Signal);
            return DefaultResult;
        }
    }

    // ============================================================================================
    // READ (getters usable in any GC2 field)
    // ============================================================================================

    [Title("Signal Number")]
    [Category("Signals/Signal Number")]
    [Description("Reads a Smart Signal as a number: its stored value, or every contributor " +
                 "combined with Sum, Average, Min, Max, Product, Count, First or Last")]
    [Keywords("Signal", "Number", "Value", "Sum", "Total", "Average", "Min", "Max", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Blue)]
    [Serializable]
    public class GetDecimalSignal : PropertyTypeGetDecimal
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private NumberModes m_Read = NumberModes.Stored;
        [Tooltip("When combining, also count the signal's own stored value")]
        [SerializeField] private bool m_IncludeStored = true;

        public override double Get(Args args) => SignalValue.Number(this.m_Signal, this.m_Read, this.m_IncludeStored);

        public override string String => this.m_Read == NumberModes.Stored
            ? $"Signal {this.m_Signal}"
            : $"{this.m_Read} of signal {this.m_Signal}";
    }

    [Title("Signal Bool")]
    [Category("Signals/Signal Bool")]
    [Description("Reads a Smart Signal as true / false: its stored value, or every contributor " +
                 "combined with All, Any or None")]
    [Keywords("Signal", "Bool", "Vote", "All", "Any", "None", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Green)]
    [Serializable]
    public class GetBoolSignal : PropertyTypeGetBool
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private BoolModes m_Read = BoolModes.Stored;
        [SerializeField] private bool m_IncludeStored = true;

        public override bool Get(Args args) => SignalValue.Bool(this.m_Signal, this.m_Read, this.m_IncludeStored);

        public override string String => this.m_Read == BoolModes.Stored
            ? $"Signal {this.m_Signal}"
            : $"{this.m_Read} of signal {this.m_Signal}";
    }

    [Title("Signal Text")]
    [Category("Signals/Signal Text")]
    [Description("Reads a Smart Signal as text: its stored value, or the First, Last or every " +
                 "contributor joined together")]
    [Keywords("Signal", "Text", "String", "Join", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Yellow)]
    [Serializable]
    public class GetStringSignal : PropertyTypeGetString
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private TextModes m_Read = TextModes.Stored;
        [SerializeField] private bool m_IncludeStored = true;
        [SerializeField] private string m_Separator = ", ";

        public override string Get(Args args) =>
            SignalValue.Text(this.m_Signal, this.m_Read, this.m_IncludeStored, this.m_Separator);

        public override string String => $"Signal {this.m_Signal}";
    }

    [Title("Signal Object")]
    [Category("Signals/Signal Object")]
    [Description("Reads a Smart Signal as a game object: its stored value, or the First, Last or " +
                 "Nearest object any contributor added")]
    [Keywords("Signal", "Object", "GameObject", "Nearest", "Target", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Purple)]
    [Serializable]
    public class GetGameObjectSignal : PropertyTypeGetGameObject
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private ObjectModes m_Read = ObjectModes.Stored;
        [SerializeField] private bool m_IncludeStored = true;

        public override GameObject Get(Args args) =>
            SignalValue.Object(this.m_Signal, this.m_Read, this.m_IncludeStored, args.Self);

        public override string String => this.m_Read == ObjectModes.Stored
            ? $"Signal {this.m_Signal}"
            : $"{this.m_Read} of signal {this.m_Signal}";
    }

    [Title("Signal Number By Key")]
    [Category("Signals/Signal Number By Key")]
    [Description("Reads the number emitted on a Smart Signal with this key (e.g. uno), whoever " +
                 "emitted it. Returns If Missing when nothing has that key")]
    [Keywords("Signal", "Key", "Named", "Single", "One", "Emit", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class GetDecimalSignalByKey : PropertyTypeGetDecimal
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private PropertyGetString m_Key = new PropertyGetString(string.Empty);
        [SerializeField] private double m_IfMissing = 0;

        public override double Get(Args args)
        {
            return SignalHub.TryGetByKey(this.m_Signal, this.m_Key.Get(args), out object value, out _)
                ? SignalValue.ToNumber(value)
                : this.m_IfMissing;
        }

        public override string String => $"{this.m_Signal}[{this.m_Key}]";
    }

    [Title("Signal Bool By Key")]
    [Category("Signals/Signal Bool By Key")]
    [Description("Reads the true / false value emitted on a Smart Signal with this key, whoever emitted it")]
    [Keywords("Signal", "Key", "Named", "Single", "One", "Emit", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class GetBoolSignalByKey : PropertyTypeGetBool
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private PropertyGetString m_Key = new PropertyGetString(string.Empty);
        [SerializeField] private bool m_IfMissing = false;

        public override bool Get(Args args)
        {
            return SignalHub.TryGetByKey(this.m_Signal, this.m_Key.Get(args), out object value, out _)
                ? SignalValue.ToBool(value)
                : this.m_IfMissing;
        }

        public override string String => $"{this.m_Signal}[{this.m_Key}]";
    }

    [Title("Signal Sender By Key")]
    [Category("Signals/Signal Sender By Key")]
    [Description("The object that emitted the value with this key on a Smart Signal")]
    [Keywords("Signal", "Key", "Sender", "Emitter", "Who", "Contributor", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class GetGameObjectSignalSenderByKey : PropertyTypeGetGameObject
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private PropertyGetString m_Key = new PropertyGetString(string.Empty);

        public override GameObject Get(Args args)
        {
            return SignalHub.TryGetByKey(this.m_Signal, this.m_Key.Get(args), out _, out GameObject owner)
                ? owner
                : null;
        }

        public override string String => $"Sender of {this.m_Signal}[{this.m_Key}]";
    }

    [Title("Signal Contribution Of")]
    [Category("Signals/Signal Contribution Of")]
    [Description("Reads the number one contributor (and key) gives a Smart Signal, instead of " +
                 "the combined result. Returns If Missing when it hasn't contributed")]
    [Keywords("Signal", "Contribution", "Contributor", "Single", "One", "Key", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class GetDecimalSignalContribution : PropertyTypeGetDecimal
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private PropertyGetGameObject m_Contributor = GetGameObjectSelf.Create();
        [SerializeField] private PropertyGetString m_Key = new PropertyGetString(string.Empty);
        [SerializeField] private double m_IfMissing = 0;

        public override double Get(Args args)
        {
            return SignalHub.TryGetContribution(this.m_Signal, this.m_Contributor.Get(args),
                this.m_Key.Get(args) ?? string.Empty, out object value)
                ? SignalValue.ToNumber(value)
                : this.m_IfMissing;
        }

        public override string String => $"{this.m_Contributor}'s {this.m_Signal}";
    }

    [Title("Signal Contribution Of")]
    [Category("Signals/Signal Contribution Of")]
    [Description("Reads the true / false vote one contributor (and key) gives a Smart Signal")]
    [Keywords("Signal", "Contribution", "Contributor", "Vote", "Single", "One", "Key", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Teal)]
    [Serializable]
    public class GetBoolSignalContribution : PropertyTypeGetBool
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private PropertyGetGameObject m_Contributor = GetGameObjectSelf.Create();
        [SerializeField] private PropertyGetString m_Key = new PropertyGetString(string.Empty);
        [SerializeField] private bool m_IfMissing = false;

        public override bool Get(Args args)
        {
            return SignalHub.TryGetContribution(this.m_Signal, this.m_Contributor.Get(args),
                this.m_Key.Get(args) ?? string.Empty, out object value)
                ? SignalValue.ToBool(value)
                : this.m_IfMissing;
        }

        public override string String => $"{this.m_Contributor}'s {this.m_Signal}";
    }

    // ============================================================================================
    // READ + WRITE (setters: GC2's own Set / Change instructions can write a signal)
    // ============================================================================================

    [Title("Signal")]
    [Category("Signals/Signal")]
    [Description("Writes a number into a Smart Signal, and reads its stored value for " +
                 "instructions that change a value (e.g. Change Number adds to it)")]
    [Image(typeof(IconSignal), ColorTheme.Type.Blue)]
    [Serializable]
    public class SetNumberSignal : PropertyTypeSetNumber
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private bool m_RaiseGC2Signal = true;

        public override void Set(double value, Args args) =>
            SignalHub.Set(this.m_Signal, value, args.Self, this.m_RaiseGC2Signal);

        public override double Get(Args args) => SignalValue.ToNumber(SignalHub.GetStored(this.m_Signal));

        public override string String => $"Signal {this.m_Signal}";
    }

    [Title("Signal")]
    [Category("Signals/Signal")]
    [Description("Writes true / false into a Smart Signal, and reads its stored value")]
    [Image(typeof(IconSignal), ColorTheme.Type.Green)]
    [Serializable]
    public class SetBoolSignal : PropertyTypeSetBool
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private bool m_RaiseGC2Signal = true;

        public override void Set(bool value, Args args) =>
            SignalHub.Set(this.m_Signal, value, args.Self, this.m_RaiseGC2Signal);

        public override bool Get(Args args) => SignalValue.ToBool(SignalHub.GetStored(this.m_Signal));

        public override string String => $"Signal {this.m_Signal}";
    }

    [Title("Signal")]
    [Category("Signals/Signal")]
    [Description("Writes text into a Smart Signal, and reads its stored value")]
    [Image(typeof(IconSignal), ColorTheme.Type.Yellow)]
    [Serializable]
    public class SetStringSignal : PropertyTypeSetString
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private bool m_RaiseGC2Signal = true;

        public override void Set(string value, Args args) =>
            SignalHub.Set(this.m_Signal, value, args.Self, this.m_RaiseGC2Signal);

        public override string Get(Args args) => SignalValue.ToText(SignalHub.GetStored(this.m_Signal));

        public override string String => $"Signal {this.m_Signal}";
    }

    [Title("Signal")]
    [Category("Signals/Signal")]
    [Description("Writes a game object into a Smart Signal, and reads its stored value")]
    [Image(typeof(IconSignal), ColorTheme.Type.Purple)]
    [Serializable]
    public class SetGameObjectSignal : PropertyTypeSetGameObject
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private bool m_RaiseGC2Signal = true;

        public override void Set(GameObject value, Args args) =>
            SignalHub.Set(this.m_Signal, value, args.Self, this.m_RaiseGC2Signal);

        public override GameObject Get(Args args) => SignalValue.ToGameObject(SignalHub.GetStored(this.m_Signal));

        public override string String => $"Signal {this.m_Signal}";
    }

    // ============================================================================================
    // LISTEN
    // ============================================================================================

    [Title("On Signal Change")]
    [Category("Signals/On Signal Change")]
    [Description("When a Smart Signal's value changes: its stored value, a contribution, or a live " +
                 "Signal Contributor's answer. Target = the object that changed it")]
    [Parameter("Signal", "The signal to watch")]
    [Parameter("Watch Live Contributors", "Also notice changes in Signal Contributor components, " +
                                          "which are checked every frame (or every Check Every seconds)")]
    [Keywords("Signal", "Change", "Changed", "Listen", "Watch", "Observe", "React", "Smart")]
    [Image(typeof(IconSignal), ColorTheme.Type.Yellow)]
    [Serializable]
    public class EventSignalChange : Event
    {
        [SerializeField] private Signal m_Signal;
        [SerializeField] private bool m_WatchLiveContributors = true;
        [SerializeField] private float m_CheckEvery = 0f;

        [NonSerialized] private PropertyName m_Name;
        [NonSerialized] private readonly List<object> m_Snapshot = new List<object>();
        [NonSerialized] private readonly List<object> m_Compare = new List<object>();
        [NonSerialized] private float m_NextCheck;
        [NonSerialized] private bool m_Listening;

        protected override void OnEnable(Trigger trigger)
        {
            base.OnEnable(trigger);

            this.m_Name = this.m_Signal.Value;
            SignalHub.Listen(this.m_Name, this.m_Signal.ToString(), this.OnChange);
            this.m_Listening = true;

            SignalValue.Snapshot(this.m_Name, this.m_Snapshot);
        }

        protected override void OnDisable(Trigger trigger)
        {
            base.OnDisable(trigger);

            if (this.m_Listening) SignalHub.StopListening(this.m_Name, this.OnChange);
            this.m_Listening = false;
        }

        protected override void OnUpdate(Trigger trigger)
        {
            base.OnUpdate(trigger);

            if (!this.m_WatchLiveContributors || !SignalHub.HasProviders(this.m_Name)) return;

            float now = UnityEngine.Time.unscaledTime;
            if (this.m_CheckEvery > 0f && now < this.m_NextCheck) return;
            this.m_NextCheck = now + this.m_CheckEvery;

            SignalValue.Snapshot(this.m_Name, this.m_Compare);
            if (!SignalValue.SnapshotsDiffer(this.m_Snapshot, this.m_Compare)) return;

            this.m_Snapshot.Clear();
            this.m_Snapshot.AddRange(this.m_Compare);
            this.Fire(trigger, null);
        }

        private void OnChange(SignalChange change)
        {
            SignalValue.Snapshot(this.m_Name, this.m_Snapshot);
            this.Fire(this.m_Trigger, change.Invoker);
        }

        private void Fire(Trigger trigger, GameObject invoker)
        {
            if (trigger == null) return;
            _ = trigger.Execute(invoker != null ? invoker : trigger.gameObject);
        }
    }
}
