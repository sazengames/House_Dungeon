// DEMON INCURSION: named, timed "ability effects" (Suppressed, Blinded, Burning, Hooked,
// Corrupted, Robbed...) that Demon abilities put on what they hit. They do nothing by
// themselves: Game Creator reacts to them with the "On Demon Ability Effect" Trigger event and
// the "Has Demon Ability Effect" condition, so you build what Blinded does to the player
// (fog of war, vignette, a stat debuff) visually in GC2.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;
using Event = GameCreator.Runtime.VisualScripting.Event;

namespace EmeraldGC2
{
    public static class DemonEffects
    {
        public enum Phase { Start, Refresh, End }

        private struct Entry
        {
            public float Until;
            public GameObject Source;
        }

        private static readonly Dictionary<GameObject, Dictionary<string, Entry>> ACTIVE =
            new Dictionary<GameObject, Dictionary<string, Entry>>();

        /// <summary>(target, effect, source AI, phase, seconds)</summary>
        public static event Action<GameObject, string, GameObject, Phase, float> EventEffect;

        private static DemonEffectsTicker s_Ticker;

        /// <summary>
        /// Puts an effect on the target (its Character / AI root) for some seconds. Applying it
        /// again while active refreshes the time.
        /// </summary>
        public static void Apply(GameObject target, string effect, float seconds, GameObject source)
        {
            if (target == null || string.IsNullOrEmpty(effect)) return;

            Transform root = EmeraldBridge.TargetRoot(target);
            GameObject key = root != null ? root.gameObject : target;

            if (!ACTIVE.TryGetValue(key, out Dictionary<string, Entry> effects))
            {
                effects = new Dictionary<string, Entry>();
                ACTIVE[key] = effects;
            }

            bool had = effects.TryGetValue(effect, out Entry old) && old.Until > Time.time;
            float until = Time.time + Mathf.Max(0.05f, seconds);
            if (had) until = Mathf.Max(until, old.Until);

            effects[effect] = new Entry { Until = until, Source = source };
            EnsureTicker();

            EventEffect?.Invoke(key, effect, source, had ? Phase.Refresh : Phase.Start, seconds);
        }

        public static bool Has(GameObject target, string effect)
        {
            return Remaining(target, effect) > 0f;
        }

        public static float Remaining(GameObject target, string effect)
        {
            if (target == null) return 0f;

            Transform root = EmeraldBridge.TargetRoot(target);
            GameObject key = root != null ? root.gameObject : target;

            if (!ACTIVE.TryGetValue(key, out Dictionary<string, Entry> effects)) return 0f;
            if (!effects.TryGetValue(effect, out Entry entry)) return 0f;
            return Mathf.Max(0f, entry.Until - Time.time);
        }

        public static void Remove(GameObject target, string effect)
        {
            if (target == null) return;

            Transform root = EmeraldBridge.TargetRoot(target);
            GameObject key = root != null ? root.gameObject : target;

            if (!ACTIVE.TryGetValue(key, out Dictionary<string, Entry> effects)) return;
            if (!effects.TryGetValue(effect, out Entry entry)) return;

            effects.Remove(effect);
            EventEffect?.Invoke(key, effect, entry.Source, Phase.End, 0f);
        }

        // EXPIRY: --------------------------------------------------------------------------------

        private static readonly List<GameObject> EMPTY = new List<GameObject>();
        private static readonly List<string> ENDED = new List<string>();
        private static readonly List<(GameObject target, string effect, GameObject source)> FIRE =
            new List<(GameObject, string, GameObject)>();

        internal static void Tick()
        {
            float now = Time.time;
            EMPTY.Clear();
            FIRE.Clear();

            foreach (KeyValuePair<GameObject, Dictionary<string, Entry>> pair in ACTIVE)
            {
                if (pair.Key == null)
                {
                    EMPTY.Add(pair.Key);
                    continue;
                }

                ENDED.Clear();
                foreach (KeyValuePair<string, Entry> effect in pair.Value)
                {
                    if (effect.Value.Until <= now) ENDED.Add(effect.Key);
                }

                foreach (string name in ENDED)
                {
                    FIRE.Add((pair.Key, name, pair.Value[name].Source));
                    pair.Value.Remove(name);
                }

                if (pair.Value.Count == 0) EMPTY.Add(pair.Key);
            }

            foreach (GameObject key in EMPTY) ACTIVE.Remove(key);

            // raised after the loop: a Trigger may apply a new effect straight away
            foreach ((GameObject target, string effect, GameObject source) ended in FIRE)
            {
                EventEffect?.Invoke(ended.target, ended.effect, ended.source, Phase.End, 0f);
            }
        }

        private static void EnsureTicker()
        {
            if (s_Ticker != null) return;
            GameObject go = new GameObject("Demon Effects");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            s_Ticker = go.AddComponent<DemonEffectsTicker>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ACTIVE.Clear();
            EventEffect = null;
            s_Ticker = null;
        }
    }

    [AddComponentMenu("")]
    public class DemonEffectsTicker : MonoBehaviour
    {
        private void Update() => DemonEffects.Tick();
    }

    // GAME CREATOR NODES: ------------------------------------------------------------------------

    [Title("On Demon Ability Effect")]
    [Description("When a Demon ability puts an effect (e.g. Blinded, Suppressed, Burning) on " +
                 "something, or when it wears off. Self = the affected character/AI, Target = the AI that caused it")]
    [Category("Emerald AI/On Demon Ability Effect")]

    [Parameter("Effect", "The effect name, as typed in the ability. Empty = any effect")]
    [Parameter("Affected", "Only fire for this object (e.g. the Player). Empty = anyone")]
    [Parameter("When", "Start: applied. Refresh: applied again while active. End: wore off")]

    [Keywords("Blind", "Suppress", "Burn", "Hook", "Stun", "Debuff", "Status", "Emerald", "Demon")]
    [Image(typeof(IconSkull), ColorTheme.Type.Purple)]
    [Serializable]
    public class EventDemonAbilityEffect : Event
    {
        public enum Whens { Start, StartOrRefresh, End }

        [SerializeField] private string m_Effect = "Blinded";
        [SerializeField] private PropertyGetGameObject m_Affected = GetGameObjectPlayer.Create();
        [SerializeField] private Whens m_When = Whens.StartOrRefresh;

        protected override void OnEnable(Trigger trigger)
        {
            base.OnEnable(trigger);
            DemonEffects.EventEffect -= this.OnEffect;
            DemonEffects.EventEffect += this.OnEffect;
        }

        protected override void OnDisable(Trigger trigger)
        {
            base.OnDisable(trigger);
            DemonEffects.EventEffect -= this.OnEffect;
        }

        private void OnEffect(GameObject target, string effect, GameObject source, DemonEffects.Phase phase, float seconds)
        {
            if (this.m_Trigger == null) return;
            if (!string.IsNullOrEmpty(this.m_Effect) && !string.Equals(effect, this.m_Effect, StringComparison.OrdinalIgnoreCase)) return;

            switch (this.m_When)
            {
                case Whens.Start when phase != DemonEffects.Phase.Start: return;
                case Whens.StartOrRefresh when phase == DemonEffects.Phase.End: return;
                case Whens.End when phase != DemonEffects.Phase.End: return;
            }

            GameObject affected = this.m_Affected.Get(this.m_Trigger.gameObject);
            if (affected != null)
            {
                Transform root = EmeraldBridge.TargetRoot(affected);
                if (root == null || root.gameObject != target) return;
            }

            _ = this.m_Trigger.Execute(new Args(target, source));
        }
    }

    [Title("Has Demon Ability Effect")]
    [Description("True while a Demon ability effect (e.g. Blinded) is active on the object")]
    [Category("Emerald AI/Has Demon Ability Effect")]
    [Parameter("Object", "The character or AI")]
    [Parameter("Effect", "The effect name, as typed in the ability")]
    [Keywords("Blind", "Suppress", "Burn", "Debuff", "Status", "Emerald", "Demon")]
    [Image(typeof(IconSkull), ColorTheme.Type.Purple)]
    [Serializable]
    public class ConditionDemonHasEffect : Condition
    {
        [SerializeField] private PropertyGetGameObject m_Object = GetGameObjectPlayer.Create();
        [SerializeField] private string m_Effect = "Blinded";

        protected override string Summary => $"{this.m_Object} has {this.m_Effect}";

        protected override bool Run(Args args) => DemonEffects.Has(this.m_Object.Get(args), this.m_Effect);
    }

    [Title("Apply Demon Ability Effect")]
    [Description("Puts a named effect on a character or AI for some seconds, like a Demon ability would")]
    [Category("Emerald AI/Apply Demon Ability Effect")]
    [Parameter("Object", "Who gets the effect")]
    [Parameter("Effect", "Effect name, e.g. Blinded")]
    [Parameter("Seconds", "How long it lasts")]
    [Keywords("Blind", "Suppress", "Burn", "Debuff", "Status", "Emerald", "Demon")]
    [Image(typeof(IconSkull), ColorTheme.Type.Purple)]
    [Serializable]
    public class InstructionDemonApplyEffect : Instruction
    {
        [SerializeField] private PropertyGetGameObject m_Object = GetGameObjectPlayer.Create();
        [SerializeField] private string m_Effect = "Blinded";
        [SerializeField] private PropertyGetDecimal m_Seconds = GetDecimalDecimal.Create(3);

        public override string Title => $"{this.m_Effect} on {this.m_Object} for {this.m_Seconds}s";

        protected override Task Run(Args args)
        {
            DemonEffects.Apply(this.m_Object.Get(args), this.m_Effect, (float) this.m_Seconds.Get(args), args.Self);
            return DefaultResult;
        }
    }

    [Title("Demon Ability Effect Time Left")]
    [Category("Emerald AI/Demon Ability Effect Time Left")]
    [Description("Seconds left on a Demon ability effect, 0 if not active")]
    [Keywords("Blind", "Suppress", "Burn", "Time", "Emerald", "Demon")]
    [Image(typeof(IconSkull), ColorTheme.Type.Purple)]
    [Serializable]
    public class GetDecimalDemonEffectRemaining : PropertyTypeGetDecimal
    {
        [SerializeField] private PropertyGetGameObject m_Object = GetGameObjectPlayer.Create();
        [SerializeField] private string m_Effect = "Blinded";

        public override double Get(Args args) => DemonEffects.Remaining(this.m_Object.Get(args), this.m_Effect);

        public override string String => $"{this.m_Effect} time left";
    }
}
