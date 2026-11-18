// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): UI, scenes, sound, animation, properties and Demon Incursion gameplay.
using System;
using System.Reflection;
using DemonIncursion.BehaviorTrees;
using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace DemonIncursion.StateMachines
{
    /// <summary>Reads / writes a named property or field on any component (used by the UI and property actions).</summary>
    internal static class MemberAccess
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public;

        public static bool TrySet(object target, string member, object value)
        {
            if (target == null || string.IsNullOrEmpty(member))
                return false;

            Type type = target.GetType();
            PropertyInfo property = type.GetProperty(member, Flags);
            if (property != null && property.CanWrite)
            {
                property.SetValue(target, Convert(value, property.PropertyType));
                return true;
            }

            FieldInfo field = type.GetField(member, Flags);
            if (field != null)
            {
                field.SetValue(target, Convert(value, field.FieldType));
                return true;
            }

            return false;
        }

        public static bool TryGet(object target, string member, out object value)
        {
            value = null;
            if (target == null || string.IsNullOrEmpty(member))
                return false;

            Type type = target.GetType();
            PropertyInfo property = type.GetProperty(member, Flags);
            if (property != null && property.CanRead)
            {
                value = property.GetValue(target);
                return true;
            }

            FieldInfo field = type.GetField(member, Flags);
            if (field != null)
            {
                value = field.GetValue(target);
                return true;
            }

            return false;
        }

        private static object Convert(object value, Type to)
        {
            if (value == null || to.IsInstanceOfType(value))
                return value;
            if (to == typeof(string))
                return value.ToString();
            try { return System.Convert.ChangeType(value, to); }
            catch { return value; }
        }
    }

    // ======================================================================
    // UI
    // ======================================================================

    [Serializable]
    [ActionCategory("UI")]
    [ActionDescription("Sets the text of a UI text (TextMeshPro or legacy Text), e.g. a score, a timer or a door code. Use {0} in Format to insert the number.")]
    public class SetUIText : FsmAction
    {
        [Tooltip("The text component (TextMeshPro - Text, or Text).")]
        public Component textComponent;
        public SharedString text = "";
        [Tooltip("Optional, e.g. \"Ammo: {0}\" or \"{0:0.0} s\". Empty = just Text.")]
        public string format = "";
        public SharedFloat number = 0f;

        public override string GetSummary() => string.IsNullOrEmpty(format) ? text.ToString() : $"\"{format}\"";
        public override bool CanExecute() => textComponent != null;

        public override void Execute()
        {
            string value;
            if (string.IsNullOrEmpty(format))
                value = text.Value;
            else
            {
                try { value = string.Format(format, number.Value, text.Value); }
                catch (FormatException) { value = format; }
            }

            if (!MemberAccess.TrySet(textComponent, "text", value))
                Debug.LogWarning($"[State Machine] Set UI Text: '{textComponent.GetType().Name}' has no text.", gameObject);
        }
    }

    [Serializable]
    [ActionCategory("UI")]
    [ActionDescription("Fades a Canvas Group (a whole panel, a HUD, a 'Press E' prompt) to an alpha over time.")]
    public class FadeCanvasGroup : FsmAction
    {
        public CanvasGroup group;
        public SharedFloat toAlpha = 1f;
        public SharedFloat time = 0.3f;
        [Tooltip("Turn clicks on when visible and off when hidden.")]
        public bool setInteractable = true;
        [FsmEvent] public string finishEvent = "";

        [NonSerialized] private float _from;
        [NonSerialized] private float _start;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;
        public override string GetSummary() => group != null ? $"{group.name} → {toAlpha} in {time} s" : "(no group)";
        public override bool CanExecute() => group != null;

        public override void OnStart()
        {
            _from = group.alpha;
            _start = Time.unscaledTime;
        }

        public override void Execute()
        {
            float t = time.Value <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - _start) / time.Value);
            Progress = t;
            group.alpha = Mathf.Lerp(_from, toAlpha.Value, t);
            if (t < 1f)
                return;

            if (setInteractable)
                group.interactable = group.blocksRaycasts = toAlpha.Value > 0.01f;
            SendEvent(finishEvent);
            Finish();
        }
    }

    [Serializable]
    [ActionCategory("UI")]
    [ActionDescription("Sends an event when a UI Button is clicked (while this state is active).")]
    public class UIButtonEvent : FsmAction
    {
        [Tooltip("The Button component.")]
        public Component button;
        [FsmEvent] public string clickedEvent = "";

        [NonSerialized] private UnityEvent _onClick;

        public override UpdateMode DefaultMode => UpdateMode.EveryFrame;
        public override UpdateModes SupportedModes => UpdateModes.EveryFrame;
        public override string GetSummary() => button != null ? $"{button.name} → {clickedEvent}" : "(no button)";
        public override bool CanExecute() => button != null;

        public override void OnStart()
        {
            _onClick = MemberAccess.TryGet(button, "onClick", out object e) ? e as UnityEvent : null;
            if (_onClick != null)
                _onClick.AddListener(OnClicked);
            else
                Debug.LogWarning($"[State Machine] UI Button Event: '{button.name}' has no onClick.", gameObject);
        }

        public override void OnStop()
        {
            if (_onClick != null)
                _onClick.RemoveListener(OnClicked);
            _onClick = null;
        }

        private void OnClicked() => SendEvent(clickedEvent);
    }

    [Serializable]
    [ActionCategory("UI")]
    [ActionDescription("Sets a named property on any component (e.g. Image 'fillAmount', Slider 'value', Light 'intensity'). Every Frame keeps it updated.")]
    public class SetProperty : FsmAction
    {
        public enum Kind { Float, Int, Bool, String, Vector3, Color }

        public Component component;
        [Tooltip("Property or field name, exactly as in code (e.g. fillAmount, intensity, enabled).")]
        public string property = "";
        public Kind kind = Kind.Float;
        public SharedFloat floatValue = 0f;
        public SharedInt intValue = 0;
        public SharedBool boolValue = true;
        public SharedString stringValue = "";
        public SharedVector3 vectorValue = new SharedVector3();
        public Color colorValue = Color.white;

        [NonSerialized] private bool _warned;

        public override string GetSummary() => component != null ? $"{component.GetType().Name}.{property}" : "(no component)";
        public override bool CanExecute() => component != null && !string.IsNullOrEmpty(property);

        public override void Execute()
        {
            object value;
            switch (kind)
            {
                case Kind.Int: value = intValue.Value; break;
                case Kind.Bool: value = boolValue.Value; break;
                case Kind.String: value = stringValue.Value; break;
                case Kind.Vector3: value = vectorValue.Value; break;
                case Kind.Color: value = colorValue; break;
                default: value = floatValue.Value; break;
            }

            if (!MemberAccess.TrySet(component, property, value) && !_warned)
            {
                _warned = true;
                Debug.LogWarning($"[State Machine] Set Property: '{component.GetType().Name}' has no writable '{property}'.", gameObject);
            }
        }
    }

    [Serializable]
    [ActionCategory("UI")]
    [ActionDescription("Reads a named number property from any component (e.g. Slider 'value') into a variable.")]
    public class GetFloatProperty : FsmAction
    {
        public Component component;
        public string property = "";
        public SharedFloat storeValue = new SharedFloat();

        public override string GetSummary() => component != null ? $"{component.GetType().Name}.{property}" : "(no component)";
        public override bool CanExecute() => component != null && !string.IsNullOrEmpty(property);

        public override void Execute()
        {
            if (MemberAccess.TryGet(component, property, out object value) && value != null)
            {
                try { storeValue.Value = System.Convert.ToSingle(value); }
                catch { /* not a number */ }
            }
        }
    }

    // ======================================================================
    // Scenes
    // ======================================================================

    [Serializable]
    [ActionCategory("Scene")]
    [ActionDescription("Loads a level by name (it must be in Build Profiles' scene list). Empty name = reload this level.")]
    public class LoadScene : FsmAction
    {
        public SharedString sceneName = "";
        public LoadSceneMode mode = LoadSceneMode.Single;

        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override string GetSummary() => string.IsNullOrEmpty(sceneName.Value) && !sceneName.IsShared ? "reload this level" : $"{sceneName} ({mode})";

        public override void Execute()
        {
            string target = string.IsNullOrEmpty(sceneName.Value) ? SceneManager.GetActiveScene().name : sceneName.Value;
            SceneManager.LoadScene(target, mode);
        }
    }

    [Serializable]
    [ActionCategory("Scene")]
    [ActionDescription("Unloads a level that was loaded additively.")]
    public class UnloadScene : FsmAction
    {
        public SharedString sceneName = "";

        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override string GetSummary() => sceneName.ToString();

        public override void Execute()
        {
            if (!string.IsNullOrEmpty(sceneName.Value) && SceneManager.GetSceneByName(sceneName.Value).isLoaded)
                SceneManager.UnloadSceneAsync(sceneName.Value);
        }
    }

    // ======================================================================
    // Audio
    // ======================================================================

    [Serializable]
    [ActionCategory("Audio")]
    [ActionDescription("Stops an Audio Source (optionally fading it out first).")]
    public class StopSound : FsmAction
    {
        public AudioSource source;
        public SharedFloat fadeTime = 0f;

        [NonSerialized] private float _from;
        [NonSerialized] private float _start;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;
        public override bool CanExecute() => source != null;

        public override void OnStart()
        {
            _from = source.volume;
            _start = Time.time;
            if (fadeTime.Value <= 0f)
            {
                source.Stop();
                Finish();
            }
        }

        public override void Execute()
        {
            float t = Mathf.Clamp01((Time.time - _start) / fadeTime.Value);
            source.volume = Mathf.Lerp(_from, 0f, t);
            if (t < 1f)
                return;
            source.Stop();
            source.volume = _from;
            Finish();
        }
    }

    [Serializable]
    [ActionCategory("Audio")]
    [ActionDescription("Changes an Audio Source's volume over time (music swells, alarms fading).")]
    public class SetVolume : FsmAction
    {
        public AudioSource source;
        [Range(0f, 1f)] public float volume = 1f;
        public SharedFloat time = 0f;

        [NonSerialized] private float _from;
        [NonSerialized] private float _start;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;
        public override string GetSummary() => $"{volume:0.##} in {time} s";
        public override bool CanExecute() => source != null;

        public override void OnStart()
        {
            _from = source.volume;
            _start = Time.time;
        }

        public override void Execute()
        {
            float t = time.Value <= 0f ? 1f : Mathf.Clamp01((Time.time - _start) / time.Value);
            Progress = t;
            source.volume = Mathf.Lerp(_from, volume, t);
            if (t >= 1f)
                Finish();
        }
    }

    // ======================================================================
    // Animation
    // ======================================================================

    [Serializable]
    [ActionCategory("Animation")]
    [ActionDescription("Plays an Animator state by name (with an optional cross-fade). Wait For End finishes when it has played once.")]
    public class PlayAnimatorState : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public string stateName = "";
        public int layer = 0;
        [Tooltip("Seconds of blending. 0 = jump straight to it.")]
        public float crossFade = 0.1f;
        public bool waitForEnd = false;
        [FsmEvent] public string finishEvent = "";

        [NonSerialized] private Animator _animator;
        [NonSerialized] private int _hash;
        [NonSerialized] private bool _entered;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;
        public override string GetSummary() => stateName;
        public override bool CanExecute() => !string.IsNullOrEmpty(stateName);

        public override void OnStart()
        {
            _animator = OwnerOr(target).GetComponentInChildren<Animator>();
            _hash = Animator.StringToHash(stateName);
            _entered = false;
            if (_animator == null)
            {
                Finish();
                return;
            }

            if (crossFade > 0f)
                _animator.CrossFadeInFixedTime(_hash, crossFade, layer);
            else
                _animator.Play(_hash, layer, 0f);

            if (!waitForEnd)
            {
                SendEvent(finishEvent);
                Finish();
            }
        }

        public override void Execute()
        {
            if (_animator == null || layer >= _animator.layerCount)
            {
                Finish();
                return;
            }

            AnimatorStateInfo info = _animator.GetCurrentAnimatorStateInfo(layer);
            if (info.shortNameHash == _hash || info.fullPathHash == _hash)
            {
                _entered = true;
                Progress = Mathf.Clamp01(info.normalizedTime);
                if (info.normalizedTime >= 1f && !_animator.IsInTransition(layer))
                {
                    SendEvent(finishEvent);
                    Finish();
                }
            }
            else if (_entered && !_animator.IsInTransition(layer))
            {
                // Something else took over: count it as done
                SendEvent(finishEvent);
                Finish();
            }
        }
    }

    // ======================================================================
    // Demon Incursion gameplay
    // ======================================================================

    [Serializable]
    [ActionCategory("AI")]
    [ActionDescription("Listens to a Health (a crate, a boss, a player) and sends events when it's damaged, healed or killed.")]
    public class HealthEvents : FsmAction
    {
        [Tooltip("Object with the Health. Empty = this object.")]
        public SharedGameObject target = new SharedGameObject();
        [FsmEvent] public string damagedEvent = "";
        [FsmEvent] public string healedEvent = "";
        [FsmEvent] public string diedEvent = "";
        [FsmEvent] public string revivedEvent = "";
        public SharedFloat storeAmount = new SharedFloat();
        public SharedGameObject storeInstigator = new SharedGameObject();
        public SharedFloat storeHealth = new SharedFloat();

        [NonSerialized] private AIHealth _health;

        public override UpdateMode DefaultMode => UpdateMode.EveryFrame;
        public override UpdateModes SupportedModes => UpdateModes.EveryFrame;

        public override void OnStart()
        {
            _health = OwnerOr(target).FindAIHealth();
            if (_health == null)
            {
                Debug.LogWarning("[State Machine] Health Events: no Health found.", gameObject);
                return;
            }

            _health.Damaged += OnDamaged;
            _health.Healed += OnHealed;
            _health.Died += OnDied;
            _health.Revived += OnRevived;
            storeHealth.Value = _health.Current;
        }

        public override void OnStop()
        {
            if (_health == null)
                return;
            _health.Damaged -= OnDamaged;
            _health.Healed -= OnHealed;
            _health.Died -= OnDied;
            _health.Revived -= OnRevived;
            _health = null;
        }

        private void OnDamaged(DamageInfo info, float amount)
        {
            storeAmount.Value = amount;
            storeInstigator.Value = info.Instigator;
            storeHealth.Value = _health.Current;
            SendEvent(new FsmEventData(damagedEvent, gameObject) { Number = amount, Object = info.Instigator, Position = info.Point });
        }

        private void OnHealed(float amount)
        {
            storeAmount.Value = amount;
            storeHealth.Value = _health.Current;
            SendEvent(new FsmEventData(healedEvent, gameObject) { Number = amount });
        }

        private void OnDied(DamageInfo info)
        {
            storeInstigator.Value = info.Instigator;
            storeHealth.Value = 0f;
            SendEvent(new FsmEventData(diedEvent, gameObject) { Object = info.Instigator, Position = info.Point });
        }

        private void OnRevived()
        {
            storeHealth.Value = _health.Current;
            SendEvent(revivedEvent);
        }
    }

    [Serializable]
    [ActionCategory("AI")]
    [ActionDescription("Moves a GC2 character (or any object) to a spawn point, through the GC2 driver. Great for checkpoints and teleporters.")]
    public class TeleportCharacter : FsmAction
    {
        [Tooltip("Who to move. Empty = the object stored by the last event (e.g. who stepped on the pad), else this object.")]
        public SharedGameObject character = new SharedGameObject();
        public SharedGameObject destination = new SharedGameObject();
        public bool matchRotation = true;

        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override string GetSummary() => $"{(character.IsShared || character.Value != null ? character.ToString() : "who triggered")} → {destination}";
        public override bool CanExecute() => destination.Value != null || destination.IsShared;

        public override void Execute()
        {
            if (destination.Value == null)
                return;

            GameObject who = character.Value != null ? character.Value : Fsm.LastEvent.Object != null ? Fsm.LastEvent.Object : gameObject;
            Transform to = destination.Value.transform;

            Character gc2 = who.GetComponentInParent<Character>();
            if (gc2 != null)
            {
                gc2.Driver.SetPosition(to.position, true);
                if (matchRotation)
                    gc2.Driver.SetRotation(Quaternion.Euler(0f, to.eulerAngles.y, 0f));
            }
            else
            {
                who.transform.position = to.position;
                if (matchRotation)
                    who.transform.rotation = to.rotation;
            }
        }
    }

    [Serializable]
    [ActionCategory("AI")]
    [ActionDescription("Puts rounds into the magazine of a character's equipped GC2 Shooter weapon (or fills it). Empty character = who triggered the last event.")]
    public class GiveAmmo : FsmAction
    {
        public SharedGameObject character = new SharedGameObject();
        [Tooltip("0 = fill everything.")]
        public SharedInt amount = 0;

        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override string GetSummary() => amount.IsShared || amount.Value > 0 ? $"+{amount}" : "fill up";

        public override void Execute()
        {
            GameObject who = character.Value != null ? character.Value : Fsm.LastEvent.Object != null ? Fsm.LastEvent.Object : gameObject;
            var gc2 = who.GetComponentInParent<Character>();
            AIWeapons weapons = gc2 != null ? AIWeapons.Of(gc2) : null;
            AIWeapon current = weapons != null ? weapons.CurrentWeapon : null;
            if (current == null)
                return;

            if (amount.Value > 0)
                current.AddAmmo(amount.Value);
            else
                current.RefillAll();
        }
    }

    [Serializable]
    [ActionCategory("AI")]
    [ActionDescription("Finds a player character (by Player ID, or the first player) and stores it.")]
    public class FindPlayer : FsmAction
    {
        [Tooltip("Empty = the first player.")]
        public SharedString playerId = "";
        public SharedGameObject storePlayer = new SharedGameObject();
        [FsmEvent] public string notFoundEvent = "";

        public override string GetSummary() => string.IsNullOrEmpty(playerId.Value) && !playerId.IsShared ? "first player" : playerId.ToString();

        public override void Execute()
        {
            Character player = AICharacters.FindPlayer(playerId.Value ?? "");
            storePlayer.Value = player != null ? player.gameObject : null;
            if (player == null)
                SendEvent(notFoundEvent);
        }
    }
}
