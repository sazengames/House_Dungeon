// DEMON INCURSION: hold-to-sprint for the player (GC2 character + GC2 Shooter sights).
// While the Sprint action (InputSystem_Actions_ZZ, Player/Sprint) is held:
//   enter the run state on layer 9, move speed 6, rotation Pivot, sight "default",
//   and drain stamina every second.
// When not sprinting, stamina refills after a short wait (longer if it ran out).
// On release, or when stamina hits zero:
//   stop the state on layer 9, move speed 3, rotation At Pointer, sight "aim-top-down".
// After running out, you have to let go and press Sprint again (and have some stamina) to
// sprint again. Every value is editable in the inspector.
// Add with Tools > Demon Incursion > Player > Add Sprint (select the player).
// RefreshSight() re-applies the sight after something else changes it (Quick Weapon Slots calls it).
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Shooter;
using GameCreator.Runtime.Stats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DemonIncursion.Movement
{
    [AddComponentMenu("Demon Incursion/Player/Player Sprint")]
    [DisallowMultipleComponent]
    public class PlayerSprint : MonoBehaviour
    {
        private const string DEFAULT_SIGHT = "default";

        [Header("Input")]
        [SerializeField] private InputActionAsset m_Actions;
        [Tooltip("Action in the input asset, as map/action")]
        [SerializeField] private string m_SprintAction = "Player/Sprint";

        [Header("State")]
        [Tooltip("The run locomotion state entered while sprinting")]
        [SerializeField] private StateData m_State = new StateData(StateData.StateType.State);
        [SerializeField] private int m_Layer = 9;
        [SerializeField] private GameCreator.Runtime.Characters.BlendMode m_BlendMode = GameCreator.Runtime.Characters.BlendMode.Blend;
        [SerializeField] private float m_TransitionIn = 0.2f;
        [SerializeField] private float m_TransitionOut = 0.25f;

        [Header("Speed")]
        [SerializeField] private float m_SprintSpeed = 6f;
        [SerializeField] private float m_NormalSpeed = 3f;

        [Header("Rotation")]
        [SerializeField] private UnitFacing m_SprintRotation = new UnitFacing(new UnitFacingPivot());
        [SerializeField] private UnitFacing m_NormalRotation = new UnitFacing(new UnitFacingPointer());

        [Header("Sight (GC2 Shooter)")]
        [Tooltip("Sight ID while sprinting. 'default' (or empty) uses the weapon's default sight")]
        [SerializeField] private string m_SprintSight = DEFAULT_SIGHT;
        [Tooltip("Sight ID when not sprinting. 'default' (or empty) uses the weapon's default sight")]
        [SerializeField] private string m_NormalSight = "aim-top-down";

        [Header("Stamina")]
        [SerializeField] private string m_StaminaAttribute = "stamina";
        [Tooltip("Stamina used per second while sprinting")]
        [SerializeField] private float m_StaminaPerSecond = 15f;
        [Tooltip("Only use stamina while actually moving, not while holding Sprint standing still")]
        [SerializeField] private bool m_OnlyDrainWhileMoving = true;
        [Tooltip("Stamina needed to start sprinting")]
        [SerializeField] private float m_MinimumToStart = 5f;

        [Header("Stamina Recovery")]
        [Tooltip("Stamina recovered per second when not sprinting. 0 turns recovery off")]
        [SerializeField] private float m_RecoveryPerSecond = 12f;
        [Tooltip("Seconds after you stop sprinting (or stamina is used some other way) before it starts refilling")]
        [SerializeField] private float m_RecoveryDelay = 1f;
        [Tooltip("Longer wait before refilling when stamina ran all the way out")]
        [SerializeField] private float m_ExhaustedRecoveryDelay = 2.5f;

        [System.NonSerialized] private Character m_Character;
        [System.NonSerialized] private Traits m_Traits;
        [System.NonSerialized] private InputAction m_Sprint;
        [System.NonSerialized] private bool m_IsSprinting;
        [System.NonSerialized] private bool m_WaitForRelease;
        [System.NonSerialized] private float m_RecoverAt;
        [System.NonSerialized] private double m_LastStamina = double.NaN;

        public bool IsSprinting => this.m_IsSprinting;

        // INITIALIZERS: --------------------------------------------------------------------------

        private void Awake()
        {
            this.m_Character = this.GetComponent<Character>();
            this.m_Traits = this.GetComponent<Traits>();
        }

        private void OnEnable()
        {
            this.m_Sprint = this.m_Actions != null && !string.IsNullOrEmpty(this.m_SprintAction)
                ? this.m_Actions.FindAction(this.m_SprintAction)
                : null;

            if (this.m_Sprint == null)
            {
                Debug.LogWarning($"[Player Sprint] No '{this.m_SprintAction}' action found. Assign InputSystem_Actions_ZZ.", this);
                return;
            }

            if (!this.m_Sprint.enabled) this.m_Sprint.Enable();
        }

        private void OnDisable()
        {
            if (this.m_IsSprinting) this.StopSprint();
        }

        // UPDATE: --------------------------------------------------------------------------------

        private void Update()
        {
            if (this.m_Character == null || this.m_Sprint == null) return;

            bool held = this.m_Sprint.IsPressed();
            if (!held) this.m_WaitForRelease = false;

            bool canControl = !this.m_Character.IsDead && this.m_Character.Player.IsControllable;

            if (this.m_IsSprinting)
            {
                if (!held || !canControl)
                {
                    this.StopSprint();
                    return;
                }

                if (this.DrainStamina())
                {
                    this.StopSprint();
                    this.m_WaitForRelease = true;
                    this.m_RecoverAt = Time.time + this.m_ExhaustedRecoveryDelay;
                }

                return;
            }

            if (held && canControl && !this.m_WaitForRelease && this.Stamina(out _) >= this.m_MinimumToStart)
            {
                this.StartSprint();
                return;
            }

            if (!this.m_Character.IsDead) this.RecoverStamina();
        }

        // SPRINT: --------------------------------------------------------------------------------

        private void StartSprint()
        {
            this.m_IsSprinting = true;

            ConfigState config = new ConfigState(0f, 1f, 1f, this.m_TransitionIn, this.m_TransitionOut);
            _ = this.m_Character.States.SetState(this.m_State, this.m_Layer, this.m_BlendMode, config);

            this.m_Character.Motion.LinearSpeed = this.m_SprintSpeed;
            this.ChangeRotation(this.m_SprintRotation);
            this.ChangeSight(this.m_SprintSight);
        }

        private void StopSprint()
        {
            this.m_IsSprinting = false;
            this.m_RecoverAt = Mathf.Max(this.m_RecoverAt, Time.time + this.m_RecoveryDelay);
            if (this.m_Character == null) return;

            this.m_Character.States.Stop(this.m_Layer, 0f, this.m_TransitionOut);
            this.m_Character.Motion.LinearSpeed = this.m_NormalSpeed;
            this.ChangeRotation(this.m_NormalRotation);
            this.ChangeSight(this.m_NormalSight);
        }

        /// <summary>Applies the sight for the current state again (sprinting or not), e.g. after a weapon switch.</summary>
        public void RefreshSight()
        {
            if (this.m_Character == null) return;
            this.ChangeSight(this.m_IsSprinting ? this.m_SprintSight : this.m_NormalSight);
        }

        private void ChangeRotation(UnitFacing rotation)
        {
            TUnitFacing unit = rotation?.Wrapper;
            if (unit == null) return;
            this.m_Character.Kernel.ChangeFacing(this.m_Character, unit);
        }

        private void ChangeSight(string sightId)
        {
            ShooterStance stance = this.m_Character.Combat.RequestStance<ShooterStance>();
            if (stance == null) return;

            if (string.IsNullOrEmpty(sightId) || sightId == DEFAULT_SIGHT) stance.ExitSight(null);
            else stance.EnterSight(null, new IdString(sightId));
        }

        // STAMINA: -------------------------------------------------------------------------------

        private double Stamina(out RuntimeAttributeData data)
        {
            data = null;
            if (this.m_Traits == null || string.IsNullOrEmpty(this.m_StaminaAttribute)) return double.MaxValue;

            data = this.m_Traits.RuntimeAttributes.Get(this.m_StaminaAttribute);
            return data != null ? data.Value : double.MaxValue;
        }

        // returns true when stamina has run out
        private bool DrainStamina()
        {
            double stamina = this.Stamina(out RuntimeAttributeData data);
            if (data == null) return false;

            bool moving = this.m_Character.Motion.MoveDirection.sqrMagnitude > 0.01f;
            if (this.m_StaminaPerSecond > 0f && (moving || !this.m_OnlyDrainWhileMoving))
            {
                stamina = System.Math.Max(data.MinValue, stamina - this.m_StaminaPerSecond * Time.deltaTime);
                data.Value = stamina;
            }

            this.m_LastStamina = stamina;
            return stamina <= data.MinValue + 0.0001;
        }

        private void RecoverStamina()
        {
            double stamina = this.Stamina(out RuntimeAttributeData data);
            if (data == null) return;

            // stamina spent by something else (dodge, melee...) restarts the wait
            if (!double.IsNaN(this.m_LastStamina) && stamina < this.m_LastStamina - 0.0001)
                this.m_RecoverAt = Mathf.Max(this.m_RecoverAt, Time.time + this.m_RecoveryDelay);

            if (this.m_RecoveryPerSecond > 0f && Time.time >= this.m_RecoverAt && stamina < data.MaxValue)
            {
                stamina = System.Math.Min(data.MaxValue, stamina + this.m_RecoveryPerSecond * Time.deltaTime);
                data.Value = stamina;
            }

            this.m_LastStamina = stamina;
        }
    }
}
