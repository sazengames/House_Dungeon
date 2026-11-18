using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using Unity.Profiling;
using UnityEngine;

namespace DemonIncursion.AI
{
    /// <summary>
    /// Runs every AI Perception's sight check from one Update, early in the frame, with a shared
    /// per-frame budget and round-robin order (so no AI is starved). Batching the checks together
    /// also keeps physics queries back to back. Created automatically.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    [AddComponentMenu("")]
    public sealed class AIPerceptionSystem : MonoBehaviour
    {
        internal static readonly ProfilerMarker SightMarker = new ProfilerMarker("Demon Incursion AI Perception.Sight");
        internal static readonly ProfilerMarker ScanMarker = new ProfilerMarker("Demon Incursion AI Perception.Scan");
        internal static readonly ProfilerMarker RaycastMarker = new ProfilerMarker("Demon Incursion AI Perception.Raycast");
        internal static readonly ProfilerMarker EventsMarker = new ProfilerMarker("Demon Incursion AI Perception.Events");

        private static readonly List<AIPerception> Perceptions = new List<AIPerception>();
        private static readonly List<AIPerception> CheckedThisFrame = new List<AIPerception>();
        private static AIPerceptionSystem _instance;
        private static bool _quitting;
        private static int _cursor;

        /// <summary>At most this many AIs look around per frame; the rest wait. 0 = no limit.</summary>
        public static int MaxSightChecksPerFrame = 48;

        public static int SightChecksLastFrame { get; private set; }
        public static int RaycastsLastFrame { get; private set; }
        public static int FarCount { get; private set; }
        public static int Count => Perceptions.Count;

        internal static int RaycastsThisFrame;

        /// <summary>Alive characters of one team, with their positions this frame.</summary>
        public sealed class TeamBucket
        {
            public string Team;
            public readonly List<Character> Members = new List<Character>();
            public readonly List<Vector3> Positions = new List<Vector3>();
        }

        private static readonly List<TeamBucket> BucketList = new List<TeamBucket>();
        private static int _bucketCount;

        /// <summary>This frame's alive characters grouped by team (built once, before the sight checks).</summary>
        public static IReadOnlyList<TeamBucket> Buckets => _bucketView;
        private static readonly List<TeamBucket> _bucketView = new List<TeamBucket>();

        private static void BuildBuckets()
        {
            for (int i = 0; i < _bucketCount; i++)
            {
                BucketList[i].Members.Clear();
                BucketList[i].Positions.Clear();
            }

            _bucketCount = 0;
            _bucketView.Clear();

            IReadOnlyList<Character> all = AICharacters.All;
            for (int i = 0; i < all.Count; i++)
            {
                Character character = all[i];
                if (!AICache.IsAlive(character))
                    continue;

                string team = DemonIncursion.AI.Team.Of(character);
                TeamBucket bucket = null;
                for (int b = 0; b < _bucketCount; b++)
                {
                    if (BucketList[b].Team == team)
                    {
                        bucket = BucketList[b];
                        break;
                    }
                }

                if (bucket == null)
                {
                    if (_bucketCount == BucketList.Count)
                        BucketList.Add(new TeamBucket());
                    bucket = BucketList[_bucketCount++];
                    bucket.Team = team;
                    _bucketView.Add(bucket);
                }

                bucket.Members.Add(character);
                bucket.Positions.Add(character.transform.position);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Perceptions.Clear();
            CheckedThisFrame.Clear();
            BucketList.Clear();
            _bucketView.Clear();
            _bucketCount = 0;
            _instance = null;
            _quitting = false;
            _cursor = 0;
            MaxSightChecksPerFrame = 48;
            SightChecksLastFrame = 0;
            RaycastsLastFrame = 0;
            RaycastsThisFrame = 0;
            FarCount = 0;
        }

        internal static void Register(AIPerception perception)
        {
            if (perception == null || !Application.isPlaying || _quitting)
                return;

            if (!Perceptions.Contains(perception))
                Perceptions.Add(perception);

            if (_instance == null)
            {
                var go = new GameObject("Demon Incursion AI Perception System");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<AIPerceptionSystem>();
            }
        }

        internal static void Unregister(AIPerception perception) => Perceptions.Remove(perception);

        private void Update()
        {
            float now = Time.time;
            int budget = MaxSightChecksPerFrame > 0 ? MaxSightChecksPerFrame : int.MaxValue;
            int checks = 0;
            int far = 0;
            RaycastsThisFrame = 0;
            CheckedThisFrame.Clear();

            SightMarker.Begin();
            BuildBuckets();

            int count = Perceptions.Count;
            if (_cursor >= count)
                _cursor = 0;

            // Round-robin: continue from where last frame's budget ran out
            for (int n = 0; n < count && checks < budget; n++)
            {
                int index = (_cursor + n) % count;
                AIPerception perception = Perceptions[index];
                if (perception == null)
                    continue;

                if (perception.IsFar)
                    far++;

                if (!perception.IsDue(now))
                    continue;

                perception.RunCheck(now);
                CheckedThisFrame.Add(perception);
                checks++;

                if (checks >= budget)
                    _cursor = (index + 1) % count;
            }

            SightMarker.End();

            // Events after all checks, so behavior trees react to a consistent picture
            EventsMarker.Begin();
            for (int i = 0; i < CheckedThisFrame.Count; i++)
            {
                if (CheckedThisFrame[i] != null)
                    CheckedThisFrame[i].FlushEvents();
            }
            EventsMarker.End();

            // Drop destroyed entries
            for (int i = Perceptions.Count - 1; i >= 0; i--)
            {
                if (Perceptions[i] == null)
                    Perceptions.RemoveAt(i);
            }

            SightChecksLastFrame = checks;
            RaycastsLastFrame = RaycastsThisFrame;
            FarCount = far;
        }

        private void OnApplicationQuit() => _quitting = true;

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }
    }
}
