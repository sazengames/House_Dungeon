// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2): extra single-AI movement and sensing tasks.
// Design inspired by Opsive's Movement pack (behaviour reference only; all code written for SazenEngine).
using System;
using DemonIncursion.AI;
using GameCreator.Runtime.Characters;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Turns to face a character, object or point and succeeds once facing it (within the angle). Keeps facing afterwards unless Clear Aim On End.")]
    public class RotateTowards : MovementTask
    {
        public enum Mode { Character, Transform, Point }

        public Mode mode = Mode.Character;
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        public SharedTransform transformTarget = new SharedTransform();
        public SharedVector3 point = new SharedVector3();
        [Tooltip("Succeed when facing within this many degrees.")]
        public SharedFloat angle = 10f;
        public SharedFloat timeout = 3f;
        public bool clearAimOnEnd = false;

        [NonSerialized] private float _giveUp;

        public override string GetSummary() => $"{mode}, {angle}°";

        public override void OnStart()
        {
            base.OnStart();
            _giveUp = TreeTime + timeout.Value;
            Source?.Stop();
        }

        public override TaskStatus OnUpdate()
        {
            if (Source == null || !TryGetPoint(out Vector3 look))
                return TaskStatus.Failure;

            Source.SetAimPoint(look);
            Vector3 to = Vector3.ProjectOnPlane(look - Position, Vector3.up);
            if (to.sqrMagnitude < 0.01f || Vector3.Angle(Owner.transform.forward, to) <= angle.Value)
                return TaskStatus.Success;

            return TreeTime > _giveUp ? TaskStatus.Failure : TaskStatus.Running;
        }

        private bool TryGetPoint(out Vector3 look)
        {
            look = Vector3.zero;
            switch (mode)
            {
                case Mode.Transform:
                    if (transformTarget.Value == null)
                        return false;
                    look = transformTarget.Value.position + Vector3.up;
                    return true;
                case Mode.Point:
                    look = point.Value;
                    return true;
                default:
                    Character other = AITaskUtility.ResolveTarget(target, targetVariable, Perception, Character);
                    if (other == null)
                        return false;
                    look = other.transform.position + Vector3.up;
                    return true;
            }
        }

        public override void OnEnd()
        {
            bool keep = !clearAimOnEnd;
            // MovementTask.OnEnd stops movement; keep the aim unless asked to clear it
            base.OnEnd();
            if (!keep && Source != null)
                Source.ClearAim();
        }
    }

    /// <summary>Base for chasing / evading with prediction of where the target is heading.</summary>
    [Serializable]
    public abstract class PredictiveMovementTask : MovementTask
    {
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        [Tooltip("Seconds of the target's movement to predict ahead.")]
        public SharedFloat predictTime = 1f;

        [NonSerialized] protected float NextDecision;

        protected Character CurrentTarget => AITaskUtility.ResolveTarget(target, targetVariable, Perception, Character);

        /// <summary>Where the target will be in Predict Time, if it keeps its current velocity.</summary>
        protected Vector3 Predicted(Character other)
        {
            Vector3 velocity = other.Driver != null ? Vector3.ProjectOnPlane(other.Driver.WorldMoveDirection, Vector3.up) : Vector3.zero;
            return other.transform.position + velocity * Mathf.Max(0f, predictTime.Value);
        }

        public override void OnStart()
        {
            base.OnStart();
            NextDecision = 0f;
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Chases a character by heading to where it's going to be (not where it is). Succeeds when within Arrive Distance.")]
    public class Pursue : PredictiveMovementTask
    {
        public SharedFloat arriveDistance = 2f;

        public override string GetSummary() => $"{AITaskUtility.Describe(target, targetVariable)}, predict {predictTime} s";

        public override TaskStatus OnUpdate()
        {
            Character other = CurrentTarget;
            if (Source == null || other == null)
                return TaskStatus.Failure;

            if (AITaskUtility.FlatDistance(Position, other.transform.position) <= arriveDistance.Value)
                return TaskStatus.Success;

            if (TreeTime >= NextDecision)
            {
                NextDecision = TreeTime + 0.25f;
                // Predict less when close, so we don't overshoot
                Vector3 goal = Predicted(other);
                float distance = AITaskUtility.FlatDistance(Position, other.transform.position);
                goal = Vector3.Lerp(other.transform.position, goal, Mathf.Clamp01(distance / 10f));
                if (AITaskUtility.SampleNavMesh(goal, 3f, out Vector3 point))
                    Source.SetDestination(point);
            }

            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Runs away from where a character is going to be (not just where it is). Succeeds when Safe Distance away.")]
    public class Evade : PredictiveMovementTask
    {
        public SharedFloat safeDistance = 12f;
        public SharedFloat stepDistance = 6f;

        private static readonly float[] Angles = { 0f, 35f, -35f, 70f, -70f, 110f, -110f };

        public override TaskStatus OnUpdate()
        {
            Character other = CurrentTarget;
            if (Source == null || other == null)
                return TaskStatus.Failure;

            if (AITaskUtility.FlatDistance(Position, other.transform.position) >= safeDistance.Value)
                return TaskStatus.Success;

            if (TreeTime < NextDecision && Source.HasDestination)
                return TaskStatus.Running;
            NextDecision = TreeTime + 0.4f;

            Vector3 threat = Predicted(other);
            Vector3 away = Vector3.ProjectOnPlane(Position - threat, Vector3.up);
            if (away.sqrMagnitude < 0.01f)
                away = -Owner.transform.forward;
            away.Normalize();

            foreach (float angle in Angles)
            {
                Vector3 candidate = Position + Quaternion.AngleAxis(angle, Vector3.up) * away * stepDistance.Value;
                if (AITaskUtility.SampleNavMesh(candidate, 2f, out Vector3 point) && Source.SetDestination(point))
                    return TaskStatus.Running;
            }

            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Finds a spot behind a wall or obstacle that hides it from a character, goes there, and optionally faces the threat. " +
                     "Fails if there's no cover within Search Radius.")]
    public class TakeCover : MovementTask
    {
        public TargetSource threat = TargetSource.PerceptionTarget;
        public SharedCharacter threatVariable = new SharedCharacter();
        [Tooltip("How far to look for cover.")]
        public SharedFloat searchRadius = 12f;
        [Tooltip("Directions checked around the AI.")]
        public SharedInt samples = 16;
        [Tooltip("How far from the obstacle's surface to stand.")]
        public SharedFloat wallOffset = 0.8f;
        [Tooltip("Layers that count as cover.")]
        public LayerMask coverLayers = ~0;
        public bool faceThreatWhenThere = true;

        [NonSerialized] private Vector3 _spot;
        [NonSerialized] private bool _found;

        public override string GetSummary() => $"from {AITaskUtility.Describe(threat, threatVariable)}, {searchRadius} m";

        public override void OnStart()
        {
            base.OnStart();
            Character other = AITaskUtility.ResolveTarget(threat, threatVariable, Perception, Character);
            _found = other != null && FindCover(other, out _spot);
            if (_found && !Source.SetDestination(_spot))
                _found = false;
        }

        public override TaskStatus OnUpdate()
        {
            if (!_found || Source == null)
                return TaskStatus.Failure;

            if (AITaskUtility.FlatDistance(Position, _spot) <= 0.7f || !Source.HasDestination)
            {
                Character other = AITaskUtility.ResolveTarget(threat, threatVariable, Perception, Character);
                if (faceThreatWhenThere && other != null)
                    Source.SetAimTarget(other.transform);
                return TaskStatus.Success;
            }

            return TaskStatus.Running;
        }

        private bool FindCover(Character other, out Vector3 best)
        {
            best = Position;
            float bestScore = float.MaxValue;
            Vector3 eye = Vector3.up * 1.2f;
            Vector3 threatEye = other.transform.position + Vector3.up * 1.5f;
            int count = Mathf.Max(4, samples.Value);

            for (int i = 0; i < count; i++)
            {
                Vector3 direction = Quaternion.AngleAxis(360f * i / count, Vector3.up) * Vector3.forward;
                if (!Physics.Raycast(Position + eye, direction, out RaycastHit hit, searchRadius.Value, coverLayers, QueryTriggerInteraction.Ignore))
                    continue;
                if (hit.transform.IsChildOf(Owner.transform) || hit.transform.GetComponentInParent<Character>() != null)
                    continue;

                // Stand on the far side of the hit point from the threat (in front of the surface we hit)
                Vector3 candidate = hit.point + hit.normal * wallOffset.Value;
                candidate.y = Position.y;
                if (!AITaskUtility.SampleNavMesh(candidate, 1.5f, out Vector3 onMesh))
                    continue;

                // Hidden if something blocks the line from the threat to the spot
                Vector3 spotEye = onMesh + eye;
                Vector3 toSpot = spotEye - threatEye;
                bool hidden = Physics.Raycast(threatEye, toSpot.normalized, out RaycastHit block, toSpot.magnitude - 0.3f, coverLayers, QueryTriggerInteraction.Ignore) &&
                              block.transform.GetComponentInParent<Character>() == null;
                if (!hidden)
                    continue;

                float score = (onMesh - Position).sqrMagnitude;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = onMesh;
                }
            }

            return bestScore < float.MaxValue;
        }
    }

    [Serializable]
    [TaskCategory("AI/Movement")]
    [TaskDescription("Searches an area: wanders around a centre (the last known position, the last noise, or here) until the AI sees a target. " +
                     "Succeeds when one is seen, fails when Search Time runs out.")]
    public class Search : MovementTask
    {
        public enum Around { LastKnownPosition, LastNoise, Here }

        public Around around = Around.LastKnownPosition;
        public SharedFloat radius = 8f;
        public SharedFloat searchTime = 15f;
        public SharedFloat lookAroundTime = 1.5f;

        [NonSerialized] private Vector3 _center;
        [NonSerialized] private float _endTime;
        [NonSerialized] private float _waitUntil;
        [NonSerialized] private bool _waiting;

        public override string GetSummary() => $"{around}, {radius} m, {searchTime} s";

        public override void OnStart()
        {
            base.OnStart();
            _endTime = TreeTime + searchTime.Value;
            _waiting = false;
            _center = Position;
            if (Perception != null)
            {
                if (around == Around.LastKnownPosition && Perception.HasTarget)
                    _center = Perception.LastKnownPosition;
                else if (around == Around.LastNoise && Perception.HasHeardNoise)
                    _center = Perception.NoisePosition;
            }

            PickPoint();
        }

        public override TaskStatus OnUpdate()
        {
            if (Source == null || Perception == null)
                return TaskStatus.Failure;

            if (Perception.CanSeeTarget)
                return TaskStatus.Success;

            if (TreeTime >= _endTime)
                return TaskStatus.Failure;

            if (_waiting)
            {
                // Look around while paused
                float t = (TreeTime * 90f) % 360f;
                Source.SetAimPoint(Position + Quaternion.AngleAxis(t, Vector3.up) * Vector3.forward * 5f + Vector3.up);
                if (TreeTime >= _waitUntil)
                {
                    _waiting = false;
                    Source.ClearAim();
                    PickPoint();
                }

                return TaskStatus.Running;
            }

            if (!Source.HasDestination)
            {
                _waiting = true;
                _waitUntil = TreeTime + lookAroundTime.Value;
            }

            return TaskStatus.Running;
        }

        private void PickPoint()
        {
            if (Source == null)
                return;

            for (int i = 0; i < 4; i++)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * radius.Value;
                if (AITaskUtility.SampleNavMesh(_center + new Vector3(offset.x, 0f, offset.y), 2f, out Vector3 point) && Source.SetDestination(point))
                    return;
            }

            _waiting = true;
            _waitUntil = TreeTime + 0.5f;
        }

        public override void OnEnd()
        {
            Source?.ClearAim();
            base.OnEnd();
        }
    }

    [Serializable]
    [TaskCategory("AI/Perception")]
    [TaskDescription("Succeeds if the AI can see an object (in its view cone and not behind a wall), e.g. an alarm button or a dropped item. Can store the object.")]
    public class CanSeeObject : ConditionalTask
    {
        public SharedTransform target = new SharedTransform();
        [Tooltip("Or: the nearest object with this tag (leave Target empty).")]
        public SharedString tag = "";
        public SharedTransform storeObject = new SharedTransform();

        [NonSerialized] private AIPerception _perception;

        public override string GetSummary() => target.IsShared || target.Value != null ? target.ToString() : $"tag {tag}";

        public override void OnAwake() => _perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;

        public override TaskStatus OnUpdate()
        {
            if (_perception == null)
                return TaskStatus.Failure;

            Transform found = target.Value;
            if (found == null && !string.IsNullOrEmpty(tag.Value))
            {
                GameObject[] tagged;
                try
                {
                    tagged = GameObject.FindGameObjectsWithTag(tag.Value);
                }
                catch (UnityException)
                {
                    return TaskStatus.Failure;
                }

                float best = float.MaxValue;
                foreach (GameObject candidate in tagged)
                {
                    float distance = (candidate.transform.position - Owner.transform.position).sqrMagnitude;
                    if (distance < best && Visible(candidate.transform))
                    {
                        best = distance;
                        found = candidate.transform;
                    }
                }

                if (found == null)
                    return TaskStatus.Failure;
            }
            else if (found == null || !Visible(found))
            {
                return TaskStatus.Failure;
            }

            AITaskUtility.Store(storeObject, found);
            return TaskStatus.Success;
        }

        private bool Visible(Transform other)
        {
            Vector3 eye = _perception.EyePosition;
            Vector3 point = other.position + Vector3.up * 0.5f;
            Vector3 to = point - eye;
            if (to.magnitude > _perception.ViewDistance)
                return false;

            Vector3 flat = Vector3.ProjectOnPlane(to, Vector3.up);
            if (_perception.ViewAngle < 360f && Vector3.Angle(Vector3.ProjectOnPlane(Owner.transform.forward, Vector3.up), flat) > _perception.ViewAngle * 0.5f)
                return false;

            return _perception.HasLineOfSight(eye, point, other);
        }
    }
}
