// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2): squad tactics (attack together, flank, surround, ambush...).
// Design inspired by Opsive's Tactical pack (behaviour reference only; all code written for SazenEngine).
// Every member of the squad runs the same task; the squad (AISquad) shares the target and who is in position.
// Attacking uses the character's weapons like a player would (aim + Fire / Reload buttons).
using System;
using DemonIncursion.AI;
using GameCreator.Runtime.Characters;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>Base for squad tactics: target sharing, moving, and attacking with the held weapon.</summary>
    [Serializable]
    public abstract class TacticalTask : MovementTask
    {
        public SharedString squad = "Squad";
        [Tooltip("Where the target comes from: the squad's shared target (filled from any member's perception), or a variable.")]
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        [Tooltip("Shooting distance: the AI moves until it's this close (and has a clear shot).")]
        public SharedFloat attackDistance = 10f;
        [Tooltip("Random aim error at the target, in metres.")]
        public SharedFloat aimSpread = 0.5f;
        public bool requireLineOfFire = true;

        [NonSerialized] protected AISquad Squad;
        [NonSerialized] protected AIWeapons Weapons;
        [NonSerialized] private bool _holdingTrigger;
        [NonSerialized] private Vector3 _spread;
        [NonSerialized] private float _nextSpread;
        [NonSerialized] protected float NextMove;

        public override void OnAwake()
        {
            base.OnAwake();
            Weapons = Character != null ? AIWeapons.Of(Character) : null;
        }

        public override void OnStart()
        {
            base.OnStart();
            Squad = SquadUtility.Join(this, squad);
            NextMove = 0f;
            _holdingTrigger = false;
        }

        /// <summary>The squad's target (shared), or this AI's own choice when Target isn't Perception Target.</summary>
        protected Character GetTarget()
        {
            if (target != TargetSource.PerceptionTarget)
                return AITaskUtility.ResolveTarget(target, targetVariable, Perception, Character);

            Character found = Squad != null ? Squad.FindTarget() : null;
            if (found == null && Perception != null && Perception.Target != null)
            {
                found = Perception.Target;
                if (Squad != null)
                    Squad.Target = found;
            }

            return found;
        }

        protected float DistanceTo(Character other) => AITaskUtility.FlatDistance(Position, other.transform.position);

        /// <summary>True if shooting from here would hit the target.</summary>
        protected bool HasShot(Character other) => AICombatUtility.HasLineOfFire(this, Perception, Weapons, other);

        /// <summary>Aims and pulls the trigger (or reloads). Returns false if there's no weapon.</summary>
        protected bool AttackTick(Character other)
        {
            AIWeapon weapon = Weapons != null ? Weapons.CurrentWeapon : null;
            if (Source == null || weapon == null || other == null)
                return false;

            if (TreeTime >= _nextSpread)
            {
                _nextSpread = TreeTime + 0.25f;
                Vector2 random = UnityEngine.Random.insideUnitCircle * Mathf.Max(0f, aimSpread.Value);
                _spread = new Vector3(random.x, 0f, random.y);
            }

            Source.SetAimPoint(other.transform.position + Vector3.up * 1.1f + _spread);
            Source.SetAiming(true);

            if (!weapon.HasAmmoForShot)
            {
                ReleaseTrigger();
                if (!weapon.IsReloading && weapon.CanReload)
                    Source.TapButton(IntentButton.Reload);
                return true;
            }

            if (requireLineOfFire && !HasShot(other))
            {
                ReleaseTrigger();
                return true;
            }

            if (weapon.Mode == TriggerMode.Automatic)
            {
                if (!_holdingTrigger)
                {
                    Source.PressButton(IntentButton.Fire1);
                    _holdingTrigger = true;
                }
            }
            else
            {
                Source.TapButton(IntentButton.Fire1);
            }

            return true;
        }

        protected void ReleaseTrigger()
        {
            if (_holdingTrigger && Source != null)
                Source.ReleaseButton(IntentButton.Fire1);
            _holdingTrigger = false;
        }

        protected void StopAttacking()
        {
            ReleaseTrigger();
            if (Source != null)
            {
                Source.SetAiming(false);
                Source.ClearAim();
            }
        }

        /// <summary>Moves toward a point now and then (no re-path spam). Returns true if close.</summary>
        protected bool MoveNear(Vector3 point, float closeEnough)
        {
            if (AITaskUtility.FlatDistance(Position, point) <= closeEnough)
            {
                if (Source.HasDestination)
                    Source.Stop();
                return true;
            }

            if (TreeTime >= NextMove || !Source.HasDestination)
            {
                NextMove = TreeTime + 0.4f;
                if (AITaskUtility.SampleNavMesh(point, 3f, out Vector3 onMesh))
                    Source.SetDestination(onMesh);
            }

            return false;
        }

        /// <summary>Standard fight: close in to Attack Distance with a clear shot, then shoot.</summary>
        protected void Engage(Character other)
        {
            bool inRange = DistanceTo(other) <= attackDistance.Value && (!requireLineOfFire || HasShot(other));
            if (inRange)
            {
                if (Source.HasDestination)
                    Source.Stop();
            }
            else
            {
                MoveNear(other.transform.position, attackDistance.Value * 0.8f);
            }

            AttackTick(other);
        }

        public override void OnEnd()
        {
            StopAttacking();
            if (Squad != null && Character != null)
                Squad.SetReady(Character, false);
            base.OnEnd();
        }

        public override void OnPause(bool paused)
        {
            base.OnPause(paused);
            if (paused)
                ReleaseTrigger();
        }
    }

    // ======================================================================
    // Attacks
    // ======================================================================

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("The squad attacks its shared target: each member closes to Attack Distance with a clear shot and fires. Succeeds when the target is dead, fails if there's none.")]
    public class Attack : TacticalTask
    {
        public override string GetSummary() => $"within {attackDistance} m";

        public override TaskStatus OnUpdate()
        {
            Character other = GetTarget();
            if (other == null)
                return TaskStatus.Failure;
            if (!AICache.IsAlive(other))
                return TaskStatus.Success;

            Engage(other);
            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Sprints straight at the target without shooting, then fights once within Attack Distance. Succeeds when the target is dead.")]
    public class Charge : TacticalTask
    {
        [NonSerialized] private bool _charging;

        public override void OnStart()
        {
            base.OnStart();
            _charging = true;
            SetSprint(true);
        }

        public override TaskStatus OnUpdate()
        {
            Character other = GetTarget();
            if (other == null)
                return TaskStatus.Failure;
            if (!AICache.IsAlive(other))
                return TaskStatus.Success;

            if (_charging)
            {
                Source.SetAimTarget(other.transform);
                if (MoveNear(other.transform.position, attackDistance.Value * 0.6f))
                {
                    _charging = false;
                    SetSprint(sprint.Value);
                }

                return TaskStatus.Running;
            }

            Engage(other);
            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Walks toward the target while shooting, stopping at Stop Distance (and keeps shooting). Succeeds when the target is dead.")]
    public class MarchingFire : TacticalTask
    {
        public SharedFloat stopDistance = 4f;

        public override TaskStatus OnUpdate()
        {
            Character other = GetTarget();
            if (other == null)
                return TaskStatus.Failure;
            if (!AICache.IsAlive(other))
                return TaskStatus.Success;

            MoveNear(other.transform.position, stopDistance.Value);
            if (DistanceTo(other) <= attackDistance.Value)
                AttackTick(other);
            else
                ReleaseTrigger();

            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Splits the squad in two: half goes around the left of the target, half around the right. Everyone attacks once all are in position (or after Max Wait). Succeeds when the target is dead.")]
    public class Flank : TacticalTask
    {
        [Tooltip("How far to the side of the target the flank positions are.")]
        public SharedFloat flankDistance = 8f;
        [Tooltip("Attack anyway after this many seconds, even if not everyone is in position.")]
        public SharedFloat maxWait = 6f;

        [NonSerialized] private float _startTime;
        [NonSerialized] private Vector3 _approach;

        public override void OnStart()
        {
            base.OnStart();
            _startTime = TreeTime;
            Character other = GetTarget();
            _approach = other != null && Squad != null ? Vector3.ProjectOnPlane(other.transform.position - Squad.Center, Vector3.up).normalized : Owner.transform.forward;
        }

        public override TaskStatus OnUpdate()
        {
            Character other = GetTarget();
            if (other == null || Squad == null)
                return TaskStatus.Failure;
            if (!AICache.IsAlive(other))
                return TaskStatus.Success;

            bool go = Squad.AllReady || TreeTime - _startTime > maxWait.Value;
            if (go)
            {
                Engage(other);
                return TaskStatus.Running;
            }

            // Left or right by slot; spread a little along the approach line
            int slot = Mathf.Max(0, Squad.SlotIndex(Character));
            float side = slot % 2 == 0 ? -1f : 1f;
            Vector3 right = Vector3.Cross(Vector3.up, _approach);
            Vector3 spot = other.transform.position + right * side * flankDistance.Value - _approach * (slot / 2) * 1.5f;

            Squad.SetReady(Character, MoveNear(spot, 1.2f));
            Source.SetAimTarget(other.transform);
            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Members spread out on a circle around the target and attack together once everyone is in position (or after Max Wait). Succeeds when the target is dead.")]
    public class Surround : TacticalTask
    {
        public SharedFloat radius = 7f;
        public SharedFloat maxWait = 8f;

        [NonSerialized] private float _startTime;

        public override void OnStart()
        {
            base.OnStart();
            _startTime = TreeTime;
        }

        public override TaskStatus OnUpdate()
        {
            Character other = GetTarget();
            if (other == null || Squad == null)
                return TaskStatus.Failure;
            if (!AICache.IsAlive(other))
                return TaskStatus.Success;

            int count = Mathf.Max(1, Squad.Count);
            int slot = Mathf.Max(0, Squad.SlotIndex(Character));
            float angle = slot * 360f / count;
            Vector3 spot = other.transform.position + Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward * radius.Value;

            bool inPlace = MoveNear(spot, 1.5f);
            Squad.SetReady(Character, inPlace);

            if (Squad.AllReady || TreeTime - _startTime > maxWait.Value)
                AttackTick(other);
            else
                Source.SetAimTarget(other.transform);

            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Waits hidden in place until the target comes within Trigger Distance of any squad member, then the whole squad attacks. Succeeds when the target is dead.")]
    public class Ambush : TacticalTask
    {
        public SharedFloat triggerDistance = 8f;

        public override TaskStatus OnUpdate()
        {
            Character other = GetTarget();
            if (Squad == null)
                return TaskStatus.Failure;

            string key = "Ambush";
            if (Squad.GetValue(key) == 0)
            {
                // Nobody fires until someone is close enough (or the squad was attacked)
                if (other != null)
                {
                    foreach (Character member in Squad.Members)
                    {
                        if (AITaskUtility.FlatDistance(member.transform.position, other.transform.position) <= triggerDistance.Value)
                        {
                            Squad.SetValue(key, 1);
                            break;
                        }
                    }
                }

                if (Source.HasDestination)
                    Source.Stop();
                return TaskStatus.Running;
            }

            if (other == null)
                return TaskStatus.Running;
            if (!AICache.IsAlive(other))
            {
                Squad.SetValue(key, 0);
                return TaskStatus.Success;
            }

            Engage(other);
            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Shoots for a while, then moves to a new nearby spot (with a clear shot if possible), and repeats. Succeeds when the target is dead.")]
    public class ShootAndScoot : TacticalTask
    {
        public SharedFloat shootTime = 2f;
        [Tooltip("How far each move goes.")]
        public SharedFloat scootDistance = 5f;

        [NonSerialized] private bool _moving;
        [NonSerialized] private float _phaseEnd;
        [NonSerialized] private Vector3 _spot;

        public override void OnStart()
        {
            base.OnStart();
            _moving = false;
            _phaseEnd = TreeTime + shootTime.Value;
        }

        public override TaskStatus OnUpdate()
        {
            Character other = GetTarget();
            if (other == null)
                return TaskStatus.Failure;
            if (!AICache.IsAlive(other))
                return TaskStatus.Success;

            if (!_moving)
            {
                Engage(other);
                if (TreeTime >= _phaseEnd && DistanceTo(other) <= attackDistance.Value)
                {
                    _moving = true;
                    ReleaseTrigger();
                    _spot = PickSpot(other);
                    _phaseEnd = TreeTime + 4f;
                }

                return TaskStatus.Running;
            }

            Source.SetAimTarget(other.transform);
            if (MoveNear(_spot, 1f) || TreeTime >= _phaseEnd)
            {
                _moving = false;
                _phaseEnd = TreeTime + shootTime.Value;
            }

            return TaskStatus.Running;
        }

        private Vector3 PickSpot(Character other)
        {
            Vector3 toTarget = Vector3.ProjectOnPlane(other.transform.position - Position, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, toTarget);
            for (int i = 0; i < 6; i++)
            {
                float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                Vector3 candidate = Position + right * side * scootDistance.Value + toTarget * UnityEngine.Random.Range(-1.5f, 1.5f);
                if (!AITaskUtility.SampleNavMesh(candidate, 2f, out Vector3 point))
                    continue;
                if (AITaskUtility.FlatDistance(point, other.transform.position) <= attackDistance.Value)
                    return point;
            }

            return Position;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Bounding overwatch: the squad splits in two; one half advances toward the target while the other covers it by shooting, then they swap. " +
                     "Once within Attack Distance everyone fights. Succeeds when the target is dead.")]
    public class Leapfrog : TacticalTask
    {
        [Tooltip("How far each bound moves forward.")]
        public SharedFloat boundDistance = 6f;

        [NonSerialized] private Vector3 _boundSpot;
        [NonSerialized] private int _boundPhase = -1;

        public override TaskStatus OnUpdate()
        {
            Character other = GetTarget();
            if (other == null || Squad == null)
                return TaskStatus.Failure;
            if (!AICache.IsAlive(other))
                return TaskStatus.Success;

            if (DistanceTo(other) <= attackDistance.Value)
            {
                Engage(other);
                return TaskStatus.Running;
            }

            const string key = "LeapfrogPhase";
            int phase = Squad.GetValue(key);
            int group = Mathf.Max(0, Squad.SlotIndex(Character)) % 2;
            bool myTurn = phase % 2 == group;

            if (!myTurn)
            {
                // Cover: stay and shoot (if there's a shot)
                if (Source.HasDestination)
                    Source.Stop();
                Squad.SetReady(Character, true);
                AttackTick(other);
                return TaskStatus.Running;
            }

            ReleaseTrigger();
            if (_boundPhase != phase)
            {
                _boundPhase = phase;
                Vector3 toward = Vector3.ProjectOnPlane(other.transform.position - Position, Vector3.up).normalized;
                _boundSpot = Position + toward * boundDistance.Value;
                Squad.SetReady(Character, false);
            }

            bool arrived = MoveNear(_boundSpot, 1.2f);
            Source.SetAimTarget(other.transform);
            Squad.SetReady(Character, arrived);

            // When every member is "ready" (movers arrived, coverers covering), the other half moves
            if (arrived && Squad.AllReady)
                Squad.SetValue(key, phase + 1);

            return TaskStatus.Running;
        }
    }

    // ======================================================================
    // Holding ground
    // ======================================================================

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Guards an object or point: attacks targets that come within Defend Radius, never chasing further than Chase Radius, and goes back when it's clear. Runs until aborted.")]
    public class Defend : TacticalTask
    {
        [Tooltip("What to defend. Empty = where the AI was when the task started.")]
        public SharedTransform defendObject = new SharedTransform();
        public SharedFloat defendRadius = 10f;
        public SharedFloat chaseRadius = 15f;

        [NonSerialized] private Vector3 _home;

        public override string GetSummary() => $"{defendRadius} m";

        public override void OnStart()
        {
            base.OnStart();
            _home = Position;
        }

        public override TaskStatus OnUpdate()
        {
            Vector3 center = defendObject.Value != null ? defendObject.Value.position : _home;
            Character other = GetTarget();

            bool threat = other != null && AITaskUtility.FlatDistance(other.transform.position, center) <= defendRadius.Value;
            if (threat)
            {
                if (AITaskUtility.FlatDistance(Position, center) > chaseRadius.Value)
                {
                    // Too far from what we defend: back off while shooting
                    MoveNear(center, 1f);
                    AttackTick(other);
                }
                else
                {
                    Engage(other);
                }

                return TaskStatus.Running;
            }

            StopAttacking();
            MoveNear(center + (Position - center).normalized * Mathf.Min(2f, defendRadius.Value * 0.3f), 1.5f);
            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Holds a position (where it started, or a point): stays within Hold Radius and shoots any target within Attack Distance. Runs until aborted.")]
    public class Hold : TacticalTask
    {
        public SharedTransform holdPoint = new SharedTransform();
        public SharedFloat holdRadius = 1.5f;

        [NonSerialized] private Vector3 _home;

        public override void OnStart()
        {
            base.OnStart();
            _home = holdPoint.Value != null ? holdPoint.Value.position : Position;
        }

        public override TaskStatus OnUpdate()
        {
            Vector3 spot = holdPoint.Value != null ? holdPoint.Value.position : _home;
            MoveNear(spot, holdRadius.Value);

            Character other = GetTarget();
            if (other != null && AICache.IsAlive(other) && DistanceTo(other) <= attackDistance.Value)
                AttackTick(other);
            else
                StopAttacking();

            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("The squad falls back away from the target until Safe Distance away, sprinting. Succeeds when safe, fails if there's no target.")]
    public class Retreat : TacticalTask
    {
        public SharedFloat safeDistance = 20f;
        [Tooltip("Shoot back while retreating (when there's a clear shot).")]
        public bool coverFire = false;

        public override void OnStart()
        {
            base.OnStart();
            SetSprint(true);
        }

        public override TaskStatus OnUpdate()
        {
            Character other = GetTarget();
            if (other == null)
                return TaskStatus.Failure;

            if (DistanceTo(other) >= safeDistance.Value)
                return TaskStatus.Success;

            // Retreat as a group: away from the target through the squad's centre
            Vector3 from = Squad != null && Squad.Count > 1 ? Squad.Center : Position;
            Vector3 away = Vector3.ProjectOnPlane(from - other.transform.position, Vector3.up).normalized;
            if (away.sqrMagnitude < 0.01f)
                away = -Owner.transform.forward;
            MoveNear(Position + away * 6f, 0.5f);

            if (coverFire)
                AttackTick(other);
            return TaskStatus.Running;
        }
    }

    // ======================================================================
    // Reinforcements
    // ======================================================================

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Calls for help: AI on the same team running Reinforcements Response nearby will come and attack this AI's target. Succeeds.")]
    public class RequestReinforcements : ActionTask
    {
        [NonSerialized] private AIPerception _perception;

        public override void OnAwake() => _perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;

        public override TaskStatus OnUpdate()
        {
            if (Character == null)
                return TaskStatus.Failure;

            AISquad.RequestReinforcements(Character, _perception != null ? _perception.Target : null);
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Answers a call for help from the same team within Response Range: goes to the caller and attacks its target. " +
                     "Fails if nobody called; succeeds when the target is dead. Tip: put it under a Lower Priority abort with a Has Reinforcement Request check.")]
    public class ReinforcementsResponse : TacticalTask
    {
        public SharedFloat responseRange = 40f;
        [Tooltip("Ignore calls older than this.")]
        public SharedFloat maxAge = 20f;

        [NonSerialized] private AISquad.ReinforcementRequest _request;
        [NonSerialized] private bool _has;

        public override void OnStart()
        {
            base.OnStart();
            _has = AISquad.FindRequest(Character, responseRange.Value, maxAge.Value, out _request);
            if (_has && _request.Target != null && Squad != null)
                Squad.Target = _request.Target;
        }

        public override TaskStatus OnUpdate()
        {
            if (!_has)
                return TaskStatus.Failure;

            Character other = _request.Target != null && AICache.IsAlive(_request.Target) ? _request.Target : GetTarget();
            if (other == null)
            {
                // Nothing to shoot yet: go to whoever called
                return MoveNear(_request.Position, 3f) ? TaskStatus.Success : TaskStatus.Running;
            }

            if (!AICache.IsAlive(other))
                return TaskStatus.Success;

            bool seen = Perception != null && Perception.CanSeeTarget && Perception.Target == other;
            if (seen || DistanceTo(other) <= attackDistance.Value)
                Engage(other);
            else
                MoveNear(_request.Position, 3f);

            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Tactical")]
    [TaskDescription("Succeeds if a team-mate within range called for reinforcements recently.")]
    public class HasReinforcementRequest : ConditionalTask
    {
        public SharedFloat responseRange = 40f;
        public SharedFloat maxAge = 20f;

        public override TaskStatus OnUpdate() =>
            AISquad.FindRequest(Character, responseRange.Value, maxAge.Value, out _) ? TaskStatus.Success : TaskStatus.Failure;
    }
}
