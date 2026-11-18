// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): objects, tweens, triggers, sound, animation and Demon Incursion gameplay actions.
using System;
using DemonIncursion.AI;
using DemonIncursion.BehaviorTrees;
using GameCreator.Runtime.Characters;
using UnityEngine;

namespace DemonIncursion.StateMachines
{
    // ======================================================================
    // GameObject
    // ======================================================================

    [Serializable]
    [ActionCategory("GameObject")]
    [ActionDescription("Turns an object on or off. Optionally puts it back when the state exits.")]
    public class ActivateGameObject : FsmAction
    {
        [Tooltip("Empty = this object.")]
        public SharedGameObject target = new SharedGameObject();
        public SharedBool activate = true;
        public bool resetOnExit = false;

        [NonSerialized] private bool _wasActive;
        [NonSerialized] private GameObject _changed;

        public override string GetSummary() => $"{(activate.IsShared ? activate.ToString() : activate.Value ? "On" : "Off")}: {(target.IsShared || target.Value != null ? target.ToString() : "self")}";
        public override UpdateModes SupportedModes => UpdateModes.Once;

        public override void Execute()
        {
            _changed = OwnerOr(target);
            _wasActive = _changed.activeSelf;
            _changed.SetActive(activate.Value);
        }

        public override void OnStateExit()
        {
            if (resetOnExit && _changed != null)
                _changed.SetActive(_wasActive);
        }
    }

    [Serializable]
    [ActionCategory("GameObject")]
    [ActionDescription("Enables or disables a component (a light, a collider, a script...). Optionally puts it back when the state exits.")]
    public class EnableComponent : FsmAction
    {
        [Tooltip("Drag the component here (Behaviour, Collider or Renderer).")]
        public UnityEngine.Object component;
        public SharedBool enable = true;
        public bool resetOnExit = false;

        [NonSerialized] private bool _was;

        public override string GetSummary() => component != null ? $"{(enable.Value ? "Enable" : "Disable")} {component.name} ({component.GetType().Name})" : "(no component)";
        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override bool CanExecute() => component is Behaviour || component is Collider || component is Renderer;

        public override void Execute()
        {
            _was = Get();
            Set(enable.Value);
        }

        public override void OnStateExit()
        {
            if (resetOnExit)
                Set(_was);
        }

        private bool Get() => component is Behaviour b ? b.enabled : component is Collider c ? c.enabled : component is Renderer r && r.enabled;

        private void Set(bool on)
        {
            if (component is Behaviour b) b.enabled = on;
            else if (component is Collider c) c.enabled = on;
            else if (component is Renderer r) r.enabled = on;
        }
    }

    [Serializable]
    [ActionCategory("GameObject")]
    [ActionDescription("Creates a copy of a prefab at a spawn point (or this object), optionally storing it.")]
    public class CreateObject : FsmAction
    {
        public GameObject prefab;
        [Tooltip("Where to create it. Empty = this object.")]
        public SharedGameObject spawnPoint = new SharedGameObject();
        public SharedVector3 offset = new SharedVector3();
        public SharedGameObject storeObject = new SharedGameObject();

        public override string GetSummary() => prefab != null ? prefab.name : "(no prefab)";
        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override bool CanExecute() => prefab != null;

        public override void Execute()
        {
            Transform at = OwnerOr(spawnPoint).transform;
            storeObject.Value = UnityEngine.Object.Instantiate(prefab, at.TransformPoint(offset.Value), at.rotation);
        }
    }

    [Serializable]
    [ActionCategory("GameObject")]
    [ActionDescription("Destroys an object, optionally after a delay.")]
    public class DestroyObject : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedFloat delay = 0f;

        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override void Execute() => UnityEngine.Object.Destroy(OwnerOr(target), Mathf.Max(0f, delay.Value));
    }

    // ======================================================================
    // Tweens (doors, platforms, lids...)
    // ======================================================================

    public enum Ease { Linear, EaseIn, EaseOut, EaseInOut, Smooth, Bounce, Back }

    public static class EaseUtility
    {
        public static float Apply(Ease ease, float t)
        {
            t = Mathf.Clamp01(t);
            switch (ease)
            {
                case Ease.EaseIn: return t * t;
                case Ease.EaseOut: return 1f - (1f - t) * (1f - t);
                case Ease.EaseInOut: return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) / 2f;
                case Ease.Smooth: return t * t * (3f - 2f * t);
                case Ease.Back:
                {
                    const float c1 = 1.70158f;
                    const float c3 = c1 + 1f;
                    return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                }
                case Ease.Bounce:
                {
                    const float n1 = 7.5625f;
                    const float d1 = 2.75f;
                    if (t < 1f / d1) return n1 * t * t;
                    if (t < 2f / d1) return n1 * (t -= 1.5f / d1) * t + 0.75f;
                    if (t < 2.5f / d1) return n1 * (t -= 2.25f / d1) * t + 0.9375f;
                    return n1 * (t -= 2.625f / d1) * t + 0.984375f;
                }
                default: return t;
            }
        }
    }

    /// <summary>Base for tweens: runs over Time with an Ease, then finishes (and sends Finish Event).</summary>
    [Serializable]
    public abstract class TweenAction : FsmAction
    {
        [Tooltip("Object to animate. Empty = this object.")]
        public SharedGameObject target = new SharedGameObject();
        public SharedFloat time = 1f;
        public Ease ease = Ease.EaseInOut;
        [Tooltip("Event to send when done. Empty = just finish.")]
        [FsmEvent] public string finishEvent = "";

        [NonSerialized] protected Transform Target;
        [NonSerialized] private float _start;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;

        public override void OnStart()
        {
            Target = OwnerOr(target).transform;
            _start = Time.time;
            Begin();
        }

        public override void Execute()
        {
            float duration = Mathf.Max(0.0001f, time.Value);
            float t = Mathf.Clamp01((Time.time - _start) / duration);
            Progress = t;
            Apply(EaseUtility.Apply(ease, t));

            if (t >= 1f)
            {
                SendEvent(finishEvent);
                Finish();
            }
        }

        protected abstract void Begin();

        /// <summary>Set the value for eased progress <paramref name="k"/> (0..1, may overshoot with Back/Bounce).</summary>
        protected abstract void Apply(float k);
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Moves an object to a point (or another object) over time. Relative: moves by an offset instead. Great for doors and platforms.")]
    public class MoveTo : TweenAction
    {
        [Tooltip("Destination object (leave empty to use Position).")]
        public SharedTransform toObject = new SharedTransform();
        public SharedVector3 position = new SharedVector3();
        [Tooltip("Position is an offset from where the object starts (in its parent's space).")]
        public bool relative = true;

        [NonSerialized] private Vector3 _from;
        [NonSerialized] private Vector3 _to;

        public override string GetSummary() => (toObject.IsShared || toObject.Value != null ? $"to {toObject}" : relative ? $"by {position}" : $"to {position}") + $" in {time} s";

        protected override void Begin()
        {
            _from = Target.localPosition;
            if (toObject.Value != null)
                _to = Target.parent != null ? Target.parent.InverseTransformPoint(toObject.Value.position) : toObject.Value.position;
            else
                _to = relative ? _from + position.Value : position.Value;
        }

        protected override void Apply(float k) => Target.localPosition = Vector3.LerpUnclamped(_from, _to, k);
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Rotates an object to an angle (or by an angle, if Relative) over time. Great for swinging doors and levers.")]
    public class RotateTo : TweenAction
    {
        [Tooltip("Degrees (local).")]
        public SharedVector3 angles = new Vector3(0f, 90f, 0f);
        public bool relative = true;

        [NonSerialized] private Quaternion _from;
        [NonSerialized] private Quaternion _to;

        public override string GetSummary() => (relative ? $"by {angles}" : $"to {angles}") + $" in {time} s";

        protected override void Begin()
        {
            _from = Target.localRotation;
            _to = relative ? _from * Quaternion.Euler(angles.Value) : Quaternion.Euler(angles.Value);
        }

        protected override void Apply(float k) => Target.localRotation = Quaternion.SlerpUnclamped(_from, _to, k);
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Scales an object to a size (or multiplies its size, if Relative) over time.")]
    public class ScaleTo : TweenAction
    {
        public SharedVector3 scale = Vector3.one;
        [Tooltip("Multiply the current scale instead of setting it.")]
        public bool relative = false;

        [NonSerialized] private Vector3 _from;
        [NonSerialized] private Vector3 _to;

        public override string GetSummary() => $"{(relative ? "×" : "to")} {scale} in {time} s";

        protected override void Begin()
        {
            _from = Target.localScale;
            _to = relative ? Vector3.Scale(_from, scale.Value) : scale.Value;
        }

        protected override void Apply(float k) => Target.localScale = Vector3.LerpUnclamped(_from, _to, k);
    }

    // ======================================================================
    // Physics
    // ======================================================================

    public enum ColliderFilter
    {
        [Tooltip("Anything.")] Any,
        [Tooltip("Player characters only.")] Players,
        [Tooltip("AI characters only.")] AI,
        [Tooltip("Any GC2 characters.")] Characters,
        [Tooltip("Objects with the Tag.")] Tag
    }

    public static class ColliderFilterUtility
    {
        public static bool Passes(GameObject other, ColliderFilter filter, string tag)
        {
            if (other == null)
                return false;

            Character character = other.GetComponentInParent<Character>();
            switch (filter)
            {
                case ColliderFilter.Players: return character != null && character.IsPlayer;
                case ColliderFilter.AI: return character != null && !character.IsPlayer;
                case ColliderFilter.Characters: return character != null;
                case ColliderFilter.Tag: return !string.IsNullOrEmpty(tag) && other.CompareTag(tag);
                default: return true;
            }
        }

        /// <summary>The object to report: the character root if it's a character, else the collider's object.</summary>
        public static GameObject Root(Collider collider)
        {
            Character character = collider.GetComponentInParent<Character>();
            return character != null ? character.gameObject : collider.gameObject;
        }
    }

    [Serializable]
    [ActionCategory("Physics")]
    [ActionDescription("Listens for things entering / leaving this object's trigger collider and sends events. " +
                       "With Count Occupants, Enter fires only for the first one in and Exit only when the last one leaves (doors!).")]
    public class TriggerEvent : FsmAction
    {
        public ColliderFilter filter = ColliderFilter.Players;
        public string tag = "";
        [FsmEvent] public string enterEvent = "";
        [FsmEvent] public string exitEvent = "";
        public bool countOccupants = true;
        public SharedGameObject storeObject = new SharedGameObject();
        public SharedInt storeCount = new SharedInt();

        [NonSerialized] private readonly System.Collections.Generic.HashSet<GameObject> _inside = new System.Collections.Generic.HashSet<GameObject>();

        public override UpdateMode DefaultMode => UpdateMode.EveryFrame;
        public override UpdateModes SupportedModes => UpdateModes.EveryFrame;

        public override string GetSummary() => $"{filter}: in → {(string.IsNullOrEmpty(enterEvent) ? "-" : enterEvent)}, out → {(string.IsNullOrEmpty(exitEvent) ? "-" : exitEvent)}";

        public override void OnStart()
        {
            _inside.Clear();
            Fsm.TriggerEntered += OnEnter;
            Fsm.TriggerExited += OnExit;
        }

        public override void OnStop()
        {
            Fsm.TriggerEntered -= OnEnter;
            Fsm.TriggerExited -= OnExit;
        }

        public override void Execute()
        {
            // Things destroyed or disabled while inside don't send Exit: clean them up
            if (_inside.RemoveWhere(go => go == null || !go.activeInHierarchy) > 0)
            {
                storeCount.Value = _inside.Count;
                if (countOccupants && _inside.Count == 0)
                    SendEvent(exitEvent);
            }
        }

        private void OnEnter(Collider other)
        {
            GameObject root = ColliderFilterUtility.Root(other);
            if (!ColliderFilterUtility.Passes(root, filter, tag))
                return;

            bool first = _inside.Count == 0;
            if (!_inside.Add(root))
                return;

            storeObject.Value = root;
            storeCount.Value = _inside.Count;
            if (!countOccupants || first)
                SendEvent(new FsmEventData(enterEvent, gameObject) { Object = root, Position = root.transform.position });
        }

        private void OnExit(Collider other)
        {
            GameObject root = ColliderFilterUtility.Root(other);
            if (!_inside.Remove(root))
                return;

            storeCount.Value = _inside.Count;
            if (!countOccupants || _inside.Count == 0)
                SendEvent(new FsmEventData(exitEvent, gameObject) { Object = root, Position = root.transform.position });
        }
    }

    [Serializable]
    [ActionCategory("Physics")]
    [ActionDescription("Listens for collisions with this object and sends an event (e.g. something hit a button).")]
    public class CollisionEvent : FsmAction
    {
        public ColliderFilter filter = ColliderFilter.Any;
        public string tag = "";
        [FsmEvent] public string hitEvent = "";
        public SharedGameObject storeObject = new SharedGameObject();

        public override UpdateMode DefaultMode => UpdateMode.EveryFrame;
        public override UpdateModes SupportedModes => UpdateModes.EveryFrame;
        public override string GetSummary() => $"{filter} → {hitEvent}";

        public override void OnStart() => Fsm.CollisionEntered += OnHit;
        public override void OnStop() => Fsm.CollisionEntered -= OnHit;

        private void OnHit(Collision collision)
        {
            GameObject root = ColliderFilterUtility.Root(collision.collider);
            if (!ColliderFilterUtility.Passes(root, filter, tag))
                return;

            storeObject.Value = root;
            SendEvent(new FsmEventData(hitEvent, gameObject) { Object = root, Position = collision.contactCount > 0 ? collision.GetContact(0).point : root.transform.position });
        }
    }

    [Serializable]
    [ActionCategory("Physics")]
    [ActionDescription("Checks if anything (filtered) is within a radius of this object and sends Found / Not Found. Every Frame keeps checking.")]
    public class OverlapCheck : FsmAction
    {
        public SharedFloat radius = 3f;
        public ColliderFilter filter = ColliderFilter.Players;
        public string tag = "";
        [FsmEvent] public string foundEvent = "";
        [FsmEvent] public string notFoundEvent = "";
        public SharedGameObject storeObject = new SharedGameObject();

        [NonSerialized] private readonly Collider[] _hits = new Collider[32];

        public override string GetSummary() => $"{filter} within {radius} m";

        public override void Execute()
        {
            int count = Physics.OverlapSphereNonAlloc(transform.position, radius.Value, _hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                GameObject root = ColliderFilterUtility.Root(_hits[i]);
                if (root == gameObject || !ColliderFilterUtility.Passes(root, filter, tag))
                    continue;

                storeObject.Value = root;
                SendEvent(foundEvent);
                return;
            }

            SendEvent(notFoundEvent);
        }
    }

    // ======================================================================
    // Sound & animation
    // ======================================================================

    [Serializable]
    [ActionCategory("Audio")]
    [ActionDescription("Plays a sound (on an Audio Source, or at this object's position). Wait For End finishes when it's done playing.")]
    public class PlaySound : FsmAction
    {
        public AudioClip clip;
        [Tooltip("Optional. Empty = play at this object's position.")]
        public AudioSource source;
        [Range(0f, 1f)] public float volume = 1f;
        public bool waitForEnd = false;
        public bool loop = false;
        [Tooltip("Stop the sound when the state exits (Audio Source only).")]
        public bool stopOnExit = false;

        [NonSerialized] private float _end;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;
        public override string GetSummary() => clip != null ? clip.name : "(no clip)";
        public override bool CanExecute() => clip != null;

        public override void OnStart()
        {
            if (source != null)
            {
                source.clip = clip;
                source.loop = loop;
                source.volume = volume;
                source.Play();
            }
            else
            {
                AudioSource.PlayClipAtPoint(clip, transform.position, volume);
            }

            _end = Time.time + clip.length;
            if (!waitForEnd || loop)
                Finish();
        }

        public override void Execute()
        {
            if (Time.time >= _end)
                Finish();
        }

        public override void OnStateExit()
        {
            if (stopOnExit && source != null && source.clip == clip)
                source.Stop();
        }
    }

    [Serializable]
    [ActionCategory("Animation")]
    [ActionDescription("Sets an Animator parameter: trigger, bool, float or int.")]
    public class SetAnimatorParameter : FsmAction
    {
        public enum Kind { Trigger, Bool, Float, Int }

        [Tooltip("Object with the Animator. Empty = this object (or a child).")]
        public SharedGameObject target = new SharedGameObject();
        public string parameter = "";
        public Kind kind = Kind.Trigger;
        public SharedBool boolValue = true;
        public SharedFloat floatValue = 0f;
        public SharedInt intValue = 0;

        [NonSerialized] private Animator _animator;

        public override string GetSummary() => $"{parameter} ({kind})";
        public override bool CanExecute() => !string.IsNullOrEmpty(parameter);

        public override void OnStart() => _animator = OwnerOr(target).GetComponentInChildren<Animator>();

        public override void Execute()
        {
            if (_animator == null)
                return;

            switch (kind)
            {
                case Kind.Trigger: _animator.SetTrigger(parameter); break;
                case Kind.Bool: _animator.SetBool(parameter, boolValue.Value); break;
                case Kind.Float: _animator.SetFloat(parameter, floatValue.Value); break;
                case Kind.Int: _animator.SetInteger(parameter, intValue.Value); break;
            }
        }
    }

    // ======================================================================
    // Demon Incursion gameplay
    // ======================================================================

    [Serializable]
    [ActionCategory("AI")]
    [ActionDescription("Damages, heals or kills the Health on an object (a player, an AI, a crate...).")]
    public class ChangeHealth : FsmAction
    {
        public enum Change { Damage, Heal, Kill, Revive }

        public SharedGameObject target = new SharedGameObject();
        public Change change = Change.Damage;
        public SharedFloat amount = 10f;

        public override string GetSummary() => change == Change.Kill || change == Change.Revive ? $"{change}" : $"{change} {amount}";
        public override UpdateModes SupportedModes => UpdateModes.Once | UpdateModes.EveryFrame;

        public override void Execute()
        {
            AIHealth health = OwnerOr(target).FindAIHealth();
            if (health == null)
                return;

            switch (change)
            {
                case Change.Damage: health.TakeDamage(Mode == UpdateMode.Once ? amount.Value : amount.Value * Time.deltaTime, gameObject); break;
                case Change.Heal: health.Heal(Mode == UpdateMode.Once ? amount.Value : amount.Value * Time.deltaTime); break;
                case Change.Kill: health.Kill(gameObject); break;
                case Change.Revive: health.Revive(); break;
            }
        }
    }

    [Serializable]
    [ActionCategory("AI")]
    [ActionDescription("Sends Alive Event or Dead Event depending on an object's Health.")]
    public class HealthTest : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        [FsmEvent] public string aliveEvent = "";
        [FsmEvent] public string deadEvent = "";
        public SharedFloat storeHealth = new SharedFloat();

        public override void Execute()
        {
            AIHealth health = OwnerOr(target).FindAIHealth();
            if (health == null)
                return;

            storeHealth.Value = health.Current;
            SendEvent(health.IsDead ? deadEvent : aliveEvent);
        }
    }

    [Serializable]
    [ActionCategory("AI")]
    [ActionDescription("Sends an event to behavior trees: one AI's tree, or every tree (and every state machine).")]
    public class SendBehaviorEvent : FsmAction
    {
        [FsmEvent] public string eventName = "";
        [Tooltip("AI to tell. Empty = every behavior tree (global).")]
        public SharedGameObject toAI = new SharedGameObject();
        public SharedFloat number = 0f;
        [Tooltip("Object to send with the event (e.g. who pulled the alarm). Empty = this object.")]
        public SharedGameObject dataObject = new SharedGameObject();
        public SharedString text = "";

        public override string GetSummary() => $"{eventName} → {(toAI.IsShared || toAI.Value != null ? toAI.ToString() : "all trees")}";
        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override bool CanExecute() => !string.IsNullOrEmpty(eventName);

        public override void Execute()
        {
            var data = new AIEvent(eventName, gameObject)
            {
                Number = number.Value,
                Text = text.Value,
                Object = dataObject.Value != null ? dataObject.Value : gameObject
            };

            if (toAI.Value != null)
                AIEvents.Send(toAI.Value, data, ReceiverKind.BehaviorTrees);
            else
                BehaviorTreeRunner.SendGlobalEvent(data);
        }
    }

    [Serializable]
    [ActionCategory("AI")]
    [ActionDescription("Makes a noise AI can hear (they come to investigate), e.g. an alarm or a breaking window.")]
    public class MakeNoise : FsmAction
    {
        public SharedFloat radius = 25f;
        [Tooltip("Where. Empty = this object.")]
        public SharedGameObject at = new SharedGameObject();

        public override string GetSummary() => $"{radius} m";

        public override void Execute() => AINoise.Emit(OwnerOr(at).transform.position, radius.Value, gameObject);
    }

    [Serializable]
    [ActionCategory("AI")]
    [ActionDescription("Sends Found / Not Found depending on whether a player is within a distance of this object. Can store the player.")]
    public class PlayerNearby : FsmAction
    {
        public SharedFloat distance = 5f;
        [FsmEvent] public string foundEvent = "";
        [FsmEvent] public string notFoundEvent = "";
        public SharedGameObject storePlayer = new SharedGameObject();

        public override string GetSummary() => $"within {distance} m";

        public override void Execute()
        {
            float limit = distance.Value * distance.Value;
            foreach (Character character in AICharacters.All)
            {
                if (character == null || !character.IsPlayer || !AICache.IsAlive(character))
                    continue;
                if ((character.transform.position - transform.position).sqrMagnitude > limit)
                    continue;

                storePlayer.Value = character.gameObject;
                SendEvent(foundEvent);
                return;
            }

            SendEvent(notFoundEvent);
        }
    }
}
