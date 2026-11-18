using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using UnityEngine;

namespace DemonIncursion.AI
{
    /// <summary>
    /// A named group of AI that move and fight together (formations, flanking, surrounding...).
    /// Squads are created on demand by name; members join when one of their group tasks runs.
    /// The leader is the member marked as leader, or else the first member that joined.
    /// Shared state lives here instead of being passed around as events: the leader's formation
    /// settings, the current order's result, who is "in position", the shared target.
    /// </summary>
    public sealed class AISquad
    {
        private static readonly Dictionary<string, AISquad> Squads = new Dictionary<string, AISquad>();
        private static readonly List<ReinforcementRequest> Requests = new List<ReinforcementRequest>();

        /// <summary>A call for help (see Request Reinforcements / Reinforcements Response tasks).</summary>
        public struct ReinforcementRequest
        {
            public Character Requester;
            public Character Target;
            public Vector3 Position;
            public string Team;
            public float Time;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Squads.Clear();
            Requests.Clear();
        }

        /// <summary>The squad with this name (created if needed).</summary>
        public static AISquad Get(string name)
        {
            if (string.IsNullOrEmpty(name))
                name = "Squad";

            if (!Squads.TryGetValue(name, out AISquad squad))
            {
                squad = new AISquad(name);
                Squads[name] = squad;
            }

            return squad;
        }

        /// <summary>Every squad that exists right now.</summary>
        public static IEnumerable<AISquad> All => Squads.Values;

        private AISquad(string name) => Name = name;

        public string Name { get; }

        private readonly List<Character> _members = new List<Character>();
        private readonly HashSet<Character> _ready = new HashSet<Character>();
        private Character _preferredLeader;
        private int _cleanFrame = -1;

        // ---------- Members ----------

        /// <summary>Alive members, in join order (the leader may be any of them).</summary>
        public IReadOnlyList<Character> Members
        {
            get
            {
                Clean();
                return _members;
            }
        }

        public int Count => Members.Count;

        /// <summary>The leader: the member marked as leader if alive, else the first member.</summary>
        public Character Leader
        {
            get
            {
                Clean();
                if (_preferredLeader != null && _members.Contains(_preferredLeader))
                    return _preferredLeader;
                return _members.Count > 0 ? _members[0] : null;
            }
        }

        public bool IsLeader(Character character) => character != null && Leader == character;

        /// <summary>Adds a member (no effect if already in). Marking it leader makes it lead from now on.</summary>
        public void Join(Character character, bool asLeader = false)
        {
            if (character == null)
                return;

            if (!_members.Contains(character))
                _members.Add(character);

            if (asLeader)
                _preferredLeader = character;
        }

        public void Leave(Character character)
        {
            _members.Remove(character);
            _ready.Remove(character);
            if (_preferredLeader == character)
                _preferredLeader = null;
        }

        /// <summary>The member's position in the squad counting the leader as 0 (followers 1, 2, 3...), or -1.</summary>
        public int SlotIndex(Character character)
        {
            Character leader = Leader;
            if (character == null || leader == null)
                return -1;
            if (character == leader)
                return 0;

            int slot = 1;
            foreach (Character member in _members)
            {
                if (member == leader)
                    continue;
                if (member == character)
                    return slot;
                slot++;
            }

            return -1;
        }

        /// <summary>The member at a slot (0 = leader), or null.</summary>
        public Character MemberAtSlot(int slot)
        {
            Character leader = Leader;
            if (slot == 0)
                return leader;

            int current = 1;
            foreach (Character member in _members)
            {
                if (member == leader)
                    continue;
                if (current == slot)
                    return member;
                current++;
            }

            return null;
        }

        private void Clean()
        {
            if (_cleanFrame == Time.frameCount)
                return;
            _cleanFrame = Time.frameCount;

            for (int i = _members.Count - 1; i >= 0; i--)
            {
                if (!AICache.IsAlive(_members[i]))
                {
                    _ready.Remove(_members[i]);
                    _members.RemoveAt(i);
                }
            }
        }

        // ---------- Formation (set by the leader's task, read by everyone's) ----------

        public FormationShape Shape = FormationShape.Wedge;
        public Vector2 Spacing = new Vector2(2f, 2f);
        public float ShapeSize = 5f;
        public int Columns = 3;
        public bool Mirror;

        /// <summary>Where a member should stand right now (world position), from the leader's position and facing.</summary>
        public Vector3 SlotPosition(Character member, float lookAhead = 0f)
        {
            Character leader = Leader;
            if (leader == null)
                return member != null ? member.transform.position : Vector3.zero;

            int slot = SlotIndex(member);
            Vector3 local = FormationShapes.Offset(Shape, Mathf.Max(0, slot), Count, Spacing, ShapeSize, Columns, Mirror);
            local.z += lookAhead;

            Vector3 forward = Vector3.ProjectOnPlane(leader.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.01f)
                forward = Vector3.forward;
            return leader.transform.position + Quaternion.LookRotation(forward.normalized) * local;
        }

        // ---------- Orders ----------

        /// <summary>Goes up each time the leader starts a new group order (formation move, attack...).</summary>
        public int OrderId { get; private set; }

        /// <summary>Result of the last finished order (Running while it's going).</summary>
        public int OrderResult { get; private set; }

        public const int Running = 0;
        public const int Succeeded = 1;
        public const int Failed = 2;

        public void BeginOrder()
        {
            OrderId++;
            OrderResult = Running;
            _ready.Clear();
        }

        public void EndOrder(bool success) => OrderResult = success ? Succeeded : Failed;

        // ---------- "In position" (wait for everyone before attacking) ----------

        public void SetReady(Character member, bool ready)
        {
            if (member == null)
                return;
            if (ready)
                _ready.Add(member);
            else
                _ready.Remove(member);
        }

        public bool IsReady(Character member) => _ready.Contains(member);

        /// <summary>True when every alive member reported in position.</summary>
        public bool AllReady
        {
            get
            {
                Clean();
                if (_members.Count == 0)
                    return false;
                foreach (Character member in _members)
                {
                    if (!_ready.Contains(member))
                        return false;
                }

                return true;
            }
        }

        // ---------- Shared numbers (phases, triggers) for group tactics ----------

        private readonly Dictionary<string, int> _values = new Dictionary<string, int>();

        public int GetValue(string key) => _values.TryGetValue(key, out int value) ? value : 0;

        public void SetValue(string key, int value) => _values[key] = value;

        // ---------- Shared target ----------

        private Character _target;

        /// <summary>The squad's shared target (alive), or null.</summary>
        public Character Target
        {
            get
            {
                if (_target != null && !AICache.IsAlive(_target))
                    _target = null;
                return _target;
            }
            set => _target = value;
        }

        /// <summary>The squad's target, else any member's perceived target (which then becomes the squad's).</summary>
        public Character FindTarget()
        {
            // Keep the shared target while at least one member still sees or remembers it
            if (Target != null)
            {
                foreach (Character member in Members)
                {
                    AIPerception perception = member.GetComponent<AIPerception>();
                    if (perception == null || perception.Target == _target)
                        return _target;
                }

                _target = null;
            }

            foreach (Character member in Members)
            {
                AIPerception perception = member.GetComponent<AIPerception>();
                if (perception != null && perception.Target != null && AICache.IsAlive(perception.Target))
                {
                    _target = perception.Target;
                    return _target;
                }
            }

            return null;
        }

        /// <summary>Average position of the members.</summary>
        public Vector3 Center
        {
            get
            {
                Vector3 sum = Vector3.zero;
                int count = 0;
                foreach (Character member in Members)
                {
                    sum += member.transform.position;
                    count++;
                }

                return count > 0 ? sum / count : Vector3.zero;
            }
        }

        // ---------- Reinforcements ----------

        public static void RequestReinforcements(Character requester, Character target)
        {
            if (requester == null)
                return;

            Requests.RemoveAll(r => r.Requester == requester);
            Requests.Add(new ReinforcementRequest
            {
                Requester = requester,
                Target = target,
                Position = requester.transform.position,
                Team = Team.Of(requester),
                Time = UnityEngine.Time.time
            });
        }

        /// <summary>The newest request from the same team within range and age, if any.</summary>
        public static bool FindRequest(Character responder, float range, float maxAge, out ReinforcementRequest request)
        {
            request = default;
            if (responder == null)
                return false;

            string team = Team.Of(responder);
            float now = UnityEngine.Time.time;
            bool found = false;
            for (int i = Requests.Count - 1; i >= 0; i--)
            {
                ReinforcementRequest r = Requests[i];
                if (now - r.Time > maxAge || r.Requester == null)
                {
                    Requests.RemoveAt(i);
                    continue;
                }

                if (found || r.Requester == responder || r.Team != team)
                    continue;

                if ((r.Position - responder.transform.position).sqrMagnitude <= range * range)
                {
                    request = r;
                    found = true;
                }
            }

            return found;
        }
    }
}
