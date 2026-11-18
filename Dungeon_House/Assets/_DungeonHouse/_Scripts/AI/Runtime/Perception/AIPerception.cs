using System;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using Unity.Profiling;
using UnityEngine;

namespace DemonIncursion.AI
{
    /// <summary>
    /// What an AI notices: sight (a view cone with line of sight, plus close-range awareness all around),
    /// hearing (noises from <see cref="AINoise"/>, gunshots included) and being hurt.
    /// Remembers its target for a while after losing sight, and where it last saw it.
    /// Behavior tree tasks (Can See Target, Has Heard Noise, Go To Last Known Position...) read this.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Demon Incursion/AI/AI Perception")]
    public class AIPerception : MonoBehaviour
    {
        [Header("Sight")]
        [Tooltip("How far the AI can see, in metres.")]
        [Min(0f)]
        [SerializeField] private float _viewDistance = 15f;
        [Tooltip("Width of the view cone, in degrees.")]
        [Range(1f, 360f)]
        [SerializeField] private float _viewAngle = 120f;
        [Tooltip("Within this distance the AI notices targets in any direction (it 'feels' them behind it).")]
        [Min(0f)]
        [SerializeField] private float _awarenessRadius = 2.5f;
        [Tooltip("Eye height above the character's feet.")]
        [SerializeField] private float _eyeHeight = 1.6f;
        [Tooltip("Height above a target's feet that has to be visible.")]
        [SerializeField] private float _targetHeight = 1.1f;
        [Tooltip("Layers that block sight. Characters' own colliders don't block themselves.")]
        [SerializeField] private LayerMask _sightBlockers = ~0;
        [Tooltip("Other characters (allies, other AI) block sight. Off is cheaper and stops crowds hiding the target from each other.")]
        [SerializeField] private bool _charactersBlockSight = false;
        [Tooltip("Seconds between sight checks (spread across AIs automatically).")]
        [Min(0.02f)]
        [SerializeField] private float _checkInterval = 0.15f;

        [Header("Performance")]
        [Tooltip("With no target and every player further than this, sight checks slow down to Far Check Interval. 0 = off.")]
        [Min(0f)]
        [SerializeField] private float _farDistance = 40f;
        [Min(0.02f)]
        [SerializeField] private float _farCheckInterval = 0.6f;

        [Header("Hearing")]
        [SerializeField] private bool _canHear = true;
        [Tooltip("Multiplies how far noises carry for this AI (2 = hears twice as far).")]
        [Min(0f)]
        [SerializeField] private float _hearingMultiplier = 1f;
        [Tooltip("Also hear noises made by friends (e.g. allies shooting).")]
        [SerializeField] private bool _hearFriendlyNoises = true;

        [Header("Memory")]
        [Tooltip("Seconds the AI keeps chasing a target it can no longer see before forgetting it.")]
        [Min(0f)]
        [SerializeField] private float _memoryDuration = 6f;
        [Tooltip("Getting hurt by someone makes them the target, even if unseen.")]
        [SerializeField] private bool _reactToDamage = true;

        [Header("Debug")]
        [SerializeField] private bool _drawGizmos = true;

        // ---------- Crowd stats (see AIPerceptionSystem) ----------

        /// <summary>At most this many AIs look around per frame. 0 = no limit.</summary>
        public static int MaxSightChecksPerFrame
        {
            get => AIPerceptionSystem.MaxSightChecksPerFrame;
            set => AIPerceptionSystem.MaxSightChecksPerFrame = value;
        }

        public static int SightChecksLastFrame => AIPerceptionSystem.SightChecksLastFrame;
        public static int RaycastsLastFrame => AIPerceptionSystem.RaycastsLastFrame;
        public static int FarCount => AIPerceptionSystem.FarCount;

        private static readonly Dictionary<Collider, bool> CharacterColliders = new Dictionary<Collider, bool>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => CharacterColliders.Clear();

        private static bool IsCharacterCollider(Collider collider)
        {
            if (collider == null)
                return false;

            if (!CharacterColliders.TryGetValue(collider, out bool isCharacter))
            {
                isCharacter = collider.GetComponentInParent<Character>() != null;
                CharacterColliders[collider] = isCharacter;
            }

            return isCharacter;
        }

        /// <summary>True while on the slow far-away check rate.</summary>
        public bool IsFar { get; private set; }

        // ---------- Events ----------

        /// <summary>Started seeing a target (also when re-spotting a remembered one).</summary>
        public event Action<Character> TargetSpotted;

        /// <summary>Forgot the target (memory ran out, it died, or <see cref="ForgetTarget"/>).</summary>
        public event Action<Character> TargetLost;

        /// <summary>Heard a noise: (position, who made it — can be null).</summary>
        public event Action<Vector3, GameObject> NoiseHeard;

        // ---------- State ----------

        private Character _self;
        private AIHealth _health;
        private Character _target;
        private bool _canSeeTarget;
        private Vector3 _lastKnownPosition;
        private float _lastSeenTime = float.NegativeInfinity;
        private bool _hasNoise;
        private Vector3 _noisePosition;
        private GameObject _noiseInstigator;
        private float _noiseTime = float.NegativeInfinity;
        private float _nextCheck;
        private readonly List<Character> _visible = new List<Character>();
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private int _missedChecks;
        private bool _deferEvents;
        private readonly List<Character> _pendingSpotted = new List<Character>();
        private readonly List<Character> _pendingLost = new List<Character>();

        public Character Self => _self;

        /// <summary>The character being chased (seen now, or remembered). Null if none.</summary>
        public Character Target => _target;

        public bool HasTarget => _target != null;

        /// <summary>True if the target is in sight right now.</summary>
        public bool CanSeeTarget => _target != null && _canSeeTarget;

        /// <summary>Where the target was last seen (or where it hurt us from).</summary>
        public Vector3 LastKnownPosition => _lastKnownPosition;

        public float TimeSinceTargetSeen => Time.time - _lastSeenTime;

        /// <summary>Every hostile character in sight at the last check.</summary>
        public IReadOnlyList<Character> VisibleTargets => _visible;

        public bool HasHeardNoise => _hasNoise;
        public Vector3 NoisePosition => _noisePosition;
        public GameObject NoiseInstigator => _noiseInstigator;
        public float TimeSinceNoise => Time.time - _noiseTime;

        public float ViewDistance { get => _viewDistance; set => _viewDistance = Mathf.Max(0f, value); }
        public float ViewAngle { get => _viewAngle; set => _viewAngle = Mathf.Clamp(value, 1f, 360f); }
        public float MemoryDuration { get => _memoryDuration; set => _memoryDuration = Mathf.Max(0f, value); }

        public Vector3 EyePosition => transform.position + Vector3.up * _eyeHeight;

        // ---------- Commands ----------

        /// <summary>Forget the current target (raises TargetLost).</summary>
        public void ForgetTarget()
        {
            if (_target == null)
                return;

            Character lost = _target;
            _target = null;
            _canSeeTarget = false;
            RaiseLost(lost);
        }

        /// <summary>Make a character the target (e.g. scripted aggro). It counts as seen now.</summary>
        public void SetTarget(Character target)
        {
            if (target == _target)
                return;

            _target = target;
            if (target == null)
                return;

            _lastKnownPosition = target.transform.position;
            _lastSeenTime = Time.time;
            _canSeeTarget = CanSee(target);
            RaiseSpotted(target);
        }

        /// <summary>Clears the remembered noise (after investigating it).</summary>
        public void ClearNoise()
        {
            _hasNoise = false;
            _noiseInstigator = null;
        }

        /// <summary>True if another character is an enemy of this one (different teams, alive).</summary>
        public bool IsHostile(Character other)
        {
            if (other == null || other == _self || !other.isActiveAndEnabled)
                return false;

            if (!AICache.IsAlive(other))
                return false;

            return Team.AreHostile(this, other);
        }

        /// <summary>Checks the view cone (or awareness radius) and line of sight right now.</summary>
        public bool CanSee(Character other)
        {
            if (other == null)
                return false;

            Vector3 eye = EyePosition;
            Vector3 point = other.transform.position + Vector3.up * _targetHeight;
            Vector3 toTarget = point - eye;
            float distance = toTarget.magnitude;

            if (distance > _viewDistance)
                return false;

            Vector3 flat = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            bool inAwareness = flat.magnitude <= _awarenessRadius;
            if (!inAwareness && _viewAngle < 360f)
            {
                Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                if (Vector3.Angle(forward, flat) > _viewAngle * 0.5f)
                    return false;
            }

            return HasLineOfSight(eye, point, other.transform);
        }

        /// <summary>True if nothing (other than the target and this AI) blocks the line.</summary>
        public bool HasLineOfSight(Vector3 from, Vector3 to, Transform target)
        {
            Vector3 direction = to - from;
            float distance = direction.magnitude;
            if (distance < 0.01f)
                return true;

            AIPerceptionSystem.RaycastMarker.Begin();
            AIPerceptionSystem.RaycastsThisFrame++;
            int count = Physics.RaycastNonAlloc(from, direction / distance, _hits, distance, _sightBlockers, QueryTriggerInteraction.Ignore);
            AIPerceptionSystem.RaycastMarker.End();

            float nearest = float.MaxValue;
            Transform nearestHit = null;

            for (int i = 0; i < count; i++)
            {
                Transform hit = _hits[i].transform;
                if (hit == null || hit.IsChildOf(transform))
                    continue;

                bool isTarget = target != null && hit.IsChildOf(target);
                if (!isTarget && !_charactersBlockSight && IsCharacterCollider(_hits[i].collider))
                    continue;

                if (_hits[i].distance < nearest)
                {
                    nearest = _hits[i].distance;
                    nearestHit = hit;
                }
            }

            return nearestHit == null || (target != null && nearestHit.IsChildOf(target));
        }

        // ---------- Unity ----------

        private void Awake()
        {
            _self = GetComponentInParent<Character>();
            _health = this.FindAIHealth();
            _lastKnownPosition = transform.position;
        }

        private void OnEnable()
        {
            AINoise.Emitted += OnNoise;
            if (_health != null)
                _health.Damaged += OnDamaged;

            // Spread checks across AIs so they don't all raycast on the same frame
            _nextCheck = Time.time + UnityEngine.Random.Range(0f, _checkInterval);
            AIPerceptionSystem.Register(this);
        }

        private void OnDisable()
        {
            AINoise.Emitted -= OnNoise;
            if (_health != null)
                _health.Damaged -= OnDamaged;
            AIPerceptionSystem.Unregister(this);
            _pendingSpotted.Clear();
            _pendingLost.Clear();
        }

        internal bool IsDue(float now) => now >= _nextCheck;

        /// <summary>One sight check (called by the AIPerceptionSystem). Events are held until <see cref="FlushEvents"/>.</summary>
        internal void RunCheck(float now)
        {
            IsFar = _target == null && _farDistance > 0f && AllPlayersFurtherThan(_farDistance);
            _nextCheck = now + (IsFar ? Mathf.Max(_checkInterval, _farCheckInterval) : _checkInterval);

            _deferEvents = true;
            try
            {
                if (_health != null && _health.IsDead)
                {
                    _visible.Clear();
                    ForgetTarget();
                    return;
                }

                UpdateSight();
            }
            finally
            {
                _deferEvents = false;
            }
        }

        internal void FlushEvents()
        {
            if (_pendingLost.Count > 0)
            {
                for (int i = 0; i < _pendingLost.Count; i++)
                    TargetLost?.Invoke(_pendingLost[i]);
                _pendingLost.Clear();
            }

            if (_pendingSpotted.Count > 0)
            {
                for (int i = 0; i < _pendingSpotted.Count; i++)
                    TargetSpotted?.Invoke(_pendingSpotted[i]);
                _pendingSpotted.Clear();
            }
        }

        private void RaiseSpotted(Character target)
        {
            if (_deferEvents)
                _pendingSpotted.Add(target);
            else
                TargetSpotted?.Invoke(target);
        }

        private void RaiseLost(Character target)
        {
            if (_deferEvents)
                _pendingLost.Add(target);
            else
                TargetLost?.Invoke(target);
        }

        private bool AllPlayersFurtherThan(float distance)
        {
            float limit = distance * distance;
            Vector3 position = transform.position;
            bool anyPlayer = false;
            IReadOnlyList<Character> all = AICharacters.All;
            for (int i = 0; i < all.Count; i++)
            {
                Character character = all[i];
                if (character == null || !character.IsPlayer)
                    continue;

                anyPlayer = true;
                if ((character.transform.position - position).sqrMagnitude <= limit)
                    return false;
            }

            return anyPlayer;
        }

        private void UpdateSight()
        {
            ScanCandidates();
            ApplySight();
        }

        private void ScanCandidates()
        {
            AIPerceptionSystem.ScanMarker.Begin();
            _visible.Clear();
            Vector3 position = transform.position;
            float range = _viewDistance + 1.5f;
            float rangeSqr = range * range;

            // Only characters on hostile teams are looked at (grouped once per frame by the system),
            // so a crowd of allies costs nothing here
            string myTeam = Team.Of(this);
            IReadOnlyList<AIPerceptionSystem.TeamBucket> buckets = AIPerceptionSystem.Buckets;
            for (int b = 0; b < buckets.Count; b++)
            {
                AIPerceptionSystem.TeamBucket bucket = buckets[b];
                if (myTeam == Team.Neutral || bucket.Team == Team.Neutral || bucket.Team == myTeam)
                    continue;

                List<Character> members = bucket.Members;
                List<Vector3> positions = bucket.Positions;
                for (int i = 0; i < members.Count; i++)
                {
                    if ((positions[i] - position).sqrMagnitude > rangeSqr)
                        continue;

                    Character other = members[i];
                    if (other != null && other != _self && CanSee(other))
                        _visible.Add(other);
                }
            }

            AIPerceptionSystem.ScanMarker.End();
        }

        private void ApplySight()
        {
            // A target that died or switched sides is dropped
            if (_target != null && !IsHostile(_target))
                ForgetTarget();

            bool sawTarget = _target != null && _visible.Contains(_target);

            if (!sawTarget && _visible.Count > 0)
            {
                // Pick the closest visible enemy (switching only if the old target is out of sight)
                Character closest = null;
                float best = float.MaxValue;
                foreach (Character candidate in _visible)
                {
                    float distance = (candidate.transform.position - transform.position).sqrMagnitude;
                    if (distance < best)
                    {
                        best = distance;
                        closest = candidate;
                    }
                }

                bool wasSeeing = _canSeeTarget;
                if (closest != _target)
                {
                    Character previous = _target;
                    _target = closest;
                    if (previous != null)
                        RaiseLost(previous);
                }

                _canSeeTarget = true;
                _missedChecks = 0;
                _lastKnownPosition = _target.transform.position;
                _lastSeenTime = Time.time;
                if (!wasSeeing)
                    RaiseSpotted(_target);
                return;
            }

            if (sawTarget)
            {
                _missedChecks = 0;
                if (!_canSeeTarget)
                    RaiseSpotted(_target);
                _canSeeTarget = true;
                _lastKnownPosition = _target.transform.position;
                _lastSeenTime = Time.time;
                return;
            }

            // One missed check (someone walked in front) doesn't count as losing sight
            if (_canSeeTarget && ++_missedChecks < 2)
                return;

            _canSeeTarget = false;
            if (_target != null && Time.time - _lastSeenTime > _memoryDuration)
                ForgetTarget();
        }

        private void OnNoise(Vector3 position, float radius, GameObject instigator)
        {
            if (!_canHear || !isActiveAndEnabled)
                return;

            if (instigator != null && instigator.transform.IsChildOf(transform))
                return;

            if (!_hearFriendlyNoises && instigator != null && !Team.AreHostile(this, instigator.transform))
                return;

            float range = radius * _hearingMultiplier;
            if ((position - transform.position).sqrMagnitude > range * range)
                return;

            _hasNoise = true;
            _noisePosition = position;
            _noiseInstigator = instigator;
            _noiseTime = Time.time;
            NoiseHeard?.Invoke(position, instigator);
        }

        private void OnDamaged(DamageInfo info, float amount)
        {
            if (!_reactToDamage || info.Instigator == null)
                return;

            Character attacker = info.Instigator.GetComponentInParent<Character>();
            if (attacker == null || !IsHostile(attacker))
                return;

            if (_target != attacker)
            {
                Character previous = _target;
                _target = attacker;
                _canSeeTarget = CanSee(attacker);
                if (previous != null)
                    RaiseLost(previous);
                RaiseSpotted(attacker);
            }

            _lastKnownPosition = attacker.transform.position;
            _lastSeenTime = Time.time;
        }

        private void OnDrawGizmosSelected()
        {
            if (!_drawGizmos)
                return;

            Vector3 eye = EyePosition;
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.7f);

            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f)
                forward = Vector3.forward;

            if (_viewAngle < 360f)
            {
                Vector3 left = Quaternion.AngleAxis(-_viewAngle * 0.5f, Vector3.up) * forward;
                Vector3 right = Quaternion.AngleAxis(_viewAngle * 0.5f, Vector3.up) * forward;
                Gizmos.DrawLine(eye, eye + left * _viewDistance);
                Gizmos.DrawLine(eye, eye + right * _viewDistance);

                const int segments = 24;
                Vector3 previous = eye + left * _viewDistance;
                for (int i = 1; i <= segments; i++)
                {
                    float angle = -_viewAngle * 0.5f + _viewAngle * i / segments;
                    Vector3 point = eye + Quaternion.AngleAxis(angle, Vector3.up) * forward * _viewDistance;
                    Gizmos.DrawLine(previous, point);
                    previous = point;
                }
            }
            else
            {
                DrawCircle(eye, _viewDistance);
            }

            Gizmos.color = new Color(1f, 0.5f, 0.2f, 0.5f);
            DrawCircle(transform.position + Vector3.up * 0.05f, _awarenessRadius);

            if (!Application.isPlaying)
                return;

            if (_target != null)
            {
                Gizmos.color = _canSeeTarget ? Color.red : new Color(1f, 0.5f, 0f);
                Gizmos.DrawLine(eye, _canSeeTarget ? _target.transform.position + Vector3.up * _targetHeight : _lastKnownPosition);
                Gizmos.DrawWireSphere(_lastKnownPosition, 0.4f);
            }

            if (_hasNoise)
            {
                Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.8f);
                Gizmos.DrawWireSphere(_noisePosition, 0.6f);
            }
        }

        private static void DrawCircle(Vector3 center, float radius)
        {
            const int segments = 32;
            Vector3 previous = center + Vector3.forward * radius;
            for (int i = 1; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector3 point = center + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius;
                Gizmos.DrawLine(previous, point);
                previous = point;
            }
        }
    }
}
