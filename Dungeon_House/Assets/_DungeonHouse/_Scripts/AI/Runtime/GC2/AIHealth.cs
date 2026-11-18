// DEMON INCURSION AI: health for the AI, read from a GC2 Stats attribute (Traits) and the GC2
// Character's death state. The behavior trees, state machines and perception use this instead
// of a separate Health component. It is added automatically to any character with Traits.
using System;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Shooter;
using GameCreator.Runtime.Stats;
using UnityEngine;

namespace DemonIncursion.AI
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Demon Incursion/AI/AI Health (GC2 Stats)")]
    public class AIHealth : MonoBehaviour
    {
        [Tooltip("The GC2 attribute that is this character's health. Empty = the ID below.")]
        [SerializeField] private GameCreator.Runtime.Stats.Attribute _attribute;
        [Tooltip("Attribute ID used when no attribute is set.")]
        [SerializeField] private string _attributeId = "hp";
        [Tooltip("Mark the GC2 Character as dead when the attribute reaches its minimum. " +
                 "Leave off if your own GC2 triggers already kill the character.")]
        [SerializeField] private bool _killAtZero = false;

        [NonSerialized] private Character _character;
        [NonSerialized] private Traits _traits;
        [NonSerialized] private RuntimeAttributeData _data;
        [NonSerialized] private bool _subscribed;

        // ---------- Events (same shape the AI used before) ----------

        public event Action<AIHealth> Changed;
        public event Action<DamageInfo, float> Damaged;
        public event Action<float> Healed;
        public event Action<DamageInfo> Died;
        public event Action Revived;

        // ---------- Properties ----------

        public Character Character => _character;
        public Traits Traits => _traits;

        public float Current => Data != null ? (float)Data.Value : 0f;
        public float Max => Data != null ? (float)Data.MaxValue : 0f;
        public float Min => Data != null ? (float)Data.MinValue : 0f;
        public float Normalized => Data != null && Max > Min ? Mathf.Clamp01((float)Data.Ratio) : 0f;

        public bool IsDead
        {
            get
            {
                if (_character != null)
                    return _character.IsDead;
                return Data != null && Data.Value <= Data.MinValue;
            }
        }

        public GameObject LastInstigator { get; private set; }

        private string AttributeId => _attribute != null ? _attribute.ID.String : _attributeId;

        private RuntimeAttributeData Data
        {
            get
            {
                if (_data != null || _traits == null)
                    return _data;

                try
                {
                    _data = _traits.RuntimeAttributes.Get(AttributeId);
                }
                catch (Exception)
                {
                    _data = null;
                }

                if (_data != null && isActiveAndEnabled && !_subscribed)
                {
                    _data.EventChange += OnAttributeChange;
                    _subscribed = true;
                }

                return _data;
            }
        }

        // ---------- Actions ----------

        /// <summary>Lowers the attribute. Returns the damage done.</summary>
        public float TakeDamage(float amount, GameObject instigator = null)
        {
            if (amount <= 0f || Data == null || IsDead)
                return 0f;

            float before = Current;
            if (instigator != null)
                LastInstigator = instigator;
            Data.Value -= amount;
            return before - Current;
        }

        public float TakeDamage(DamageInfo info) => TakeDamage(info.Amount, info.Instigator);

        /// <summary>Raises the attribute. Returns the amount healed.</summary>
        public float Heal(float amount)
        {
            if (amount <= 0f || Data == null || IsDead)
                return 0f;

            float before = Current;
            Data.Value += amount;
            return Current - before;
        }

        public void SetHealth(float value)
        {
            if (Data != null)
                Data.Value = value;
        }

        /// <summary>Drops the attribute to its minimum and marks the GC2 Character dead.</summary>
        public void Kill(GameObject instigator = null)
        {
            if (instigator != null)
                LastInstigator = instigator;
            if (Data != null)
                Data.Value = Data.MinValue;
            if (_character != null)
                _character.IsDead = true;
        }

        /// <summary>Brings the character back with a fraction of its max health.</summary>
        public void Revive(float healthFraction = 1f)
        {
            if (Data != null)
                Data.Value = Mathf.Lerp(Min, Max, Mathf.Clamp01(healthFraction));
            if (_character != null)
                _character.IsDead = false;
        }

        // ---------- Unity ----------

        private void Awake()
        {
            _character = GetComponentInParent<Character>();
            _traits = GetComponentInParent<Traits>();
        }

        private void OnEnable()
        {
            if (_character != null)
            {
                _character.EventDie += OnDie;
                _character.EventRevive += OnRevive;
            }

            if (_data != null && !_subscribed)
            {
                _data.EventChange += OnAttributeChange;
                _subscribed = true;
            }
            else
            {
                _ = Data;
            }
        }

        private void OnDisable()
        {
            if (_character != null)
            {
                _character.EventDie -= OnDie;
                _character.EventRevive -= OnRevive;
            }

            if (_data != null && _subscribed)
                _data.EventChange -= OnAttributeChange;
            _subscribed = false;
        }

        // ---------- Callbacks ----------

        private void OnAttributeChange(IdString attributeId, double change)
        {
            Changed?.Invoke(this);

            if (change < 0d)
            {
                float amount = (float)-change;
                DamageInfo info = new DamageInfo(amount, GuessInstigator());
                info.Point = ShotData.LastHitPosition;
                if (info.Instigator != null)
                    info.Direction = (transform.position - info.Instigator.transform.position).normalized;
                if (info.Instigator != null)
                    LastInstigator = info.Instigator;
                Damaged?.Invoke(info, amount);

                if (_killAtZero && _character != null && !_character.IsDead && Data != null && Data.Value <= Data.MinValue)
                    _character.IsDead = true;
            }
            else if (change > 0d)
            {
                Healed?.Invoke((float)change);
            }
        }

        /// <summary>The shooter of the last GC2 Shooter shot, if that shot hit this character.</summary>
        private GameObject GuessInstigator()
        {
            GameObject hit = ShotData.LastHitObject;
            if (hit == null)
                return LastInstigator;

            Transform root = _character != null ? _character.transform : transform;
            if (!hit.transform.IsChildOf(root))
                return LastInstigator;

            Character source = ShooterWeapon.LastShotData.Source;
            return source != null && source.transform != root ? source.gameObject : LastInstigator;
        }

        private void OnDie() => Died?.Invoke(new DamageInfo(0f, LastInstigator));

        private void OnRevive() => Revived?.Invoke();
    }

    public static class AIHealthExtensions
    {
        /// <summary>
        /// The AI Health of this object's character. If there is none yet but the character has GC2
        /// Traits, one is added (play mode only). Null when there are no Traits.
        /// </summary>
        public static AIHealth FindAIHealth(this Component component)
        {
            if (component == null)
                return null;

            AIHealth health = component.GetComponentInParent<AIHealth>();
            if (health != null || !Application.isPlaying)
                return health;

            Traits traits = component.GetComponentInParent<Traits>();
            if (traits == null)
                return null;

            Character character = component.GetComponentInParent<Character>();
            GameObject host = character != null ? character.gameObject : traits.gameObject;
            return host.AddComponent<AIHealth>();
        }

        public static AIHealth FindAIHealth(this GameObject gameObject) =>
            gameObject != null ? gameObject.transform.FindAIHealth() : null;
    }
}
