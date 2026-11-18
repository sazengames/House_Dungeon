// DEMON INCURSION AI: how behavior trees and state machines move, aim and "press buttons" on a
// Game Creator 2 Character. Movement goes through the character's GC2 Motion (so its Unit
// Driver decides how: NavMesh agent, controller...), aiming through GC2 Facing layers and the
// Combat target, and Fire / Reload through the GC2 Shooter stance.
using System;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Shooter;
using UnityEngine;
using UnityEngine.AI;

namespace DemonIncursion.AI
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Demon Incursion/AI/AI Navigator (GC2)")]
    public class AINavigator : MonoBehaviour
    {
        [Header("Movement")]
        [Tooltip("How close counts as arrived, in metres.")]
        [SerializeField] private float _stoppingDistance = 0.5f;
        [Tooltip("Reject destinations further than this from the NavMesh (0 = don't check the NavMesh).")]
        [SerializeField] private float _navMeshCheck = 2f;
        [Tooltip("GC2 motion priority. Higher cancels lower ones (player input uses 0-1).")]
        [SerializeField] private int _priority = 1;
        [Tooltip("Linear Speed is multiplied by this while Sprint is held.")]
        [SerializeField] private float _sprintMultiplier = 1.6f;

        [Header("Aiming")]
        [Tooltip("Also set the GC2 Combat target (Targets > Primary) when aiming at a character.")]
        [SerializeField] private bool _setCombatTarget = true;
        [Tooltip("GC2 Shooter sight entered while aiming (e.g. an \"aim\" sight). Empty = keep the current sight.")]
        [SerializeField] private string _aimSight = "";

        [Header("Dash")]
        [SerializeField] private float _dashSpeed = 10f;
        [SerializeField] private float _dashDuration = 0.25f;

        [Space(12)]
        [Header("On Fire 2  (runs when the AI presses its second fire button, Self = this character)")]
        [SerializeField] private GameCreator.Runtime.VisualScripting.InstructionList _onFire2 = new GameCreator.Runtime.VisualScripting.InstructionList();

        [Space(12)]
        [Header("On Interact  (runs when the AI presses interact, Self = this character)")]
        [SerializeField] private GameCreator.Runtime.VisualScripting.InstructionList _onInteract = new GameCreator.Runtime.VisualScripting.InstructionList();

        [Space(12)]
        [Header("On Crouch  (runs when the AI presses crouch, Self = this character)")]
        [SerializeField] private GameCreator.Runtime.VisualScripting.InstructionList _onCrouch = new GameCreator.Runtime.VisualScripting.InstructionList();

        [NonSerialized] private Character _character;
        [NonSerialized] private Transform _destinationMarker;
        [NonSerialized] private Transform _aimMarker;
        [NonSerialized] private bool _hasDestination;
        [NonSerialized] private bool _paused;
        [NonSerialized] private int _request;
        [NonSerialized] private Transform _followTarget;
        [NonSerialized] private float _followDistance;
        [NonSerialized] private int _facingLayer = -1;
        [NonSerialized] private Transform _aimTransform;
        [NonSerialized] private bool _aiming;
        [NonSerialized] private GameObject _combatTargetSet;
        [NonSerialized] private bool _sprinting;
        [NonSerialized] private float _speedBeforeSprint;
        [NonSerialized] private readonly HashSet<IntentButton> _held = new HashSet<IntentButton>();
        [NonSerialized] private readonly Dictionary<IntentButton, float> _timedReleases = new Dictionary<IntentButton, float>();
        [NonSerialized] private readonly Dictionary<IntentButton, int> _pressFrames = new Dictionary<IntentButton, int>();
        [NonSerialized] private readonly List<IntentButton> _due = new List<IntentButton>();

        /// <summary>Reached the destination (not raised for Follow).</summary>
        public event Action DestinationReached;

        /// <summary>The destination couldn't be reached (off the NavMesh, or GC2 cancelled the move).</summary>
        public event Action PathFailed;

        // ---------- State ----------

        public Character Character => _character;
        public bool HasDestination => _hasDestination;
        public bool IsMoving => _hasDestination && !_paused;
        public Transform FollowTarget => _followTarget;
        public bool IsAiming => _aiming;
        public float StoppingDistance => _stoppingDistance;

        public Vector3 Destination =>
            _followTarget != null ? _followTarget.position :
            _destinationMarker != null ? _destinationMarker.position : transform.position;

        public float RemainingDistance
        {
            get
            {
                if (!_hasDestination)
                    return 0f;
                Vector3 a = transform.position;
                Vector3 b = Destination;
                a.y = 0f;
                b.y = 0f;
                return Vector3.Distance(a, b);
            }
        }

        // ---------- Move commands ----------

        /// <summary>Walk to a point. Returns false if the point is too far from the NavMesh.</summary>
        public bool SetDestination(Vector3 worldPosition)
        {
            StopFollowing();

            if (_navMeshCheck > 0f)
            {
                if (!NavMesh.SamplePosition(worldPosition, out NavMeshHit hit, _navMeshCheck, NavMesh.AllAreas))
                {
                    ClearPath();
                    PathFailed?.Invoke();
                    return false;
                }

                worldPosition = hit.position;
            }

            EnsureMarkers();
            _destinationMarker.position = worldPosition;

            // GC2 walks toward the marker transform, so an ongoing move just follows it there
            if (_hasDestination && !_paused)
                return true;

            _hasDestination = true;
            if (!_paused)
                IssueMove();
            return true;
        }

        /// <summary>Keep walking after a moving target. A negative stop distance uses Stopping Distance.</summary>
        public void Follow(Transform target, float stopDistance = -1f)
        {
            if (target == null)
            {
                Stop();
                return;
            }

            float distance = stopDistance >= 0f ? stopDistance : _stoppingDistance;
            if (_followTarget == target && Mathf.Approximately(distance, _followDistance) && _hasDestination)
                return;

            _followTarget = target;
            _followDistance = distance;
            _hasDestination = true;
            _request++;

            if (!_paused && _character != null)
                _character.Motion.StartFollowingTarget(target, distance, distance + 1f, _priority);
        }

        /// <summary>Stop moving and forget the destination (and any follow target).</summary>
        public void Stop()
        {
            StopFollowing();
            ClearPath();
        }

        /// <summary>Freeze without forgetting where to go.</summary>
        public void Pause(bool pause)
        {
            if (_paused == pause)
                return;
            _paused = pause;

            if (_character == null || !_hasDestination)
                return;

            if (pause)
            {
                HaltMotion();
            }
            else if (_followTarget != null)
            {
                _character.Motion.StartFollowingTarget(_followTarget, _followDistance, _followDistance + 1f, _priority);
            }
            else
            {
                IssueMove();
            }
        }

        // ---------- Aim commands ----------

        public void SetAimTarget(Transform target)
        {
            if (_character == null || target == null)
                return;

            if (_aimTransform != target)
            {
                _aimTransform = target;
                _facingLayer = _character.Facing.SetLayerTarget(_facingLayer, target);
            }

            if (_setCombatTarget)
            {
                Character other = target.GetComponentInParent<Character>();
                GameObject wanted = other != null ? other.gameObject : target.gameObject;
                if (_character.Combat.Targets.Primary != wanted)
                {
                    _character.Combat.Targets.Primary = wanted;
                    _combatTargetSet = wanted;
                }
            }
        }

        public void SetAimPoint(Vector3 worldPoint)
        {
            if (_character == null)
                return;

            EnsureMarkers();
            _aimMarker.position = worldPoint;
            if (_aimTransform != _aimMarker)
            {
                _aimTransform = _aimMarker;
                _facingLayer = _character.Facing.SetLayerTarget(_facingLayer, _aimMarker);
            }
        }

        public void ClearAim()
        {
            SetAiming(false);
            _aimTransform = null;

            if (_character == null)
                return;

            if (_facingLayer != -1)
            {
                _character.Facing.DeleteLayer(_facingLayer);
                _facingLayer = -1;
            }

            if (_combatTargetSet != null && _character.Combat.Targets.Primary == _combatTargetSet)
                _character.Combat.Targets.Primary = null;
            _combatTargetSet = null;
        }

        /// <summary>Raise the gun: enters the Aim Sight (if set) of the GC2 Shooter weapon.</summary>
        public void SetAiming(bool aiming)
        {
            if (_aiming == aiming)
                return;
            _aiming = aiming;

            ShooterStance stance = Stance;
            if (stance == null || string.IsNullOrEmpty(_aimSight))
                return;
            if (_character.Combat.GetActiveWeapon<ShooterWeapon>() == null)
                return;

            if (aiming)
                stance.EnterSight(null, new IdString(_aimSight));
            else
                stance.ExitSight(null);
        }

        // ---------- Button commands ----------

        public bool IsHeld(IntentButton button) => _held.Contains(button);

        public void PressButton(IntentButton button)
        {
            _timedReleases.Remove(button);
            if (!_held.Add(button) && button != IntentButton.Fire1)
                return;
            OnPress(button);
        }

        public void ReleaseButton(IntentButton button)
        {
            _timedReleases.Remove(button);
            if (!_held.Remove(button))
                return;
            OnRelease(button);
        }

        /// <summary>Press and release on the next frame, like a quick tap.</summary>
        public void TapButton(IntentButton button) => HoldButton(button, 0f);

        /// <summary>Hold a button for a number of seconds, then release it.</summary>
        public void HoldButton(IntentButton button, float seconds)
        {
            if (_held.Contains(button))
                OnRelease(button);
            _held.Add(button);
            OnPress(button);
            _timedReleases[button] = Time.time + Mathf.Max(0f, seconds);
            _pressFrames[button] = Time.frameCount;
        }

        // ---------- Unity ----------

        private void Awake()
        {
            _character = GetComponentInParent<Character>();
            if (_character == null)
                Debug.LogWarning($"[AI Navigator] '{name}' has no GC2 Character, so it can't move.", this);
        }

        private void OnDisable()
        {
            foreach (IntentButton button in new List<IntentButton>(_held))
                ReleaseButton(button);
            Stop();
            ClearAim();
        }

        private void OnDestroy()
        {
            if (_destinationMarker != null)
                Destroy(_destinationMarker.gameObject);
            if (_aimMarker != null)
                Destroy(_aimMarker.gameObject);
        }

        private void Update()
        {
            if (_timedReleases.Count == 0)
                return;

            float now = Time.time;
            int frame = Time.frameCount;
            _due.Clear();
            foreach (KeyValuePair<IntentButton, float> pair in _timedReleases)
            {
                // A tap lasts at least one frame so GC2 sees the trigger pulled
                if (now >= pair.Value && (!_pressFrames.TryGetValue(pair.Key, out int pressed) || frame > pressed))
                    _due.Add(pair.Key);
            }

            for (int i = 0; i < _due.Count; i++)
                ReleaseButton(_due[i]);
        }

        // ---------- Internals ----------

        private ShooterStance Stance => _character != null ? _character.Combat.RequestStance<ShooterStance>() : null;

        private Args SelfArgs => new Args(_character != null ? _character.gameObject : gameObject);

        private void OnPress(IntentButton button)
        {
            if (_character == null)
                return;

            switch (button)
            {
                case IntentButton.Fire1:
                {
                    ShooterStance stance = Stance;
                    ShooterWeapon weapon = _character.Combat.GetActiveWeapon<ShooterWeapon>();
                    if (stance == null || weapon == null)
                        break;

                    WeaponData data = stance.Get(weapon);
                    if (data != null && string.IsNullOrEmpty(data.SightId.String))
                        stance.EnterSight(weapon, weapon.Sights.DefaultId);
                    stance.PullTrigger(weapon);
                    break;
                }

                case IntentButton.Reload:
                {
                    ShooterStance stance = Stance;
                    if (stance != null && _character.Combat.GetActiveWeapon<ShooterWeapon>() != null)
                        _ = stance.Reload(null);
                    break;
                }

                case IntentButton.Jump:
                    _character.Motion.Jump();
                    break;

                case IntentButton.Sprint:
                    if (!_sprinting)
                    {
                        _sprinting = true;
                        _speedBeforeSprint = _character.Motion.LinearSpeed;
                        _character.Motion.LinearSpeed = _speedBeforeSprint * Mathf.Max(0.01f, _sprintMultiplier);
                    }
                    break;

                case IntentButton.Dash:
                    if (_character.Dash.CanDash())
                    {
                        Vector3 direction = _character.Driver.WorldMoveDirection;
                        if (direction.sqrMagnitude < 0.01f)
                            direction = _character.transform.forward;
                        _ = _character.Dash.Execute(direction, _dashSpeed, 1f, _dashDuration, 0.1f);
                    }
                    break;

                case IntentButton.Fire2:
                    Run(_onFire2);
                    break;

                case IntentButton.Interact:
                    Run(_onInteract);
                    break;

                case IntentButton.Crouch:
                    Run(_onCrouch);
                    break;
            }
        }

        private void OnRelease(IntentButton button)
        {
            if (_character == null)
                return;

            switch (button)
            {
                case IntentButton.Fire1:
                {
                    ShooterStance stance = Stance;
                    ShooterWeapon weapon = _character.Combat.GetActiveWeapon<ShooterWeapon>();
                    if (stance != null && weapon != null)
                        stance.ReleaseTrigger(weapon);
                    break;
                }

                case IntentButton.Sprint:
                    if (_sprinting)
                    {
                        _sprinting = false;
                        _character.Motion.LinearSpeed = _speedBeforeSprint;
                    }
                    break;
            }
        }

        private void Run(GameCreator.Runtime.VisualScripting.InstructionList list)
        {
            if (list == null || list.Length == 0 || list.IsRunning)
                return;
            _ = list.Run(SelfArgs);
        }

        private void EnsureMarkers()
        {
            if (_destinationMarker == null)
            {
                GameObject marker = new GameObject($"{name} (AI Destination)") { hideFlags = HideFlags.HideAndDontSave };
                _destinationMarker = marker.transform;
            }

            if (_aimMarker == null)
            {
                GameObject marker = new GameObject($"{name} (AI Aim Point)") { hideFlags = HideFlags.HideAndDontSave };
                _aimMarker = marker.transform;
            }
        }

        private void IssueMove()
        {
            if (_character == null || _destinationMarker == null)
                return;

            int request = ++_request;
            _character.Motion.MoveToTransform(_destinationMarker, _stoppingDistance,
                (character, success) => OnMoveFinished(request, success), _priority);
        }

        private void OnMoveFinished(int request, bool success)
        {
            // Ignore callbacks from moves we replaced, paused or stopped ourselves
            if (request != _request || _paused || !_hasDestination || _followTarget != null)
                return;

            _hasDestination = false;
            if (success)
                DestinationReached?.Invoke();
            else
                PathFailed?.Invoke();
        }

        private void StopFollowing()
        {
            if (_followTarget == null)
                return;

            _followTarget = null;
            _request++;
            if (_character != null)
                _character.Motion.StopFollowingTarget(_priority);
            _hasDestination = false;
        }

        private void ClearPath()
        {
            bool wasMoving = _hasDestination;
            _hasDestination = false;
            _request++;
            if (wasMoving)
                HaltMotion();
        }

        private void HaltMotion()
        {
            if (_character == null)
                return;

            _request++;
            _character.Motion.StopFollowingTarget(_priority);
            _character.Motion.MoveToDirection(Vector3.zero, Space.World, _priority);
            _character.Motion.StopToDirection(_priority);
        }
    }
}
