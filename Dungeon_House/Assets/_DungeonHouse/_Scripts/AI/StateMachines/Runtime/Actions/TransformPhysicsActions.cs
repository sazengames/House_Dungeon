// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): transforms, finding objects and physics.
using System;
using DemonIncursion.BehaviorTrees;
using UnityEngine;

namespace DemonIncursion.StateMachines
{
    public enum Space3 { Local, World }

    // ======================================================================
    // Transform
    // ======================================================================

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Puts an object at a position (or on another object). Relative adds to where it is.")]
    public class SetPosition : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        [Tooltip("Put it on this object (leave empty to use Position).")]
        public SharedGameObject toObject = new SharedGameObject();
        public SharedVector3 position = new SharedVector3();
        public Space3 space = Space3.World;
        public bool relative = false;

        public override string GetSummary() => toObject.IsShared || toObject.Value != null ? $"on {toObject}" : $"{(relative ? "+" : "")}{position} ({space})";

        public override void Execute()
        {
            Transform t = OwnerOr(target).transform;
            if (toObject.Value != null)
            {
                t.position = toObject.Value.transform.position;
                return;
            }

            if (space == Space3.World)
                t.position = relative ? t.position + position.Value : position.Value;
            else
                t.localPosition = relative ? t.localPosition + position.Value : position.Value;
        }
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Sets an object's rotation (angles in degrees). Relative rotates by the angles instead.")]
    public class SetRotation : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedVector3 angles = new SharedVector3();
        public Space3 space = Space3.Local;
        public bool relative = false;

        public override string GetSummary() => $"{(relative ? "by " : "")}{angles} ({space})";

        public override void Execute()
        {
            Transform t = OwnerOr(target).transform;
            Quaternion q = Quaternion.Euler(angles.Value);
            if (space == Space3.World)
                t.rotation = relative ? q * t.rotation : q;
            else
                t.localRotation = relative ? t.localRotation * q : q;
        }
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Moves an object steadily (units per second) while the state is active: conveyor parts, drifting platforms.")]
    public class Translate : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedVector3 velocity = new Vector3(0f, 0f, 1f);
        public Space3 space = Space3.Local;

        public override UpdateMode DefaultMode => UpdateMode.EveryFrame;
        public override UpdateModes SupportedModes => UpdateModes.Repeating;
        public override string GetSummary() => $"{velocity}/s ({space})";

        public override void Execute()
        {
            float dt = Mode == UpdateMode.FixedUpdate ? Time.fixedDeltaTime : Time.deltaTime;
            OwnerOr(target).transform.Translate(velocity.Value * dt, space == Space3.World ? UnityEngine.Space.World : UnityEngine.Space.Self);
        }
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Spins an object (degrees per second) while the state is active: fans, pickups, radar dishes.")]
    public class Rotate : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedVector3 degreesPerSecond = new Vector3(0f, 90f, 0f);
        public Space3 space = Space3.Local;

        public override UpdateMode DefaultMode => UpdateMode.EveryFrame;
        public override UpdateModes SupportedModes => UpdateModes.Repeating;
        public override string GetSummary() => $"{degreesPerSecond}°/s";

        public override void Execute()
        {
            float dt = Mode == UpdateMode.FixedUpdate ? Time.fixedDeltaTime : Time.deltaTime;
            OwnerOr(target).transform.Rotate(degreesPerSecond.Value * dt, space == Space3.World ? UnityEngine.Space.World : UnityEngine.Space.Self);
        }
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Turns an object to face another object or a point. Turn Speed 0 = instantly; Every Frame keeps tracking (turrets, cameras).")]
    public class LookAt : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedGameObject atObject = new SharedGameObject();
        public SharedVector3 atPosition = new SharedVector3();
        [Tooltip("Only turn left/right (stay upright).")]
        public bool keepUpright = true;
        [Tooltip("Degrees per second. 0 = instantly.")]
        public SharedFloat turnSpeed = 0f;

        public override string GetSummary() => atObject.IsShared || atObject.Value != null ? $"at {atObject}" : $"at {atPosition}";

        public override void Execute()
        {
            Transform t = OwnerOr(target).transform;
            Vector3 point = atObject.Value != null ? atObject.Value.transform.position : atPosition.Value;
            Vector3 direction = point - t.position;
            if (keepUpright)
                direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return;

            Quaternion wanted = Quaternion.LookRotation(direction.normalized, Vector3.up);
            t.rotation = turnSpeed.Value <= 0f ? wanted : Quaternion.RotateTowards(t.rotation, wanted, turnSpeed.Value * Time.deltaTime);
        }
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Moves an object toward another object (or a point) at a speed, then sends Arrive Event and finishes. Good for homing things and elevators.")]
    public class MoveTowards : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedGameObject toObject = new SharedGameObject();
        public SharedVector3 toPosition = new SharedVector3();
        public SharedFloat speed = 3f;
        public SharedFloat arriveDistance = 0.05f;
        public bool faceDirection = false;
        [FsmEvent] public string arriveEvent = "";

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;
        public override string GetSummary() => (toObject.IsShared || toObject.Value != null ? $"to {toObject}" : $"to {toPosition}") + $" at {speed}/s";

        public override void Execute()
        {
            Transform t = OwnerOr(target).transform;
            Vector3 goal = toObject.Value != null ? toObject.Value.transform.position : toPosition.Value;
            Vector3 next = Vector3.MoveTowards(t.position, goal, speed.Value * Time.deltaTime);

            if (faceDirection && (next - t.position).sqrMagnitude > 0.000001f)
            {
                Vector3 flat = next - t.position;
                flat.y = 0f;
                if (flat.sqrMagnitude > 0.000001f)
                    t.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
            }

            t.position = next;
            if ((goal - next).sqrMagnitude <= arriveDistance.Value * arriveDistance.Value)
            {
                SendEvent(arriveEvent);
                Finish();
            }
        }
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Stores an object's position (and optionally rotation and forward direction).")]
    public class GetPosition : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public Space3 space = Space3.World;
        public SharedVector3 storePosition = new SharedVector3();
        public SharedVector3 storeAngles = new SharedVector3();
        public SharedVector3 storeForward = new SharedVector3();

        public override void Execute()
        {
            Transform t = OwnerOr(target).transform;
            storePosition.Value = space == Space3.World ? t.position : t.localPosition;
            storeAngles.Value = space == Space3.World ? t.eulerAngles : t.localEulerAngles;
            storeForward.Value = t.forward;
        }
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Attaches an object to a parent (empty parent = detach).")]
    public class SetParent : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedGameObject parent = new SharedGameObject();
        public bool keepWorldPosition = true;
        public bool resetLocalPosition = false;

        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override string GetSummary() => parent.IsShared || parent.Value != null ? $"under {parent}" : "detach";

        public override void Execute()
        {
            Transform t = OwnerOr(target).transform;
            t.SetParent(parent.Value != null ? parent.Value.transform : null, keepWorldPosition);
            if (resetLocalPosition)
            {
                t.localPosition = Vector3.zero;
                t.localRotation = Quaternion.identity;
            }
        }
    }

    [Serializable]
    [ActionCategory("Transform")]
    [ActionDescription("Shakes an object for a while, then puts it back (explosions, impacts, a rattling door).")]
    public class Shake : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedFloat strength = 0.15f;
        public SharedFloat time = 0.4f;
        [Tooltip("Shakes fade out over the time.")]
        public bool fadeOut = true;
        [FsmEvent] public string finishEvent = "";

        [NonSerialized] private Transform _t;
        [NonSerialized] private Vector3 _home;
        [NonSerialized] private float _start;

        public override UpdateMode DefaultMode => UpdateMode.UntilFinished;
        public override UpdateModes SupportedModes => UpdateModes.UntilFinished;
        public override string GetSummary() => $"{strength} for {time} s";

        public override void OnStart()
        {
            _t = OwnerOr(target).transform;
            _home = _t.localPosition;
            _start = Time.time;
        }

        public override void Execute()
        {
            float k = Mathf.Clamp01((Time.time - _start) / Mathf.Max(0.0001f, time.Value));
            Progress = k;
            if (k >= 1f)
            {
                _t.localPosition = _home;
                SendEvent(finishEvent);
                Finish();
                return;
            }

            float s = strength.Value * (fadeOut ? 1f - k : 1f);
            _t.localPosition = _home + UnityEngine.Random.insideUnitSphere * s;
        }

        public override void OnStop()
        {
            if (_t != null)
                _t.localPosition = _home;
        }
    }

    // ======================================================================
    // Finding objects
    // ======================================================================

    [Serializable]
    [ActionCategory("GameObject")]
    [ActionDescription("Finds an object by name or tag and stores it. Sends Found / Not Found.")]
    public class FindObject : FsmAction
    {
        public enum By { Name, Tag }

        public By findBy = By.Name;
        public SharedString nameOrTag = "";
        public SharedGameObject storeObject = new SharedGameObject();
        [FsmEvent] public string foundEvent = "";
        [FsmEvent] public string notFoundEvent = "";

        public override string GetSummary() => $"{findBy} {nameOrTag}";

        public override void Execute()
        {
            GameObject found = null;
            if (!string.IsNullOrEmpty(nameOrTag.Value))
            {
                if (findBy == By.Name)
                    found = GameObject.Find(nameOrTag.Value);
                else
                {
                    try { found = GameObject.FindWithTag(nameOrTag.Value); }
                    catch (UnityException) { Debug.LogWarning($"[State Machine] Find Object: the tag '{nameOrTag.Value}' doesn't exist.", gameObject); }
                }
            }

            storeObject.Value = found;
            SendEvent(found != null ? foundEvent : notFoundEvent);
        }
    }

    [Serializable]
    [ActionCategory("GameObject")]
    [ActionDescription("Finds a child of an object by name (searching all levels) or by index, and stores it.")]
    public class GetChild : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        [Tooltip("Child name (empty = use Index).")]
        public SharedString childName = "";
        public SharedInt index = 0;
        public SharedGameObject storeChild = new SharedGameObject();
        [FsmEvent] public string notFoundEvent = "";

        public override string GetSummary() => !string.IsNullOrEmpty(childName.Value) || childName.IsShared ? $"'{childName}'" : $"#{index}";

        public override void Execute()
        {
            Transform root = OwnerOr(target).transform;
            Transform child = null;
            if (!string.IsNullOrEmpty(childName.Value))
                child = FindDeep(root, childName.Value);
            else if (index.Value >= 0 && index.Value < root.childCount)
                child = root.GetChild(index.Value);

            storeChild.Value = child != null ? child.gameObject : null;
            if (child == null)
                SendEvent(notFoundEvent);
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (c.name == name)
                    return c;
                Transform deeper = FindDeep(c, name);
                if (deeper != null)
                    return deeper;
            }

            return null;
        }
    }

    [Serializable]
    [ActionCategory("GameObject")]
    [ActionDescription("Sends events depending on an object's tag.")]
    public class CompareTag : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedString tag = "Player";
        [FsmEvent] public string trueEvent = "";
        [FsmEvent] public string falseEvent = "";

        public override string GetSummary() => $"{target} is {tag}";

        public override void Execute()
        {
            GameObject go = OwnerOr(target);
            bool match;
            try { match = go.CompareTag(tag.Value); }
            catch (UnityException) { match = false; }
            SendEvent(match ? trueEvent : falseEvent);
        }
    }

    [Serializable]
    [ActionCategory("GameObject")]
    [ActionDescription("Sends events depending on whether an object exists and is active.")]
    public class IsActiveTest : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        [FsmEvent] public string activeEvent = "";
        [FsmEvent] public string inactiveEvent = "";

        public override void Execute()
        {
            GameObject go = target.IsShared || target.Value != null ? target.Value : gameObject;
            SendEvent(go != null && go.activeInHierarchy ? activeEvent : inactiveEvent);
        }
    }

    [Serializable]
    [ActionCategory("GameObject")]
    [ActionDescription("Stores this machine's own object in a variable.")]
    public class GetOwner : FsmAction
    {
        public SharedGameObject storeObject = new SharedGameObject();

        public override UpdateModes SupportedModes => UpdateModes.Once;
        public override void Execute() => storeObject.Value = gameObject;
    }

    // ======================================================================
    // Physics
    // ======================================================================

    [Serializable]
    [ActionCategory("Physics")]
    [ActionDescription("Pushes a Rigidbody (an impulse for a kick, or a force every physics step for wind).")]
    public class AddForce : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedVector3 force = new Vector3(0f, 5f, 0f);
        public Space3 space = Space3.World;
        public ForceMode forceMode = ForceMode.Impulse;

        [NonSerialized] private Rigidbody _body;

        public override UpdateModes SupportedModes => UpdateModes.Once | UpdateModes.FixedUpdate;
        public override string GetSummary() => $"{force} ({forceMode})";
        public override void OnStart() => _body = OwnerOr(target).GetComponentInParent<Rigidbody>();

        public override void Execute()
        {
            if (_body == null)
                return;
            if (space == Space3.World)
                _body.AddForce(force.Value, forceMode);
            else
                _body.AddRelativeForce(force.Value, forceMode);
        }
    }

    [Serializable]
    [ActionCategory("Physics")]
    [ActionDescription("Sets a Rigidbody's velocity directly.")]
    public class SetVelocity : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedVector3 velocity = new SharedVector3();
        public Space3 space = Space3.World;

        public override UpdateModes SupportedModes => UpdateModes.Once | UpdateModes.FixedUpdate;

        public override void Execute()
        {
            Rigidbody body = OwnerOr(target).GetComponentInParent<Rigidbody>();
            if (body != null)
                body.linearVelocity = space == Space3.World ? velocity.Value : body.transform.TransformDirection(velocity.Value);
        }
    }

    [Serializable]
    [ActionCategory("Physics")]
    [ActionDescription("Turns a Rigidbody's physics off (kinematic) or on. Optionally puts it back when the state exits.")]
    public class SetKinematic : FsmAction
    {
        public SharedGameObject target = new SharedGameObject();
        public SharedBool isKinematic = true;
        public bool resetOnExit = false;

        [NonSerialized] private Rigidbody _body;
        [NonSerialized] private bool _was;

        public override UpdateModes SupportedModes => UpdateModes.Once;

        public override void Execute()
        {
            _body = OwnerOr(target).GetComponentInParent<Rigidbody>();
            if (_body == null)
                return;
            _was = _body.isKinematic;
            _body.isKinematic = isKinematic.Value;
        }

        public override void OnStateExit()
        {
            if (resetOnExit && _body != null)
                _body.isKinematic = _was;
        }
    }

    [Serializable]
    [ActionCategory("Physics")]
    [ActionDescription("Casts a ray from an object (laser tripwires, line of sight checks). Sends Hit / Miss and stores what it hit.")]
    public class Raycast : FsmAction
    {
        [Tooltip("Start here. Empty = this object.")]
        public SharedGameObject from = new SharedGameObject();
        [Tooltip("Direction in the object's own space (0,0,1 = forward).")]
        public SharedVector3 direction = new Vector3(0f, 0f, 1f);
        public SharedFloat distance = 10f;
        public LayerMask layers = ~0;
        public bool hitTriggers = false;
        public ColliderFilter filter = ColliderFilter.Any;
        public string tag = "";
        [FsmEvent] public string hitEvent = "";
        [FsmEvent] public string missEvent = "";
        public SharedGameObject storeHitObject = new SharedGameObject();
        public SharedVector3 storeHitPoint = new SharedVector3();
        public SharedFloat storeDistance = new SharedFloat();

        public override string GetSummary() => $"{distance} m" + (filter != ColliderFilter.Any ? $", {filter}" : "");

        public override void Execute()
        {
            Transform t = OwnerOr(from).transform;
            Vector3 dir = t.TransformDirection(direction.Value);
            if (dir.sqrMagnitude < 0.0001f)
                return;

            bool hit = Physics.Raycast(t.position, dir.normalized, out RaycastHit info, distance.Value, layers,
                hitTriggers ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore);

            GameObject root = hit ? ColliderFilterUtility.Root(info.collider) : null;
            if (hit && ColliderFilterUtility.Passes(root, filter, tag))
            {
                storeHitObject.Value = root;
                storeHitPoint.Value = info.point;
                storeDistance.Value = info.distance;
                SendEvent(new FsmEventData(hitEvent, gameObject) { Object = root, Position = info.point, Number = info.distance });
            }
            else
            {
                storeHitObject.Value = null;
                SendEvent(missEvent);
            }
        }
    }
}
