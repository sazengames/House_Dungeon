using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using UnityEngine;
using UnityEngine.AI;

namespace DemonIncursion.AI
{
    /// <summary>
    /// A small placeholder brain for testing AI movement until the full AI brain is built.
    /// Tells a AINavigator where to go: stand still, follow a target, patrol points, or wander.
    /// </summary>
    [RequireComponent(typeof(AINavigator))]
    [AddComponentMenu("Demon Incursion/AI/Simple AI Behaviour")]
    public class SimpleAIBehaviour : MonoBehaviour
    {
        public enum Mode
        {
            Idle,
            FollowTarget,
            Patrol,
            Wander
        }

        [SerializeField] private Mode _mode = Mode.FollowTarget;

        [Header("Target")]
        [Tooltip("Who to follow. If empty, finds a player character in the scene.")]
        [SerializeField] private Transform _target;
        [Tooltip("When looking for a player: only this Player ID. Empty = any player.")]
        [SerializeField] private string _targetPlayerId = "";
        [Tooltip("Stop this far from the target, in metres.")]
        [Min(0f)]
        [SerializeField] private float _followDistance = 2.5f;
        [Tooltip("Face/aim at the target while following.")]
        [SerializeField] private bool _aimAtTarget = true;

        [Header("Patrol")]
        [SerializeField] private List<Transform> _patrolPoints = new List<Transform>();
        [Tooltip("On: 1-2-3-1-2-3. Off: 1-2-3-2-1.")]
        [SerializeField] private bool _loop = true;
        [Min(0f)]
        [SerializeField] private float _waitAtPoint = 1f;

        [Header("Wander")]
        [Tooltip("Picks random points within this radius of where the character started.")]
        [Min(1f)]
        [SerializeField] private float _wanderRadius = 8f;
        [SerializeField] private Vector2 _wanderWait = new Vector2(1f, 3f);

        [Header("Extras")]
        [Tooltip("Hold Sprint while the destination is further than Sprint Distance.")]
        [SerializeField] private bool _sprintWhenFar = true;
        [Min(0f)]
        [SerializeField] private float _sprintDistance = 8f;

        private AINavigator _source;
        private Vector3 _home;
        private int _patrolIndex;
        private int _patrolStep = 1;
        private float _waitUntil;
        private bool _waiting;
        private Mode _activeMode;
        private bool _sprinting;

        public Mode CurrentMode
        {
            get => _mode;
            set => _mode = value;
        }

        public Transform Target
        {
            get => _target;
            set => _target = value;
        }

        private void Awake()
        {
            _source = GetComponent<AINavigator>();
            _home = transform.position;
        }

        private void OnEnable()
        {
            _source.DestinationReached += OnDestinationReached;
            _source.PathFailed += OnPathFailed;
            _activeMode = (Mode)(-1); // force EnterMode on first Update
        }

        private void OnDisable()
        {
            _source.DestinationReached -= OnDestinationReached;
            _source.PathFailed -= OnPathFailed;
        }

        private void Update()
        {
            if (_activeMode != _mode)
                EnterMode(_mode);

            switch (_mode)
            {
                case Mode.FollowTarget:
                    UpdateFollow();
                    break;
                case Mode.Patrol:
                case Mode.Wander:
                    if (_waiting && Time.time >= _waitUntil)
                    {
                        _waiting = false;
                        GoToNext();
                    }
                    break;
            }

            UpdateSprint();
        }

        private void EnterMode(Mode mode)
        {
            _activeMode = mode;
            _waiting = false;
            _source.Stop();
            _source.ClearAim();

            switch (mode)
            {
                case Mode.FollowTarget:
                    if (_target == null)
                        _target = FindPlayer();
                    if (_target != null)
                    {
                        _source.Follow(_target, _followDistance);
                        if (_aimAtTarget)
                            _source.SetAimTarget(_target);
                    }
                    break;

                case Mode.Patrol:
                    _patrolIndex = 0;
                    _patrolStep = 1;
                    GoToNext();
                    break;

                case Mode.Wander:
                    GoToNext();
                    break;
            }
        }

        private void UpdateFollow()
        {
            if (_target != null)
                return;

            // Target lost (destroyed, or a player joined later): look again
            _target = FindPlayer();
            if (_target != null)
                EnterMode(Mode.FollowTarget);
        }

        private void GoToNext()
        {
            if (_mode == Mode.Patrol)
            {
                if (_patrolPoints.Count == 0)
                    return;

                Transform point = _patrolPoints[_patrolIndex];
                if (point != null)
                    _source.SetDestination(point.position);

                AdvancePatrolIndex();
            }
            else if (_mode == Mode.Wander)
            {
                Vector2 offset = Random.insideUnitCircle * _wanderRadius;
                Vector3 candidate = _home + new Vector3(offset.x, 0f, offset.y);

                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                    _source.SetDestination(hit.position);
                else
                    Wait(0.5f);
            }
        }

        private void AdvancePatrolIndex()
        {
            int count = _patrolPoints.Count;
            if (count <= 1)
                return;

            if (_loop)
            {
                _patrolIndex = (_patrolIndex + 1) % count;
                return;
            }

            if (_patrolIndex + _patrolStep >= count || _patrolIndex + _patrolStep < 0)
                _patrolStep = -_patrolStep;

            _patrolIndex += _patrolStep;
        }

        private void OnDestinationReached()
        {
            if (_mode == Mode.Patrol)
                Wait(_waitAtPoint);
            else if (_mode == Mode.Wander)
                Wait(Random.Range(_wanderWait.x, _wanderWait.y));
        }

        private void OnPathFailed()
        {
            if (_mode == Mode.Patrol || _mode == Mode.Wander)
                Wait(0.5f);
        }

        private void Wait(float seconds)
        {
            _waiting = true;
            _waitUntil = Time.time + seconds;
        }

        private void UpdateSprint()
        {
            bool shouldSprint = _sprintWhenFar && _source.HasDestination && _source.RemainingDistance > _sprintDistance;

            if (shouldSprint == _sprinting)
                return;

            _sprinting = shouldSprint;
            if (shouldSprint)
                _source.PressButton(IntentButton.Sprint);
            else
                _source.ReleaseButton(IntentButton.Sprint);
        }

        private Transform FindPlayer()
        {
            Character player = AICharacters.FindPlayer(_targetPlayerId);
            return player != null && player.transform != transform ? player.transform : null;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.6f);

            if (_mode == Mode.Wander)
            {
                Vector3 center = Application.isPlaying ? _home : transform.position;
                Gizmos.DrawWireSphere(center, _wanderRadius);
            }
            else if (_mode == Mode.Patrol)
            {
                for (int i = 0; i < _patrolPoints.Count; i++)
                {
                    if (_patrolPoints[i] == null)
                        continue;

                    Gizmos.DrawWireSphere(_patrolPoints[i].position, 0.3f);

                    Transform next = _patrolPoints[(i + 1) % _patrolPoints.Count];
                    if (next != null && (_loop || i < _patrolPoints.Count - 1))
                        Gizmos.DrawLine(_patrolPoints[i].position, next.position);
                }
            }
        }
    }
}
