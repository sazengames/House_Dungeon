using System;
using System.Collections.Generic;
using System.Globalization;
using GameCreator.Runtime.Common;
using UnityEngine;

namespace SmartSignals
{
    /// <summary>
    /// One value inside a signal, the object it belongs to and an optional key, so one object can
    /// hold several separate values in the same signal (e.g. key "helmet" and key "chest").
    /// </summary>
    public readonly struct SignalEntry
    {
        public readonly GameObject Owner;
        public readonly string Key;
        public readonly object Value;

        public SignalEntry(GameObject owner, object value) : this(owner, string.Empty, value) { }

        public SignalEntry(GameObject owner, string key, object value)
        {
            this.Owner = owner;
            this.Key = key ?? string.Empty;
            this.Value = value;
        }

        public bool Matches(GameObject owner, string key)
        {
            return this.Owner == owner && string.Equals(this.Key, key ?? string.Empty, StringComparison.Ordinal);
        }
    }

    /// <summary>What happened when a signal changed.</summary>
    public readonly struct SignalChange
    {
        public readonly PropertyName Name;
        public readonly string Label;
        public readonly object Previous;
        public readonly object Current;
        public readonly GameObject Invoker;

        public SignalChange(PropertyName name, string label, object previous, object current, GameObject invoker)
        {
            this.Name = name;
            this.Label = label;
            this.Previous = previous;
            this.Current = current;
            this.Invoker = invoker;
        }
    }

    /// <summary>Anything that answers a signal with a live value when it is read.</summary>
    public interface ISignalProvider
    {
        GameObject Owner { get; }
        string Key { get; }
        object GetValue();
    }

    /// <summary>
    /// Smart Signals: named values that can be written, read, combined from many contributors and
    /// watched for changes. A signal has an optional stored value, values contributed by objects,
    /// and live providers that answer every time it is read.
    /// </summary>
    public static class SignalHub
    {
        public sealed class Channel
        {
            public readonly PropertyName Name;
            public string Label;

            public object Stored;
            public bool HasStored;

            public readonly List<SignalEntry> Contributions = new List<SignalEntry>();
            public readonly List<ISignalProvider> Providers = new List<ISignalProvider>();

            public event Action<SignalChange> Changed;
            public float LastChangeTime = -1f;
            public GameObject LastInvoker;
            public int Version;

            public Channel(PropertyName name, string label)
            {
                this.Name = name;
                this.Label = label;
            }

            internal void Raise(SignalChange change)
            {
                this.Version += 1;
                this.LastChangeTime = Time.unscaledTime;
                this.LastInvoker = change.Invoker;
                this.Changed?.Invoke(change);
            }
        }

        private static readonly Dictionary<PropertyName, Channel> CHANNELS = new Dictionary<PropertyName, Channel>();

        /// <summary>Raised for every change of every signal (used by the Smart Signals window).</summary>
        public static event Action<SignalChange> EventAnyChange;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnEnterPlayMode()
        {
            CHANNELS.Clear();
            EventAnyChange = null;
        }

        // CHANNELS: ------------------------------------------------------------------------------

        private static Channel Find(PropertyName name, string label, bool create)
        {
            if (CHANNELS.TryGetValue(name, out Channel channel))
            {
                if (string.IsNullOrEmpty(channel.Label) && !string.IsNullOrEmpty(label)) channel.Label = label;
                return channel;
            }

            if (!create) return null;

            channel = new Channel(name, label);
            CHANNELS.Add(name, channel);
            return channel;
        }

        public static IEnumerable<Channel> AllChannels => CHANNELS.Values;

        // STORED VALUE: --------------------------------------------------------------------------

        /// <summary>Writes the signal's stored value. Listeners hear it only if the value changed.</summary>
        public static void Set(Signal signal, object value, GameObject invoker, bool raiseGC2Signal = true)
        {
            Set(signal.Value, signal.ToString(), value, invoker, raiseGC2Signal);
        }

        public static void Set(PropertyName name, string label, object value, GameObject invoker, bool raiseGC2Signal = true)
        {
            Channel channel = Find(name, label, true);
            object previous = channel.Stored;
            bool hadValue = channel.HasStored;

            if (hadValue && Same(previous, value)) return;

            channel.Stored = value;
            channel.HasStored = true;
            Notify(channel, previous, value, invoker, raiseGC2Signal);
        }

        public static object GetStored(Signal signal) => GetStored(signal.Value);

        public static object GetStored(PropertyName name)
        {
            return CHANNELS.TryGetValue(name, out Channel channel) && channel.HasStored ? channel.Stored : null;
        }

        public static bool HasStored(PropertyName name)
        {
            return CHANNELS.TryGetValue(name, out Channel channel) && channel.HasStored;
        }

        // CONTRIBUTIONS: -------------------------------------------------------------------------

        /// <summary>
        /// Adds or replaces a contribution to a signal. A contribution is identified by its owner
        /// and key: the same owner and key replaces it, a new key adds a separate value.
        /// </summary>
        public static void Contribute(Signal signal, GameObject owner, string key, object value,
            GameObject invoker, bool raiseGC2Signal = true)
        {
            Channel channel = Find(signal.Value, signal.ToString(), true);

            for (int i = 0; i < channel.Contributions.Count; ++i)
            {
                if (!channel.Contributions[i].Matches(owner, key)) continue;

                object previous = channel.Contributions[i].Value;
                if (Same(previous, value)) return;

                channel.Contributions[i] = new SignalEntry(owner, key, value);
                Notify(channel, previous, value, invoker, raiseGC2Signal);
                return;
            }

            channel.Contributions.Add(new SignalEntry(owner, key, value));
            Notify(channel, null, value, invoker, raiseGC2Signal);
        }

        public static void Contribute(Signal signal, GameObject owner, object value, GameObject invoker,
            bool raiseGC2Signal = true)
        {
            Contribute(signal, owner, string.Empty, value, invoker, raiseGC2Signal);
        }

        /// <summary>
        /// Removes an owner's contribution with this key, or every contribution of that owner when
        /// allKeys is true.
        /// </summary>
        public static void Withdraw(Signal signal, GameObject owner, string key, bool allKeys,
            GameObject invoker, bool raiseGC2Signal = true)
        {
            if (!CHANNELS.TryGetValue(signal.Value, out Channel channel)) return;

            for (int i = channel.Contributions.Count - 1; i >= 0; --i)
            {
                SignalEntry entry = channel.Contributions[i];
                bool match = allKeys ? entry.Owner == owner : entry.Matches(owner, key);
                if (!match) continue;

                channel.Contributions.RemoveAt(i);
                Notify(channel, entry.Value, null, invoker, raiseGC2Signal);
            }
        }

        public static void Withdraw(Signal signal, GameObject owner, GameObject invoker, bool raiseGC2Signal = true)
        {
            Withdraw(signal, owner, string.Empty, true, invoker, raiseGC2Signal);
        }

        /// <summary>
        /// The value of the first contribution (or live answer) with this key, whoever made it.
        /// </summary>
        public static bool TryGetByKey(Signal signal, string key, out object value, out GameObject owner)
        {
            value = null;
            owner = null;
            if (!CHANNELS.TryGetValue(signal.Value, out Channel channel)) return false;

            key = key ?? string.Empty;
            foreach (SignalEntry entry in channel.Contributions)
            {
                if (!string.Equals(entry.Key, key, StringComparison.Ordinal)) continue;
                value = entry.Value;
                owner = entry.Owner;
                return true;
            }

            foreach (ISignalProvider provider in channel.Providers)
            {
                if (!string.Equals(provider.Key ?? string.Empty, key, StringComparison.Ordinal)) continue;

                try { value = provider.GetValue(); }
                catch { return false; }
                owner = provider.Owner;
                return true;
            }

            return false;
        }

        /// <summary>
        /// The value one owner (and key) gives a signal: a contribution, or a live provider's answer.
        /// </summary>
        public static bool TryGetContribution(Signal signal, GameObject owner, string key, out object value)
        {
            value = null;
            if (!CHANNELS.TryGetValue(signal.Value, out Channel channel)) return false;

            foreach (SignalEntry entry in channel.Contributions)
            {
                if (!entry.Matches(owner, key)) continue;
                value = entry.Value;
                return true;
            }

            foreach (ISignalProvider provider in channel.Providers)
            {
                if (provider.Owner != owner || !string.Equals(provider.Key ?? string.Empty, key ?? string.Empty)) continue;

                try { value = provider.GetValue(); }
                catch { return false; }
                return true;
            }

            return false;
        }

        /// <summary>Removes the stored value and every contribution (live providers stay).</summary>
        public static void Clear(Signal signal, GameObject invoker, bool raiseGC2Signal = true)
        {
            if (!CHANNELS.TryGetValue(signal.Value, out Channel channel)) return;
            if (!channel.HasStored && channel.Contributions.Count == 0) return;

            object previous = channel.Stored;
            channel.Stored = null;
            channel.HasStored = false;
            channel.Contributions.Clear();
            Notify(channel, previous, null, invoker, raiseGC2Signal);
        }

        // LIVE PROVIDERS: ------------------------------------------------------------------------

        public static void AddProvider(PropertyName name, string label, ISignalProvider provider)
        {
            Channel channel = Find(name, label, true);
            if (channel.Providers.Contains(provider)) return;

            channel.Providers.Add(provider);
            Notify(channel, null, null, provider.Owner, false);
        }

        public static void RemoveProvider(PropertyName name, ISignalProvider provider)
        {
            if (!CHANNELS.TryGetValue(name, out Channel channel)) return;
            if (!channel.Providers.Remove(provider)) return;

            Notify(channel, null, null, provider.Owner, false);
        }

        public static bool HasProviders(PropertyName name)
        {
            return CHANNELS.TryGetValue(name, out Channel channel) && channel.Providers.Count > 0;
        }

        // LISTENING: -----------------------------------------------------------------------------

        /// <summary>Calls the callback whenever this signal's value or contributions change.</summary>
        public static void Listen(PropertyName name, string label, Action<SignalChange> callback)
        {
            Find(name, label, true).Changed += callback;
        }

        public static void StopListening(PropertyName name, Action<SignalChange> callback)
        {
            if (CHANNELS.TryGetValue(name, out Channel channel)) channel.Changed -= callback;
        }

        // READING: -------------------------------------------------------------------------------

        /// <summary>
        /// Fills the list with every value of a signal: the stored value first (if asked and set),
        /// then contributions in the order they arrived, then live providers.
        /// </summary>
        public static void Collect(PropertyName name, bool includeStored, List<SignalEntry> results)
        {
            results.Clear();
            if (!CHANNELS.TryGetValue(name, out Channel channel)) return;

            if (includeStored && channel.HasStored) results.Add(new SignalEntry(null, channel.Stored));

            for (int i = channel.Contributions.Count - 1; i >= 0; --i)
            {
                // Contributors that were destroyed leave automatically.
                GameObject owner = channel.Contributions[i].Owner;
                if (owner == null && !ReferenceEquals(owner, null)) channel.Contributions.RemoveAt(i);
            }

            results.AddRange(channel.Contributions);

            foreach (ISignalProvider provider in channel.Providers)
            {
                object value;
                try { value = provider.GetValue(); }
                catch { continue; }

                results.Add(new SignalEntry(provider.Owner, provider.Key, value));
            }
        }

        // INTERNAL: ------------------------------------------------------------------------------

        private static void Notify(Channel channel, object previous, object current, GameObject invoker,
            bool raiseGC2Signal)
        {
            SignalChange change = new SignalChange(channel.Name, channel.Label, previous, current, invoker);
            channel.Raise(change);
            EventAnyChange?.Invoke(change);

            if (raiseGC2Signal) Signals.Emit(new SignalArgs(channel.Name, invoker));
        }

        public static bool Same(object a, object b)
        {
            bool objectA = a is UnityEngine.Object;
            bool objectB = b is UnityEngine.Object;

            if (objectA || objectB)
            {
                // A Unity object only equals another Unity object (or a destroyed one / null).
                if ((a != null && !objectA) || (b != null && !objectB)) return false;
                return (a as UnityEngine.Object) == (b as UnityEngine.Object);
            }

            return Equals(a, b);
        }
    }

    // CONVERSIONS & COMBINING: -------------------------------------------------------------------

    public enum NumberModes
    {
        [Tooltip("The signal's own stored value")] Stored,
        [Tooltip("All values added together")] Sum,
        [Tooltip("The mean of all values")] Average,
        [Tooltip("The smallest value")] Min,
        [Tooltip("The largest value")] Max,
        [Tooltip("All values multiplied together")] Product,
        [Tooltip("How many values there are")] Count,
        [Tooltip("The oldest value")] First,
        [Tooltip("The newest value")] Last
    }

    public enum BoolModes
    {
        [Tooltip("The signal's own stored value")] Stored,
        [Tooltip("True if every value is true (and there is at least one)")] All,
        [Tooltip("True if any value is true")] Any,
        [Tooltip("True if no value is true")] None
    }

    public enum TextModes
    {
        [Tooltip("The signal's own stored value")] Stored,
        [Tooltip("The oldest value")] First,
        [Tooltip("The newest value")] Last,
        [Tooltip("Every value, joined with the separator")] Join
    }

    public enum ObjectModes
    {
        [Tooltip("The signal's own stored value")] Stored,
        [Tooltip("The oldest value")] First,
        [Tooltip("The newest value")] Last,
        [Tooltip("The value closest to Self")] Nearest
    }

    public static class SignalValue
    {
        private static readonly List<SignalEntry> BUFFER = new List<SignalEntry>();

        public static double ToNumber(object value)
        {
            switch (value)
            {
                case null: return 0;
                case double d: return d;
                case float f: return f;
                case int i: return i;
                case long l: return l;
                case bool b: return b ? 1 : 0;
                case string s:
                    return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double r) ? r : 0;
                default: return 0;
            }
        }

        public static bool ToBool(object value)
        {
            switch (value)
            {
                case null: return false;
                case bool b: return b;
                case double d: return Math.Abs(d) > double.Epsilon;
                case float f: return Math.Abs(f) > float.Epsilon;
                case int i: return i != 0;
                case string s: return bool.TryParse(s, out bool r) ? r : !string.IsNullOrEmpty(s);
                case UnityEngine.Object o: return o != null;
                default: return true;
            }
        }

        public static string ToText(object value)
        {
            switch (value)
            {
                case null: return string.Empty;
                case string s: return s;
                case double d: return d.ToString("0.###", CultureInfo.InvariantCulture);
                case float f: return f.ToString("0.###", CultureInfo.InvariantCulture);
                case UnityEngine.Object o: return o != null ? o.name : string.Empty;
                default: return value.ToString();
            }
        }

        public static GameObject ToGameObject(object value)
        {
            switch (value)
            {
                case GameObject g: return g;
                case Component c: return c != null ? c.gameObject : null;
                default: return null;
            }
        }

        // COMBINE: -------------------------------------------------------------------------------

        public static double Number(Signal signal, NumberModes mode, bool includeStored)
        {
            if (mode == NumberModes.Stored) return ToNumber(SignalHub.GetStored(signal));

            SignalHub.Collect(signal.Value, includeStored, BUFFER);
            if (mode == NumberModes.Count) return BUFFER.Count;
            if (BUFFER.Count == 0) return 0;

            switch (mode)
            {
                case NumberModes.First: return ToNumber(BUFFER[0].Value);
                case NumberModes.Last: return ToNumber(BUFFER[BUFFER.Count - 1].Value);
            }

            double result = mode == NumberModes.Product ? 1 : 0;
            double min = double.MaxValue;
            double max = double.MinValue;

            foreach (SignalEntry entry in BUFFER)
            {
                double value = ToNumber(entry.Value);
                if (mode == NumberModes.Product) result *= value;
                else result += value;
                min = Math.Min(min, value);
                max = Math.Max(max, value);
            }

            switch (mode)
            {
                case NumberModes.Average: return result / BUFFER.Count;
                case NumberModes.Min: return min;
                case NumberModes.Max: return max;
                default: return result;
            }
        }

        public static bool Bool(Signal signal, BoolModes mode, bool includeStored)
        {
            if (mode == BoolModes.Stored) return ToBool(SignalHub.GetStored(signal));

            SignalHub.Collect(signal.Value, includeStored, BUFFER);
            int trueCount = 0;
            foreach (SignalEntry entry in BUFFER) if (ToBool(entry.Value)) trueCount += 1;

            switch (mode)
            {
                case BoolModes.All: return BUFFER.Count > 0 && trueCount == BUFFER.Count;
                case BoolModes.Any: return trueCount > 0;
                default: return trueCount == 0;
            }
        }

        public static string Text(Signal signal, TextModes mode, bool includeStored, string separator)
        {
            if (mode == TextModes.Stored) return ToText(SignalHub.GetStored(signal));

            SignalHub.Collect(signal.Value, includeStored, BUFFER);
            if (BUFFER.Count == 0) return string.Empty;

            switch (mode)
            {
                case TextModes.First: return ToText(BUFFER[0].Value);
                case TextModes.Last: return ToText(BUFFER[BUFFER.Count - 1].Value);
            }

            string[] parts = new string[BUFFER.Count];
            for (int i = 0; i < BUFFER.Count; ++i) parts[i] = ToText(BUFFER[i].Value);
            return string.Join(separator ?? ", ", parts);
        }

        public static GameObject Object(Signal signal, ObjectModes mode, bool includeStored, GameObject self)
        {
            if (mode == ObjectModes.Stored) return ToGameObject(SignalHub.GetStored(signal));

            SignalHub.Collect(signal.Value, includeStored, BUFFER);
            if (BUFFER.Count == 0) return null;

            switch (mode)
            {
                case ObjectModes.First: return ToGameObject(BUFFER[0].Value);
                case ObjectModes.Last: return ToGameObject(BUFFER[BUFFER.Count - 1].Value);
            }

            GameObject nearest = null;
            float best = float.MaxValue;
            Vector3 origin = self != null ? self.transform.position : Vector3.zero;

            foreach (SignalEntry entry in BUFFER)
            {
                GameObject candidate = ToGameObject(entry.Value);
                if (candidate == null) continue;

                float distance = (candidate.transform.position - origin).sqrMagnitude;
                if (distance >= best) continue;

                best = distance;
                nearest = candidate;
            }

            return nearest;
        }

        /// <summary>A snapshot of every value, used to notice changes in live providers.</summary>
        public static void Snapshot(PropertyName name, List<object> into)
        {
            into.Clear();
            SignalHub.Collect(name, true, BUFFER);
            foreach (SignalEntry entry in BUFFER) into.Add(entry.Value);
        }

        public static bool SnapshotsDiffer(List<object> a, List<object> b)
        {
            if (a.Count != b.Count) return true;
            for (int i = 0; i < a.Count; ++i) if (!SignalHub.Same(a[i], b[i])) return true;
            return false;
        }
    }
}
