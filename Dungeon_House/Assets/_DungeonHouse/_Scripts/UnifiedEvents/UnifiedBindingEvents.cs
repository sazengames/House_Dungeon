using System;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;
using Event = GameCreator.Runtime.VisualScripting.Event;

namespace UnifiedEvents
{
    /// <summary>
    /// Base for the Binding events: watches a value and fires when it changes, even if the value
    /// has no change event of its own. Works in Unified Events and regular GC2 Triggers.
    /// </summary>
    [Serializable]
    public abstract class TEventBinding<T> : Event
    {
        [Tooltip("Seconds between checks. 0 = check every frame")]
        [SerializeField] private float m_CheckEvery = 0f;

        [Tooltip("Also fire once when the Trigger starts watching, with the first value")]
        [SerializeField] private bool m_FireOnStart = false;

        [NonSerialized] private T m_Last;
        [NonSerialized] private bool m_HasValue;
        [NonSerialized] private float m_NextCheck;

        /// <summary>The value last seen. Valid after the first check.</summary>
        public T LastValue => this.m_Last;

        protected abstract T Read(Args args);
        protected abstract bool HasChanged(T previous, T current);

        protected override void OnEnable(Trigger trigger)
        {
            base.OnEnable(trigger);
            this.m_HasValue = false;
            this.m_NextCheck = 0f;
        }

        protected override void OnUpdate(Trigger trigger)
        {
            base.OnUpdate(trigger);

            float now = UnityEngine.Time.unscaledTime;
            if (this.m_CheckEvery > 0f && now < this.m_NextCheck) return;
            this.m_NextCheck = now + this.m_CheckEvery;

            T current;
            try
            {
                current = this.Read(new Args(trigger.gameObject));
            }
            catch
            {
                return;
            }

            if (!this.m_HasValue)
            {
                this.m_Last = current;
                this.m_HasValue = true;
                if (this.m_FireOnStart) this.Fire(trigger);
                return;
            }

            if (!this.HasChanged(this.m_Last, current)) return;

            this.m_Last = current;
            this.Fire(trigger);
        }

        private void Fire(Trigger trigger)
        {
            if (trigger == null) return;
            _ = trigger.Execute(trigger.gameObject);
        }

        protected static bool Different(UnityEngine.Object a, UnityEngine.Object b) => a != b;
    }

    // NUMBERS & TEXT: ----------------------------------------------------------------------------

    [Title("On Number Change")]
    [Category("Binding/On Number Change")]
    [Description("When a number changes by more than the tolerance")]
    [Keywords("Value", "Number", "Decimal", "Integer", "Watch", "Binding", "Change")]
    [Image(typeof(IconNumber), ColorTheme.Type.Blue)]
    [Serializable]
    public class EventBindingNumber : TEventBinding<double>
    {
        [SerializeField] private PropertyGetDecimal m_Value = new PropertyGetDecimal();
        [Tooltip("Changes smaller than this are ignored")]
        [SerializeField] private float m_Tolerance = 0.001f;

        protected override double Read(Args args) => this.m_Value.Get(args);
        protected override bool HasChanged(double a, double b) => Math.Abs(a - b) > this.m_Tolerance;
    }

    [Title("On Bool Change")]
    [Category("Binding/On Bool Change")]
    [Description("When a true / false value flips")]
    [Keywords("Value", "Bool", "Toggle", "True", "False", "Watch", "Binding", "Change")]
    [Image(typeof(IconToggleOn), ColorTheme.Type.Green)]
    [Serializable]
    public class EventBindingBool : TEventBinding<bool>
    {
        [SerializeField] private PropertyGetBool m_Value = new PropertyGetBool();

        protected override bool Read(Args args) => this.m_Value.Get(args);
        protected override bool HasChanged(bool a, bool b) => a != b;
    }

    [Title("On Text Change")]
    [Category("Binding/On Text Change")]
    [Description("When a text value changes")]
    [Keywords("Value", "String", "Text", "Name", "Watch", "Binding", "Change")]
    [Image(typeof(IconString), ColorTheme.Type.Yellow)]
    [Serializable]
    public class EventBindingText : TEventBinding<string>
    {
        [SerializeField] private PropertyGetString m_Value = new PropertyGetString();
        [SerializeField] private bool m_IgnoreCase = false;

        protected override string Read(Args args) => this.m_Value.Get(args) ?? string.Empty;

        protected override bool HasChanged(string a, string b) => !string.Equals(a, b,
            this.m_IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    [Title("On Color Change")]
    [Category("Binding/On Color Change")]
    [Description("When a color changes by more than the tolerance on any channel")]
    [Keywords("Value", "Color", "Tint", "Watch", "Binding", "Change")]
    [Image(typeof(IconColor), ColorTheme.Type.Purple)]
    [Serializable]
    public class EventBindingColor : TEventBinding<Color>
    {
        [SerializeField] private PropertyGetColor m_Value = new PropertyGetColor();
        [Tooltip("Largest change per channel (0 to 1) that is ignored")]
        [SerializeField] private float m_Tolerance = 0.002f;

        protected override Color Read(Args args) => this.m_Value.Get(args);

        protected override bool HasChanged(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) > this.m_Tolerance || Mathf.Abs(a.g - b.g) > this.m_Tolerance ||
            Mathf.Abs(a.b - b.b) > this.m_Tolerance || Mathf.Abs(a.a - b.a) > this.m_Tolerance;
    }

    // SPACE: -------------------------------------------------------------------------------------

    [Title("On Position Change")]
    [Category("Binding/On Position Change")]
    [Description("When a position moves further than the tolerance")]
    [Keywords("Value", "Position", "Move", "Moved", "Location", "Watch", "Binding", "Change")]
    [Image(typeof(IconTranslation), ColorTheme.Type.Blue)]
    [Serializable]
    public class EventBindingPosition : TEventBinding<Vector3>
    {
        [SerializeField] private PropertyGetPosition m_Value = new PropertyGetPosition();
        [Tooltip("Movements shorter than this distance are ignored")]
        [SerializeField] private float m_Tolerance = 0.01f;

        protected override Vector3 Read(Args args) => this.m_Value.Get(args);
        protected override bool HasChanged(Vector3 a, Vector3 b) => Vector3.Distance(a, b) > this.m_Tolerance;
    }

    [Title("On Rotation Change")]
    [Category("Binding/On Rotation Change")]
    [Description("When a rotation turns more than the tolerance")]
    [Keywords("Value", "Rotation", "Turn", "Angle", "Direction", "Watch", "Binding", "Change")]
    [Image(typeof(IconRotation), ColorTheme.Type.Green)]
    [Serializable]
    public class EventBindingRotation : TEventBinding<Quaternion>
    {
        [SerializeField] private PropertyGetRotation m_Value = new PropertyGetRotation();
        [Tooltip("Turns smaller than this many degrees are ignored")]
        [SerializeField] private float m_Tolerance = 0.5f;

        protected override Quaternion Read(Args args) => this.m_Value.Get(args);
        protected override bool HasChanged(Quaternion a, Quaternion b) => Quaternion.Angle(a, b) > this.m_Tolerance;
    }

    // REFERENCES: --------------------------------------------------------------------------------

    [Title("On Object Change")]
    [Category("Binding/On Object Change")]
    [Description("When an object reference changes to a different object (or none)")]
    [Keywords("Value", "Object", "GameObject", "Reference", "Target", "Watch", "Binding", "Change")]
    [Image(typeof(IconCubeSolid), ColorTheme.Type.Blue)]
    [Serializable]
    public class EventBindingObject : TEventBinding<GameObject>
    {
        [SerializeField] private PropertyGetGameObject m_Value = new PropertyGetGameObject();

        protected override GameObject Read(Args args) => this.m_Value.Get(args);
        protected override bool HasChanged(GameObject a, GameObject b) => Different(a, b);
    }

    [Title("On Material Change")]
    [Category("Binding/On Material Change")]
    [Description("When a material reference changes")]
    [Keywords("Value", "Material", "Shader", "Renderer", "Watch", "Binding", "Change")]
    [Image(typeof(IconMaterial), ColorTheme.Type.Purple)]
    [Serializable]
    public class EventBindingMaterial : TEventBinding<Material>
    {
        [SerializeField] private PropertyGetMaterial m_Value = new PropertyGetMaterial();

        protected override Material Read(Args args) => this.m_Value.Get(args);
        protected override bool HasChanged(Material a, Material b) => Different(a, b);
    }

    [Title("On Texture Change")]
    [Category("Binding/On Texture Change")]
    [Description("When a texture reference changes")]
    [Keywords("Value", "Texture", "Image", "Watch", "Binding", "Change")]
    [Image(typeof(IconTexture), ColorTheme.Type.Yellow)]
    [Serializable]
    public class EventBindingTexture : TEventBinding<Texture>
    {
        [SerializeField] private PropertyGetTexture m_Value = new PropertyGetTexture();

        protected override Texture Read(Args args) => this.m_Value.Get(args);
        protected override bool HasChanged(Texture a, Texture b) => Different(a, b);
    }

    [Title("On Sprite Change")]
    [Category("Binding/On Sprite Change")]
    [Description("When a sprite reference changes, e.g. on an Image or Sprite Renderer")]
    [Keywords("Value", "Sprite", "Image", "Icon", "Watch", "Binding", "Change")]
    [Image(typeof(IconSprite), ColorTheme.Type.Teal)]
    [Serializable]
    public class EventBindingSprite : TEventBinding<Sprite>
    {
        [SerializeField] private PropertyGetSprite m_Value = new PropertyGetSprite();

        protected override Sprite Read(Args args) => this.m_Value.Get(args);
        protected override bool HasChanged(Sprite a, Sprite b) => Different(a, b);
    }

    [Title("On Audio Clip Change")]
    [Category("Binding/On Audio Clip Change")]
    [Description("When an audio clip reference changes, e.g. on an Audio Source")]
    [Keywords("Value", "Audio", "Clip", "Sound", "Music", "Watch", "Binding", "Change")]
    [Image(typeof(IconAudioClip), ColorTheme.Type.Red)]
    [Serializable]
    public class EventBindingAudioClip : TEventBinding<AudioClip>
    {
        [SerializeField] private PropertyGetAudio m_Value = new PropertyGetAudio();

        protected override AudioClip Read(Args args) => this.m_Value.Get(args);
        protected override bool HasChanged(AudioClip a, AudioClip b) => Different(a, b);
    }
}
