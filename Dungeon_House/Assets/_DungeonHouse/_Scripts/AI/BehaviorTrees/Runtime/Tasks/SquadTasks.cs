// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2): squads, formations and group movement.
// Design inspired by Opsive's Formations / Movement packs (behaviour reference only; all code written for SazenEngine).
using System;
using DemonIncursion.AI;
using GameCreator.Runtime.Characters;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>Helpers for tasks that work on a squad.</summary>
    public static class SquadUtility
    {
        public static AISquad Join(Task task, SharedString squadName, bool asLeader = false)
        {
            if (task.Character == null)
                return null;

            AISquad squad = AISquad.Get(squadName != null ? squadName.Value : "Squad");
            squad.Join(task.Character, asLeader);
            return squad;
        }
    }

    // ======================================================================
    // Squad basics
    // ======================================================================

    [Serializable]
    [TaskCategory("AI/Squad")]
    [TaskDescription("Joins a squad by name (squads are created automatically). Group tasks join by themselves too; use this to choose the leader. Succeeds.")]
    public class JoinSquad : ActionTask
    {
        public SharedString squad = "Squad";
        [Tooltip("Make this AI the squad's leader.")]
        public SharedBool asLeader = false;

        public override string GetSummary() => asLeader.Value && !asLeader.IsShared ? $"{squad} (leader)" : squad.ToString();

        public override TaskStatus OnUpdate() =>
            SquadUtility.Join(this, squad, asLeader.Value) != null ? TaskStatus.Success : TaskStatus.Failure;
    }

    [Serializable]
    [TaskCategory("AI/Squad")]
    [TaskDescription("Leaves the squad. Succeeds.")]
    public class LeaveSquad : ActionTask
    {
        public SharedString squad = "Squad";

        public override TaskStatus OnUpdate()
        {
            if (Character != null)
                AISquad.Get(squad.Value).Leave(Character);
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Squad")]
    [TaskDescription("Succeeds if this AI leads its squad.")]
    public class IsSquadLeader : ConditionalTask
    {
        public SharedString squad = "Squad";

        public override TaskStatus OnUpdate()
        {
            AISquad squad1 = SquadUtility.Join(this, squad);
            return squad1 != null && squad1.IsLeader(Character) ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("AI/Squad")]
    [TaskDescription("Succeeds if the squad has at least this many members alive.")]
    public class SquadSize : ConditionalTask
    {
        public SharedString squad = "Squad";
        public SharedInt atLeast = 2;
        public SharedInt storeCount = new SharedInt();

        public override string GetSummary() => $"≥ {atLeast}";

        public override TaskStatus OnUpdate()
        {
            int count = AISquad.Get(squad.Value).Count;
            AITaskUtility.Store(storeCount, count);
            return count >= atLeast.Value ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("AI/Squad")]
    [TaskDescription("Shares a target with the whole squad (this AI's perception target if none is given). Succeeds if there is one.")]
    public class ShareTarget : ActionTask
    {
        public SharedString squad = "Squad";
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();

        [NonSerialized] private AIPerception _perception;

        public override void OnAwake() => _perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;

        public override TaskStatus OnUpdate()
        {
            AISquad squad1 = SquadUtility.Join(this, squad);
            Character found = AITaskUtility.ResolveTarget(target, targetVariable, _perception, Character);
            if (squad1 == null || found == null)
                return TaskStatus.Failure;
            squad1.Target = found;
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Squad")]
    [TaskDescription("Succeeds while the squad has a target (shared, or seen/remembered by any member). Good for 'the whole squad reacts when anyone spots the player'.")]
    public class SquadHasTarget : ConditionalTask
    {
        public SharedString squad = "Squad";
        public SharedCharacter storeTarget = new SharedCharacter();

        public override TaskStatus OnUpdate()
        {
            AISquad squad1 = SquadUtility.Join(this, squad);
            Character found = squad1 != null ? squad1.FindTarget() : null;
            if (found == null)
                return TaskStatus.Failure;
            AITaskUtility.Store(storeTarget, found);
            return TaskStatus.Success;
        }
    }

    // ======================================================================
    // Formation
    // ======================================================================

    [Serializable]
    [TaskCategory("AI/Squad")]
    [TaskDescription("Moves the squad in a formation (Column, Row, Line, Grid, Echelon, Wedge, V, Arc, Skirmisher, Swarm, Diamond, Triangle, Square, Circle). " +
                     "Give every member this task; the leader's settings and destination are used. The leader waits for stragglers, followers sprint to catch up. " +
                     "Succeeds for everyone when the leader arrives with the group in shape (or runs forever with Destination None).")]
    public class Formation : MovementTask
    {
        public enum Destination { None, Position, Transform, Character }

        public SharedString squad = "Squad";

        [Header("Shape (leader's settings are used)")]
        public FormationShape shape = FormationShape.Wedge;
        [Tooltip("Metres between members: x = side to side, y = front to back.")]
        public SharedVector2 spacing = new Vector2(2f, 2f);
        [Tooltip("Radius for Arc, Swarm and Circle.")]
        public SharedFloat size = 5f;
        [Tooltip("Members per row for Grid.")]
        public SharedInt columns = 3;
        [Tooltip("Flip to the other side (Line, Echelon) or curve the other way (Arc).")]
        public bool mirror = false;

        [Header("Where to go (leader)")]
        public Destination destination = Destination.Position;
        public SharedVector3 position = new SharedVector3();
        public SharedTransform transformTarget = new SharedTransform();
        public TargetSource character = TargetSource.PerceptionTarget;
        public SharedCharacter characterVariable = new SharedCharacter();
        [Tooltip("The leader stops this close to the destination.")]
        public SharedFloat arriveDistance = 1f;

        [Header("Keeping together")]
        [Tooltip("Followers aim this far ahead of their slot while the leader moves, so they keep up.")]
        public SharedFloat lookAhead = 2f;
        [Tooltip("A member this close to its slot counts as in formation.")]
        public SharedFloat slotTolerance = 1.2f;
        [Tooltip("The leader waits while any member is further than this from its slot.")]
        public SharedFloat waitDistance = 6f;
        [Tooltip("Followers further than this from their slot sprint.")]
        public SharedFloat catchupDistance = 4f;

        [NonSerialized] private AISquad _squad;
        [NonSerialized] private int _orderId;
        [NonSerialized] private float _nextRepath;
        [NonSerialized] private Vector3 _lastGoal;
        [NonSerialized] private bool _paused;

        public override string GetSummary() => $"{shape}" + (destination != Destination.None ? $" → {destination}" : "");

        public override void OnStart()
        {
            base.OnStart();
            _squad = SquadUtility.Join(this, squad);
            _nextRepath = 0f;
            _paused = false;
            _lastGoal = new Vector3(float.MaxValue, 0f, 0f);

            if (_squad != null && _squad.IsLeader(Character))
            {
                ApplyShape();
                _squad.BeginOrder();
            }

            _orderId = _squad != null ? _squad.OrderId : 0;
        }

        private void ApplyShape()
        {
            _squad.Shape = shape;
            _squad.Spacing = spacing.Value;
            _squad.ShapeSize = size.Value;
            _squad.Columns = columns.Value;
            _squad.Mirror = mirror;
        }

        public override TaskStatus OnUpdate()
        {
            if (_squad == null || Source == null)
                return TaskStatus.Failure;

            return _squad.IsLeader(Character) ? UpdateLeader() : UpdateFollower();
        }

        private TaskStatus UpdateLeader()
        {
            // The leader may have just taken over (the old one died)
            if (_squad.OrderId != _orderId || _squad.OrderResult != AISquad.Running)
            {
                ApplyShape();
                _squad.BeginOrder();
                _orderId = _squad.OrderId;
            }

            // Wait for anyone far from their slot
            bool waiting = false;
            bool allInShape = true;
            foreach (Character member in _squad.Members)
            {
                if (member == Character)
                    continue;

                float error = AITaskUtility.FlatDistance(member.transform.position, _squad.SlotPosition(member));
                if (error > waitDistance.Value)
                    waiting = true;
                if (error > slotTolerance.Value)
                    allInShape = false;
            }

            if (waiting != _paused)
            {
                _paused = waiting;
                Source.Pause(waiting);
            }

            if (destination == Destination.None)
                return TaskStatus.Running;

            if (!TryGetDestination(out Vector3 goal))
            {
                _squad.EndOrder(false);
                return TaskStatus.Failure;
            }

            bool arrived = AITaskUtility.FlatDistance(Position, goal) <= arriveDistance.Value;
            if (arrived && allInShape)
            {
                _squad.EndOrder(true);
                return TaskStatus.Success;
            }

            if (!arrived && TreeTime >= _nextRepath && (goal - _lastGoal).sqrMagnitude > 0.25f)
            {
                _nextRepath = TreeTime + 0.3f;
                _lastGoal = goal;
                Source.SetDestination(goal);
            }

            return TaskStatus.Running;
        }

        private TaskStatus UpdateFollower()
        {
            // The leader's order finished: finish with it
            if (_squad.OrderId == _orderId && _squad.OrderResult != AISquad.Running)
                return _squad.OrderResult == AISquad.Succeeded ? TaskStatus.Success : TaskStatus.Failure;
            _orderId = _squad.OrderId;

            Character leader = _squad.Leader;
            if (leader == null)
                return TaskStatus.Failure;

            Vector3 slot = _squad.SlotPosition(Character);
            float error = AITaskUtility.FlatDistance(Position, slot);
            bool leaderMoving = LeaderMoving(leader);

            SetSprint(sprint.Value || error > catchupDistance.Value);

            if (error > slotTolerance.Value * 0.5f || leaderMoving)
            {
                Vector3 goal = leaderMoving ? _squad.SlotPosition(Character, lookAhead.Value) : slot;
                if (TreeTime >= _nextRepath && (goal - _lastGoal).sqrMagnitude > 0.25f)
                {
                    _nextRepath = TreeTime + 0.25f;
                    _lastGoal = goal;
                    Source.SetDestination(goal);
                }

                Source.ClearAim();
            }
            else
            {
                // In place: stop and face the way the leader faces
                if (Source.HasDestination)
                    Source.Stop();
                Source.SetAimPoint(Position + leader.transform.forward * 5f + Vector3.up);
            }

            return TaskStatus.Running;
        }

        private static bool LeaderMoving(Character leader) =>
            leader.Driver != null && Vector3.ProjectOnPlane(leader.Driver.WorldMoveDirection, Vector3.up).sqrMagnitude > 0.25f;

        private bool TryGetDestination(out Vector3 goal)
        {
            goal = Position;
            switch (destination)
            {
                case Destination.Position:
                    goal = position.Value;
                    return true;
                case Destination.Transform:
                    if (transformTarget.Value == null)
                        return false;
                    goal = transformTarget.Value.position;
                    return true;
                case Destination.Character:
                    Character target = AITaskUtility.ResolveTarget(character, characterVariable, Perception, Character);
                    if (target == null)
                        return false;
                    goal = target.transform.position;
                    return true;
            }

            return false;
        }

        public override void OnEnd()
        {
            if (_paused && Source != null)
                Source.Pause(false);
            _paused = false;

            if (_squad != null && _squad.IsLeader(Character) && _squad.OrderResult == AISquad.Running)
                _squad.EndOrder(false);

            if (Source != null)
                Source.ClearAim();
            base.OnEnd();
        }
    }

    // ======================================================================
    // Group movement
    // ======================================================================

    [Serializable]
    [TaskCategory("AI/Squad")]
    [TaskDescription("Follows the squad leader at a distance behind, and steps aside when standing in front of the leader. Runs until aborted.")]
    public class LeaderFollow : MovementTask
    {
        public SharedString squad = "Squad";
        [Tooltip("How far behind the leader to stay.")]
        public SharedFloat distanceBehind = 3f;
        [Tooltip("Members spread sideways by this much so they don't stack up.")]
        public SharedFloat spread = 1.5f;
        [Tooltip("Get out of the way when this close in front of the leader.")]
        public SharedFloat clearAhead = 4f;

        [NonSerialized] private AISquad _squad;
        [NonSerialized] private float _next;

        public override string GetSummary() => $"{distanceBehind} m behind";

        public override void OnStart()
        {
            base.OnStart();
            _squad = SquadUtility.Join(this, squad);
            _next = 0f;
        }

        public override TaskStatus OnUpdate()
        {
            if (_squad == null || Source == null)
                return TaskStatus.Failure;

            Character leader = _squad.Leader;
            if (leader == null || leader == Character)
                return TaskStatus.Running;

            if (TreeTime < _next)
                return TaskStatus.Running;
            _next = TreeTime + 0.3f;

            Vector3 forward = Vector3.ProjectOnPlane(leader.transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            int slot = Mathf.Max(1, _squad.SlotIndex(Character));
            float side = (slot % 2 == 1 ? 1f : -1f) * ((slot + 1) / 2) * spread.Value;

            Vector3 toMe = Position - leader.transform.position;
            bool inTheWay = Vector3.Dot(toMe, forward) > 0f && toMe.magnitude < clearAhead.Value && Mathf.Abs(Vector3.Dot(toMe, right)) < 1.5f;

            Vector3 goal = inTheWay
                ? Position + right * (Vector3.Dot(toMe, right) >= 0f ? 2.5f : -2.5f)
                : leader.transform.position - forward * distanceBehind.Value + right * side;

            if (AITaskUtility.FlatDistance(Position, goal) > 0.75f && AITaskUtility.SampleNavMesh(goal, 2f, out Vector3 point))
                Source.SetDestination(point);

            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Squad")]
    [TaskDescription("The squad lines up in single file: the leader heads to the destination and everyone follows the member in front. " +
                     "Succeeds for everyone when the leader arrives.")]
    public class Queue : MovementTask
    {
        public SharedString squad = "Squad";
        public SharedVector3 destination = new SharedVector3();
        public SharedTransform destinationTransform = new SharedTransform();
        [Tooltip("Metres between members in the queue.")]
        public SharedFloat spacing = 1.8f;
        public SharedFloat arriveDistance = 1f;

        [NonSerialized] private AISquad _squad;
        [NonSerialized] private int _orderId;
        [NonSerialized] private float _next;

        public override void OnStart()
        {
            base.OnStart();
            _squad = SquadUtility.Join(this, squad);
            if (_squad != null && _squad.IsLeader(Character))
                _squad.BeginOrder();
            _orderId = _squad != null ? _squad.OrderId : 0;
            _next = 0f;
        }

        public override TaskStatus OnUpdate()
        {
            if (_squad == null || Source == null)
                return TaskStatus.Failure;

            if (_squad.IsLeader(Character))
            {
                Vector3 goal = destinationTransform.Value != null ? destinationTransform.Value.position : destination.Value;
                if (AITaskUtility.FlatDistance(Position, goal) <= arriveDistance.Value)
                {
                    _squad.EndOrder(true);
                    return TaskStatus.Success;
                }

                if (!Source.HasDestination)
                    Source.SetDestination(goal);
                return TaskStatus.Running;
            }

            if (_squad.OrderId == _orderId && _squad.OrderResult != AISquad.Running)
                return _squad.OrderResult == AISquad.Succeeded ? TaskStatus.Success : TaskStatus.Failure;
            _orderId = _squad.OrderId;

            if (TreeTime < _next)
                return TaskStatus.Running;
            _next = TreeTime + 0.25f;

            int slot = _squad.SlotIndex(Character);
            Character ahead = _squad.MemberAtSlot(slot - 1);
            if (ahead == null)
                return TaskStatus.Running;

            Vector3 back = -Vector3.ProjectOnPlane(ahead.transform.forward, Vector3.up).normalized;
            Vector3 spot = ahead.transform.position + back * spacing.Value;
            if (AITaskUtility.FlatDistance(Position, spot) > 0.5f)
                Source.SetDestination(spot);
            else if (Source.HasDestination)
                Source.Stop();

            return TaskStatus.Running;
        }

        public override void OnEnd()
        {
            if (_squad != null && _squad.IsLeader(Character) && _squad.OrderResult == AISquad.Running)
                _squad.EndOrder(false);
            base.OnEnd();
        }
    }

    [Serializable]
    [TaskCategory("AI/Squad")]
    [TaskDescription("Moves with the squad like a flock of birds: keep apart (separation), head the same way (alignment), stay together (cohesion), " +
                     "optionally toward a goal. Runs until aborted.")]
    public class Flock : MovementTask
    {
        public SharedString squad = "Squad";
        [Tooltip("Members within this distance count as neighbours.")]
        public SharedFloat neighbourRadius = 8f;
        public SharedFloat separation = 1.5f;
        public SharedFloat alignment = 1f;
        public SharedFloat cohesion = 1f;
        [Tooltip("Optional goal everyone drifts toward (leave unset for free roaming).")]
        public SharedTransform goal = new SharedTransform();
        public SharedFloat goalWeight = 1f;
        [Tooltip("How far ahead each step's destination is.")]
        public SharedFloat stepDistance = 4f;

        [NonSerialized] private AISquad _squad;
        [NonSerialized] private float _next;
        [NonSerialized] private Vector3 _wander;

        public override void OnStart()
        {
            base.OnStart();
            _squad = SquadUtility.Join(this, squad);
            _next = 0f;
            Vector2 random = UnityEngine.Random.insideUnitCircle.normalized;
            _wander = new Vector3(random.x, 0f, random.y);
        }

        public override TaskStatus OnUpdate()
        {
            if (_squad == null || Source == null)
                return TaskStatus.Failure;

            if (TreeTime < _next)
                return TaskStatus.Running;
            _next = TreeTime + 0.3f;

            Vector3 self = Position;
            Vector3 push = Vector3.zero;
            Vector3 heading = Vector3.zero;
            Vector3 center = Vector3.zero;
            int neighbours = 0;
            float radius = neighbourRadius.Value;

            foreach (Character member in _squad.Members)
            {
                if (member == Character)
                    continue;

                Vector3 offset = member.transform.position - self;
                offset.y = 0f;
                float distance = offset.magnitude;
                if (distance > radius || distance < 0.01f)
                    continue;

                neighbours++;
                center += member.transform.position;
                heading += Vector3.ProjectOnPlane(member.transform.forward, Vector3.up);
                push -= offset / (distance * distance);
            }

            Vector3 direction = _wander * 0.3f;
            if (neighbours > 0)
            {
                center /= neighbours;
                Vector3 toCenter = Vector3.ProjectOnPlane(center - self, Vector3.up);
                direction += push.normalized * separation.Value + heading.normalized * alignment.Value + toCenter.normalized * cohesion.Value;
            }

            if (goal.Value != null)
                direction += Vector3.ProjectOnPlane(goal.Value.position - self, Vector3.up).normalized * goalWeight.Value;

            if (direction.sqrMagnitude < 0.01f)
                direction = _wander;

            Vector3 target = self + direction.normalized * stepDistance.Value;
            if (AITaskUtility.SampleNavMesh(target, 2f, out Vector3 point))
                Source.SetDestination(point);
            else
                _wander = -_wander;

            return TaskStatus.Running;
        }
    }
}
