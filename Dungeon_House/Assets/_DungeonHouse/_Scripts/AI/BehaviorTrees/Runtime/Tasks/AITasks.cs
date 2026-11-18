// Demon Incursion Behavior Trees: perception and movement tasks for GC2 characters.
// Movement goes through the character's AI Navigator (GC2 Motion, so the GC2 Unit Driver moves it).
// Sensing goes through AIPerception.
using System;
using System.Collections.Generic;
using DemonIncursion.AI;
using GameCreator.Runtime.Characters;
using UnityEngine;
using UnityEngine.AI;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>Where a task gets the character it acts on.</summary>
    public enum TargetSource
    {
        [Tooltip("The AI Perception's current target (seen or remembered).")]
        PerceptionTarget,
        [Tooltip("A Character variable.")]
        Variable,
        [Tooltip("The closest player character.")]
        NearestPlayer,
        [Tooltip("The closest hostile character (visible ones first).")]
        NearestEnemy
    }

    /// <summary>Shared helpers for the AI tasks.</summary>
    public static class AITaskUtility
    {
        public static Character ResolveTarget(TargetSource source, SharedCharacter variable, AIPerception perception, Character self)
        {
            switch (source)
            {
                case TargetSource.PerceptionTarget:
                    return perception != null ? perception.Target : null;

                case TargetSource.Variable:
                    return variable != null ? variable.Value : null;

                case TargetSource.NearestPlayer:
                    return Nearest(self, c => c.IsPlayer && IsAlive(c));

                case TargetSource.NearestEnemy:
                    if (perception != null)
                    {
                        Character visible = NearestOf(self, perception.VisibleTargets);
                        if (visible != null)
                            return visible;
                        return Nearest(self, perception.IsHostile);
                    }

                    return Nearest(self, c => IsAlive(c) && self != null && Team.AreHostile(self, c));
            }

            return null;
        }

        public static string Describe(TargetSource source, SharedCharacter variable)
        {
            switch (source)
            {
                case TargetSource.Variable: return variable != null ? variable.ToString() : "variable";
                case TargetSource.NearestPlayer: return "nearest player";
                case TargetSource.NearestEnemy: return "nearest enemy";
                default: return "target";
            }
        }

        public static bool IsAlive(Character character) => AICache.IsAlive(character);

        private static Character Nearest(Character self, Func<Character, bool> filter) =>
            NearestOf(self, AICharacters.All, filter);

        private static Character NearestOf(Character self, IReadOnlyList<Character> list, Func<Character, bool> filter = null)
        {
            if (list == null)
                return null;

            Vector3 origin = self != null ? self.transform.position : Vector3.zero;
            Character best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                Character candidate = list[i];
                if (candidate == null || candidate == self || (filter != null && !filter(candidate)))
                    continue;

                float distance = (candidate.transform.position - origin).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }

            return best;
        }

        /// <summary>Horizontal distance between two points.</summary>
        public static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        /// <summary>Nearest point on the NavMesh, or false.</summary>
        public static bool SampleNavMesh(Vector3 point, float range, out Vector3 result)
        {
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, range, NavMesh.AllAreas))
            {
                result = hit.position;
                return true;
            }

            result = point;
            return false;
        }

        /// <summary>Writes into a variable setting if one is connected (does nothing for a plain value).</summary>
        public static void Store<T>(SharedVariable<T> setting, T value)
        {
            if (setting != null)
                setting.Value = value;
        }
    }

    // ======================================================================
    // Perception: conditions
    // ======================================================================

    /// <summary>Base for tasks that read the AI Perception.</summary>
    [Serializable]
    public abstract class PerceptionConditional : ConditionalTask
    {
        [NonSerialized] protected AIPerception Perception;

        public override void OnAwake()
        {
            Perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;
            if (Perception == null && Owner != null)
                Debug.LogWarning($"[Behavior Tree] '{Owner.name}' has no AI Perception, so '{DisplayName}' always fails. Add Demon Incursion/AI/AI Perception.", Owner);
        }
    }

    [Serializable]
    [TaskCategory("AI/Perception")]
    [TaskDescription("Succeeds while the AI can see its target right now.")]
    public class CanSeeTarget : PerceptionConditional
    {
        [Tooltip("Optional: store the target here.")]
        public SharedCharacter storeTarget = new SharedCharacter();

        public override TaskStatus OnUpdate()
        {
            if (Perception == null || !Perception.CanSeeTarget)
                return TaskStatus.Failure;

            AITaskUtility.Store(storeTarget, Perception.Target);
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Perception")]
    [TaskDescription("Succeeds while the AI has a target, seen now or still remembered.")]
    public class HasTarget : PerceptionConditional
    {
        public SharedCharacter storeTarget = new SharedCharacter();

        public override TaskStatus OnUpdate()
        {
            if (Perception == null || !Perception.HasTarget)
                return TaskStatus.Failure;

            AITaskUtility.Store(storeTarget, Perception.Target);
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Perception")]
    [TaskDescription("Succeeds while the AI remembers a target it can't see any more (time to search).")]
    public class HasLostTarget : PerceptionConditional
    {
        [Tooltip("Optional: store where the target was last seen.")]
        public SharedVector3 storeLastKnownPosition = new SharedVector3();

        public override TaskStatus OnUpdate()
        {
            if (Perception == null || !Perception.HasTarget || Perception.CanSeeTarget)
                return TaskStatus.Failure;

            AITaskUtility.Store(storeLastKnownPosition, Perception.LastKnownPosition);
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Perception")]
    [TaskDescription("Succeeds if the AI heard a noise recently (gunshots, or anything using AINoise.Emit).")]
    public class HasHeardNoise : PerceptionConditional
    {
        [Tooltip("Only noises heard within this many seconds count.")]
        public SharedFloat withinSeconds = 8f;
        [Tooltip("Optional: store where the noise came from.")]
        public SharedVector3 storePosition = new SharedVector3();

        public override string GetSummary() => $"in the last {withinSeconds} s";

        public override TaskStatus OnUpdate()
        {
            if (Perception == null || !Perception.HasHeardNoise || Perception.TimeSinceNoise > withinSeconds.Value)
                return TaskStatus.Failure;

            AITaskUtility.Store(storePosition, Perception.NoisePosition);
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Perception")]
    [TaskDescription("Succeeds if the target is between Min and Max distance (horizontal).")]
    public class TargetInRange : PerceptionConditional
    {
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        public SharedFloat minDistance = 0f;
        public SharedFloat maxDistance = 5f;

        public override string GetSummary() => $"{AITaskUtility.Describe(target, targetVariable)} {minDistance}–{maxDistance} m";

        public override void OnAwake()
        {
            // Perception is only needed for the Perception Target and Nearest Enemy sources
            Perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;
        }

        public override TaskStatus OnUpdate()
        {
            Character other = AITaskUtility.ResolveTarget(target, targetVariable, Perception, Character);
            if (other == null)
                return TaskStatus.Failure;

            float distance = AITaskUtility.FlatDistance(Owner.transform.position, other.transform.position);
            return distance >= minDistance.Value && distance <= maxDistance.Value ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("AI/Perception")]
    [TaskDescription("Succeeds if this AI's health is below a percentage.")]
    public class HealthBelow : ConditionalTask
    {
        [Tooltip("0–100.")]
        public SharedFloat percent = 30f;

        [NonSerialized] private AIHealth _health;

        public override string GetSummary() => $"< {percent}%";

        public override void OnAwake() => _health = Owner != null ? Owner.FindAIHealth() : null;

        public override TaskStatus OnUpdate() =>
            _health != null && !_health.IsDead && _health.Normalized * 100f < percent.Value ? TaskStatus.Success : TaskStatus.Failure;
    }

    // ======================================================================
    // Perception: actions
    // ======================================================================

    [Serializable]
    [TaskCategory("AI/Perception")]
    [TaskDescription("Picks a target and stores it. Fails if there is none.")]
    public class FindTarget : ActionTask
    {
        public TargetSource source = TargetSource.NearestEnemy;
        [Tooltip("Also make it the AI Perception's target, so other tasks use it.")]
        public bool setAsPerceptionTarget = true;
        public SharedCharacter storeTarget = new SharedCharacter();

        [NonSerialized] private AIPerception _perception;

        public override string GetSummary() => AITaskUtility.Describe(source, null);

        public override void OnAwake() => _perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;

        public override TaskStatus OnUpdate()
        {
            Character found = AITaskUtility.ResolveTarget(source, storeTarget, _perception, Character);
            if (found == null)
                return TaskStatus.Failure;

            AITaskUtility.Store(storeTarget, found);
            if (setAsPerceptionTarget && _perception != null)
                _perception.SetTarget(found);
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Perception")]
    [TaskDescription("Forgets the current target (and optionally the last noise). Always succeeds.")]
    public class ForgetTarget : ActionTask
    {
        public bool alsoClearNoise = true;

        [NonSerialized] private AIPerception _perception;

        public override void OnAwake() => _perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;

        public override TaskStatus OnUpdate()
        {
            if (_perception != null)
            {
                _perception.ForgetTarget();
                if (alsoClearNoise)
                    _perception.ClearNoise();
            }

            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Perception")]
    [TaskDescription("Forgets the last noise heard. Always succeeds.")]
    public class ClearNoise : ActionTask
    {
        [NonSerialized] private AIPerception _perception;

        public override void OnAwake() => _perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;

        public override TaskStatus OnUpdate()
        {
            _perception?.ClearNoise();
            return TaskStatus.Success;
        }
    }

    // ======================================================================
    // Movement
    // ======================================================================

    /// <summary>Base for tasks that move the character through its AINavigator.</summary>
    [Serializable]
    public abstract class MovementTask : ActionTask
    {
        [Tooltip("Hold Sprint while moving.")]
        public SharedBool sprint = false;

        [NonSerialized] protected AINavigator Source;
        [NonSerialized] protected AIPerception Perception;
        [NonSerialized] private bool _sprinting;

        public override void OnAwake()
        {
            Source = Owner != null ? Owner.GetComponentInParent<AINavigator>() : null;
            Perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;
            if (Source == null && Owner != null)
                Debug.LogWarning($"[Behavior Tree] '{Owner.name}' has no AI Navigator, so '{DisplayName}' fails. Add Demon Incursion/AI/AI Navigator (GC2).", Owner);
        }

        public override void OnStart()
        {
            SetSprint(sprint.Value);
        }

        public override void OnEnd()
        {
            SetSprint(false);
            if (Source != null)
                Source.Stop();
        }

        public override void OnPause(bool paused)
        {
            if (Source != null)
                Source.Pause(paused);
        }

        protected void SetSprint(bool on)
        {
            if (Source == null || on == _sprinting)
                return;

            _sprinting = on;
            if (on)
                Source.PressButton(IntentButton.Sprint);
            else
                Source.ReleaseButton(IntentButton.Sprint);
        }

        /// <summary>Where the AI is (hides Task.Position, which is the node's place on the graph).</summary>
        protected new Vector3 Position => Owner.transform.position;
    }

    /// <summary>Base for "walk to a point, then succeed" tasks.</summary>
    [Serializable]
    public abstract class GoToTask : MovementTask
    {
        [Tooltip("Succeed when this close (horizontal metres).")]
        public SharedFloat stopDistance = 0.6f;

        [NonSerialized] private bool _failed;
        [NonSerialized] private Vector3 _goal;
        [NonSerialized] private float _nextRepath;

        /// <summary>Where to go. Return false if there's nowhere to go (the task fails).</summary>
        protected abstract bool TryGetDestination(out Vector3 destination);

        /// <summary>True if the destination can move (the path is refreshed).</summary>
        protected virtual bool DestinationMoves => false;

        /// <summary>Called on arrival (before Success).</summary>
        protected virtual void OnArrived() { }

        public override void OnStart()
        {
            base.OnStart();
            _failed = false;

            if (Source == null || !TryGetDestination(out _goal))
            {
                _failed = true;
                return;
            }

            Source.PathFailed += OnPathFailed;
            if (!Source.SetDestination(_goal))
                _failed = true;
            _nextRepath = TreeTime + 0.3f;
        }

        public override TaskStatus OnUpdate()
        {
            if (_failed)
                return TaskStatus.Failure;

            if (DestinationMoves && TreeTime >= _nextRepath)
            {
                _nextRepath = TreeTime + 0.3f;
                if (!TryGetDestination(out Vector3 goal))
                    return TaskStatus.Failure;

                if ((goal - _goal).sqrMagnitude > 0.25f)
                {
                    _goal = goal;
                    Source.SetDestination(_goal);
                }
            }

            bool close = AITaskUtility.FlatDistance(Position, _goal) <= Mathf.Max(0.05f, stopDistance.Value);
            if (close || !Source.HasDestination)
            {
                OnArrived();
                return TaskStatus.Success;
            }

            return TaskStatus.Running;
        }

        public override void OnEnd()
        {
            if (Source != null)
                Source.PathFailed -= OnPathFailed;
            base.OnEnd();
        }

        private void OnPathFailed() => _failed = true;
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Walks to a position, an object, or a character, then succeeds. Fails if there's no path.")]
    public class MoveTo : GoToTask
    {
        public enum Destination { Position, Transform, Character }

        public Destination destination = Destination.Position;
        public SharedVector3 position = new SharedVector3();
        public SharedTransform transformTarget = new SharedTransform();
        public TargetSource character = TargetSource.PerceptionTarget;
        public SharedCharacter characterVariable = new SharedCharacter();

        public override string GetSummary()
        {
            switch (destination)
            {
                case Destination.Transform: return $"to {transformTarget}";
                case Destination.Character: return $"to {AITaskUtility.Describe(character, characterVariable)}";
                default: return $"to {position}";
            }
        }

        protected override bool DestinationMoves => destination != Destination.Position;

        protected override bool TryGetDestination(out Vector3 result)
        {
            result = Vector3.zero;
            switch (destination)
            {
                case Destination.Transform:
                    if (transformTarget.Value == null)
                        return false;
                    result = transformTarget.Value.position;
                    return true;

                case Destination.Character:
                    Character target = AITaskUtility.ResolveTarget(character, characterVariable, Perception, Character);
                    if (target == null)
                        return false;
                    result = target.transform.position;
                    return true;

                default:
                    result = position.Value;
                    return true;
            }
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Walks to where the target was last seen, then succeeds. Fails if there's no target.")]
    public class GoToLastKnownPosition : GoToTask
    {
        protected override bool TryGetDestination(out Vector3 destination)
        {
            destination = Perception != null ? Perception.LastKnownPosition : Vector3.zero;
            return Perception != null && Perception.HasTarget;
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Walks to the last noise heard, then succeeds. Fails if nothing was heard.")]
    public class GoToNoise : GoToTask
    {
        [Tooltip("Forget the noise on arrival, so the AI doesn't go there again.")]
        public bool clearNoiseOnArrival = true;

        protected override bool TryGetDestination(out Vector3 destination)
        {
            destination = Perception != null ? Perception.NoisePosition : Vector3.zero;
            return Perception != null && Perception.HasHeardNoise;
        }

        protected override void OnArrived()
        {
            if (clearNoiseOnArrival)
                Perception?.ClearNoise();
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Keeps following a character. Runs until aborted (or succeeds when close, if set). Fails if there's no one to follow.")]
    public class Follow : MovementTask
    {
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        [Tooltip("Stand still when this close.")]
        public SharedFloat distance = 2.5f;
        [Tooltip("Turn to face (and aim at) the target while following.")]
        public bool faceTarget = true;
        [Tooltip("Succeed once within Distance, instead of following forever.")]
        public bool succeedWhenClose = false;

        [NonSerialized] private Character _following;

        public override string GetSummary() => $"{AITaskUtility.Describe(target, targetVariable)}, {distance} m";

        public override void OnStart()
        {
            base.OnStart();
            _following = null;
        }

        public override TaskStatus OnUpdate()
        {
            if (Source == null)
                return TaskStatus.Failure;

            Character current = AITaskUtility.ResolveTarget(target, targetVariable, Perception, Character);
            if (current == null)
                return TaskStatus.Failure;

            if (current != _following)
            {
                _following = current;
                Source.Follow(current.transform, distance.Value);
                if (faceTarget)
                    Source.SetAimTarget(current.transform);
            }

            if (succeedWhenClose && AITaskUtility.FlatDistance(Position, current.transform.position) <= distance.Value)
                return TaskStatus.Success;

            return TaskStatus.Running;
        }

        public override void OnEnd()
        {
            if (faceTarget && Source != null)
                Source.ClearAim();
            _following = null;
            base.OnEnd();
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Stays between Min and Max distance from a character: backs off when too close, closes in when too far. Runs until aborted.")]
    public class KeepDistance : MovementTask
    {
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        public SharedFloat minDistance = 5f;
        public SharedFloat maxDistance = 9f;
        public bool faceTarget = true;

        [NonSerialized] private float _nextDecision;

        public override string GetSummary() => $"{minDistance}–{maxDistance} m from {AITaskUtility.Describe(target, targetVariable)}";

        public override void OnStart()
        {
            base.OnStart();
            _nextDecision = 0f;
        }

        public override TaskStatus OnUpdate()
        {
            if (Source == null)
                return TaskStatus.Failure;

            Character other = AITaskUtility.ResolveTarget(target, targetVariable, Perception, Character);
            if (other == null)
                return TaskStatus.Failure;

            if (faceTarget)
                Source.SetAimTarget(other.transform);

            if (TreeTime < _nextDecision)
                return TaskStatus.Running;
            _nextDecision = TreeTime + 0.3f;

            Vector3 self = Position;
            Vector3 them = other.transform.position;
            float distance = AITaskUtility.FlatDistance(self, them);
            float min = minDistance.Value;
            float max = Mathf.Max(min, maxDistance.Value);
            float middle = (min + max) * 0.5f;

            Vector3 away = self - them;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = -Owner.transform.forward;
            away.Normalize();

            if (distance < min || distance > max)
            {
                Vector3 wanted = them + away * middle;
                if (AITaskUtility.SampleNavMesh(wanted, 3f, out Vector3 point))
                    Source.SetDestination(point);
            }
            else if (Source.HasDestination && Mathf.Abs(distance - middle) < 0.75f)
            {
                Source.Stop();
            }

            return TaskStatus.Running;
        }

        public override void OnEnd()
        {
            if (faceTarget && Source != null)
                Source.ClearAim();
            base.OnEnd();
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Runs away from a character until Safe Distance away, then succeeds. Fails if there's no one to flee from or nowhere to go.")]
    public class Flee : MovementTask
    {
        public TargetSource from = TargetSource.PerceptionTarget;
        public SharedCharacter fromVariable = new SharedCharacter();
        public SharedFloat safeDistance = 12f;
        [Tooltip("How far ahead each flee point is picked.")]
        public SharedFloat stepDistance = 6f;

        [NonSerialized] private float _nextDecision;
        [NonSerialized] private int _failures;

        private static readonly float[] Angles = { 0f, 35f, -35f, 70f, -70f, 110f, -110f };

        public override string GetSummary() => $"from {AITaskUtility.Describe(from, fromVariable)} to {safeDistance} m";

        public override void OnStart()
        {
            base.OnStart();
            _nextDecision = 0f;
            _failures = 0;
        }

        public override TaskStatus OnUpdate()
        {
            if (Source == null)
                return TaskStatus.Failure;

            Character threat = AITaskUtility.ResolveTarget(from, fromVariable, Perception, Character);
            if (threat == null)
                return TaskStatus.Failure;

            Vector3 self = Position;
            if (AITaskUtility.FlatDistance(self, threat.transform.position) >= safeDistance.Value)
                return TaskStatus.Success;

            if (TreeTime < _nextDecision && Source.HasDestination)
                return TaskStatus.Running;
            _nextDecision = TreeTime + 0.4f;

            Vector3 away = self - threat.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = Owner.transform.forward;
            away.Normalize();

            foreach (float angle in Angles)
            {
                Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * away;
                if (AITaskUtility.SampleNavMesh(self + direction * stepDistance.Value, 2f, out Vector3 point) &&
                    AITaskUtility.FlatDistance(point, threat.transform.position) > AITaskUtility.FlatDistance(self, threat.transform.position) &&
                    Source.SetDestination(point))
                {
                    _failures = 0;
                    return TaskStatus.Running;
                }
            }

            // Cornered: give up after a few tries
            return ++_failures >= 5 ? TaskStatus.Failure : TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Walks a Patrol Route point by point, waiting at each. With no route set, uses the nearest Patrol Route in the scene. Runs until aborted (or for a number of laps).")]
    public class Patrol : MovementTask
    {
        [Tooltip("An object with a Patrol Route (or whose children are the points). Scene objects: set it with a variable overridden on the AI's runner. Empty = nearest route.")]
        public SharedTransform route = new SharedTransform();
        [Tooltip("Seconds to wait at each point. Negative = use the route's setting.")]
        public SharedFloat waitAtPoint = -1f;
        [Tooltip("Start at the closest point instead of the first one.")]
        public bool startAtNearest = true;
        [Tooltip("Succeed after this many full laps. 0 = patrol forever.")]
        public int laps = 0;

        [NonSerialized] private List<Vector3> _points;
        [NonSerialized] private bool _loop;
        [NonSerialized] private float _wait;
        [NonSerialized] private int _index;
        [NonSerialized] private int _step;
        [NonSerialized] private int _visited;
        [NonSerialized] private float _waitUntil;
        [NonSerialized] private bool _waiting;
        [NonSerialized] private bool _failed;

        public override string GetSummary() => route.IsShared || route.Value != null ? $"route {route}" : "nearest route";

        public override void OnStart()
        {
            base.OnStart();
            _failed = false;
            _waiting = false;
            _visited = 0;
            _step = 1;

            if (!CollectPoints())
            {
                _failed = true;
                return;
            }

            _index = startAtNearest ? NearestPoint() : 0;
            Source.PathFailed += OnPathFailed;
            GoToCurrent();
        }

        private bool CollectPoints()
        {
            if (_points == null)
                _points = new List<Vector3>();
            _points.Clear();
            Transform routeTransform = route.Value;
            PatrolRoute patrolRoute = routeTransform != null ? routeTransform.GetComponent<PatrolRoute>() : PatrolRoute.FindNearest(Position);

            if (patrolRoute != null)
            {
                foreach (Transform point in patrolRoute.Points)
                    _points.Add(point.position);
                _loop = patrolRoute.Loop;
                _wait = waitAtPoint.Value >= 0f ? waitAtPoint.Value : patrolRoute.WaitAtPoint;
            }
            else if (routeTransform != null)
            {
                foreach (Transform child in routeTransform)
                    _points.Add(child.position);
                _loop = true;
                _wait = Mathf.Max(0f, waitAtPoint.Value);
            }

            if (_points.Count == 0 && Owner != null)
                Debug.LogWarning($"[Behavior Tree] '{Owner.name}': Patrol has no points. Add a Patrol Route (Demon Incursion/AI/Patrol Route) with child points to the scene.", Owner);

            return Source != null && _points.Count > 0;
        }

        private int NearestPoint()
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _points.Count; i++)
            {
                float distance = (_points[i] - Position).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        private void GoToCurrent()
        {
            if (!Source.SetDestination(_points[_index]))
                StartWait(0.5f);
        }

        private void StartWait(float seconds)
        {
            _waiting = true;
            _waitUntil = TreeTime + seconds;
        }

        public override TaskStatus OnUpdate()
        {
            if (_failed)
                return TaskStatus.Failure;

            if (_waiting)
            {
                if (TreeTime < _waitUntil)
                    return TaskStatus.Running;

                _waiting = false;
                Advance();
                if (laps > 0 && _visited >= laps * Mathf.Max(1, _points.Count))
                    return TaskStatus.Success;
                GoToCurrent();
                return TaskStatus.Running;
            }

            if (!Source.HasDestination || AITaskUtility.FlatDistance(Position, _points[_index]) <= 0.6f)
            {
                Source.Stop();
                _visited++;
                StartWait(_wait);
            }

            return TaskStatus.Running;
        }

        private void Advance()
        {
            int count = _points.Count;
            if (count <= 1)
                return;

            if (_loop)
            {
                _index = (_index + 1) % count;
                return;
            }

            if (_index + _step >= count || _index + _step < 0)
                _step = -_step;
            _index += _step;
        }

        private void OnPathFailed() => StartWait(0.5f);

        public override void OnEnd()
        {
            if (Source != null)
                Source.PathFailed -= OnPathFailed;
            base.OnEnd();
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Walks to random points around where the AI started, pausing between them. Runs until aborted.")]
    public class Wander : MovementTask
    {
        [Tooltip("How far from home to wander, in metres.")]
        public SharedFloat radius = 8f;
        [Tooltip("Wander around the AI's current position instead of where it started.")]
        public bool aroundCurrentPosition = false;
        public SharedFloat minWait = 1f;
        public SharedFloat maxWait = 3f;

        [NonSerialized] private Vector3 _home;
        [NonSerialized] private Vector3 _center;
        [NonSerialized] private bool _waiting;
        [NonSerialized] private float _waitUntil;

        public override string GetSummary() => $"{radius} m";

        public override void OnAwake()
        {
            base.OnAwake();
            if (Owner != null)
                _home = Owner.transform.position;
        }

        public override void OnStart()
        {
            base.OnStart();
            _center = aroundCurrentPosition ? Position : _home;
            _waiting = false;
            if (Source != null)
                Source.PathFailed += OnPathFailed;
            PickPoint();
        }

        public override TaskStatus OnUpdate()
        {
            if (Source == null)
                return TaskStatus.Failure;

            if (_waiting)
            {
                if (TreeTime >= _waitUntil)
                {
                    _waiting = false;
                    PickPoint();
                }

                return TaskStatus.Running;
            }

            if (!Source.HasDestination)
                StartWait(UnityEngine.Random.Range(minWait.Value, Mathf.Max(minWait.Value, maxWait.Value)));

            return TaskStatus.Running;
        }

        private void PickPoint()
        {
            if (Source == null)
                return;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * radius.Value;
                Vector3 candidate = _center + new Vector3(offset.x, 0f, offset.y);
                if (AITaskUtility.SampleNavMesh(candidate, 2f, out Vector3 point) && Source.SetDestination(point))
                    return;
            }

            StartWait(0.5f);
        }

        private void StartWait(float seconds)
        {
            _waiting = true;
            _waitUntil = TreeTime + seconds;
        }

        private void OnPathFailed() => StartWait(0.5f);

        public override void OnEnd()
        {
            if (Source != null)
                Source.PathFailed -= OnPathFailed;
            base.OnEnd();
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Circles around a character at a distance, facing it (good while shooting). Runs until aborted.")]
    public class StrafeAroundTarget : MovementTask
    {
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        public SharedFloat radius = 6f;
        [Tooltip("Degrees to move around the circle per step.")]
        public SharedFloat stepAngle = 40f;
        [Tooltip("Randomly switch direction now and then.")]
        public bool randomDirection = true;

        [NonSerialized] private int _direction = 1;

        public override string GetSummary() => $"{radius} m around {AITaskUtility.Describe(target, targetVariable)}";

        public override void OnStart()
        {
            base.OnStart();
            _direction = UnityEngine.Random.value < 0.5f ? 1 : -1;
        }

        public override TaskStatus OnUpdate()
        {
            if (Source == null)
                return TaskStatus.Failure;

            Character other = AITaskUtility.ResolveTarget(target, targetVariable, Perception, Character);
            if (other == null)
                return TaskStatus.Failure;

            Source.SetAimTarget(other.transform);

            if (Source.HasDestination)
                return TaskStatus.Running;

            if (randomDirection && UnityEngine.Random.value < 0.3f)
                _direction = -_direction;

            Vector3 center = other.transform.position;
            Vector3 offset = Position - center;
            offset.y = 0f;
            if (offset.sqrMagnitude < 0.01f)
                offset = Vector3.forward;

            for (int attempt = 0; attempt < 2; attempt++)
            {
                Vector3 next = center + Quaternion.AngleAxis(stepAngle.Value * _direction, Vector3.up) * offset.normalized * radius.Value;
                if (AITaskUtility.SampleNavMesh(next, 2f, out Vector3 point) && Source.SetDestination(point))
                    return TaskStatus.Running;
                _direction = -_direction;
            }

            return TaskStatus.Running;
        }

        public override void OnEnd()
        {
            if (Source != null)
                Source.ClearAim();
            base.OnEnd();
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Stops moving immediately. Always succeeds.")]
    public class StopMoving : ActionTask
    {
        [NonSerialized] private AINavigator _source;

        public override void OnAwake() => _source = Owner != null ? Owner.GetComponentInParent<AINavigator>() : null;

        public override TaskStatus OnUpdate()
        {
            if (_source != null)
                _source.Stop();
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Turns to face (aim at) a character or point and keeps facing it after this task ends, until Clear Aim. Succeeds.")]
    public class FaceTarget : ActionTask
    {
        public enum Mode { Character, Point }

        public Mode mode = Mode.Character;
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        public SharedVector3 point = new SharedVector3();

        [NonSerialized] private AINavigator _source;
        [NonSerialized] private AIPerception _perception;

        public override string GetSummary() => mode == Mode.Point ? $"point {point}" : AITaskUtility.Describe(target, targetVariable);

        public override void OnAwake()
        {
            _source = Owner != null ? Owner.GetComponentInParent<AINavigator>() : null;
            _perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;
        }

        public override TaskStatus OnUpdate()
        {
            if (_source == null)
                return TaskStatus.Failure;

            if (mode == Mode.Point)
            {
                _source.SetAimPoint(point.Value);
                return TaskStatus.Success;
            }

            Character other = AITaskUtility.ResolveTarget(target, targetVariable, _perception, Character);
            if (other == null)
                return TaskStatus.Failure;

            _source.SetAimTarget(other.transform);
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Stops facing/aiming at anything. Always succeeds.")]
    public class ClearAim : ActionTask
    {
        [NonSerialized] private AINavigator _source;

        public override void OnAwake() => _source = Owner != null ? Owner.GetComponentInParent<AINavigator>() : null;

        public override TaskStatus OnUpdate()
        {
            _source?.ClearAim();
            return TaskStatus.Success;
        }
    }
}
