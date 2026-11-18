// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>
    /// Ticks every Behavior Tree Runner from one Update (instead of one Update per AI).
    /// Each tree thinks at its own Tick Rate, with start times staggered so trees spread across
    /// frames. Created automatically. Runs before default scripts, so a tree's orders reach the
    /// AI's navigator in the same frame.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [AddComponentMenu("")]
    public sealed class BehaviorTreeManager : MonoBehaviour
    {
        private static readonly ProfilerMarker TickAllMarker = new ProfilerMarker("Demon Incursion Behavior Tree.TickAll");
        private static readonly List<BehaviorTreeRunner> RunnerList = new List<BehaviorTreeRunner>();

        private static BehaviorTreeManager _instance;
        private static bool _quitting;

        /// <summary>Every enabled runner.</summary>
        public static IReadOnlyList<BehaviorTreeRunner> Runners => RunnerList;

        /// <summary>How many trees ticked last frame.</summary>
        public static int TicksLastFrame { get; private set; }

        /// <summary>How many running trees are on the far (slow) tick rate.</summary>
        public static int FarCount { get; private set; }

        /// <summary>Positions of every player character, refreshed each frame (used for distance LOD).</summary>
        public static IReadOnlyList<Vector3> PlayerPositions => Players;
        private static readonly List<Vector3> Players = new List<Vector3>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            RunnerList.Clear();
            _instance = null;
            _quitting = false;
            TicksLastFrame = 0;
            FarCount = 0;
            Players.Clear();
        }

        public static void Register(BehaviorTreeRunner runner)
        {
            if (runner == null || !Application.isPlaying || _quitting)
                return;

            if (!RunnerList.Contains(runner))
            {
                RunnerList.Add(runner);

                // Stagger: first think somewhere within one interval
                float interval = runner.TickInterval;
                runner.NextTickTime = Time.time + (interval > 0f ? Random.Range(0f, interval) : 0f);
            }

            if (_instance == null && !_quitting)
            {
                var go = new GameObject("Demon Incursion Behavior Tree Manager");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<BehaviorTreeManager>();
            }
        }

        public static void Unregister(BehaviorTreeRunner runner) => RunnerList.Remove(runner);

        private void Update()
        {
            TickAllMarker.Begin();

            float now = Time.time;
            int ticks = 0;
            int far = 0;

            Players.Clear();
            IReadOnlyList<GameCreator.Runtime.Characters.Character> characters = DemonIncursion.AI.AICharacters.All;
            for (int i = 0; i < characters.Count; i++)
            {
                if (characters[i] != null && characters[i].IsPlayer)
                    Players.Add(characters[i].transform.position);
            }

            for (int i = RunnerList.Count - 1; i >= 0; i--)
            {
                if (i >= RunnerList.Count)
                    continue;

                BehaviorTreeRunner runner = RunnerList[i];
                if (runner == null)
                {
                    RunnerList.RemoveAt(i);
                    continue;
                }

                if (!runner.IsRunning)
                {
                    runner.ManagerSkip(now);
                    continue;
                }

                bool paused = runner.ShouldPause;
                runner.UpdatePauseState(paused);

                if (paused)
                {
                    runner.ManagerSkip(now);
                    continue;
                }

                float interval = runner.TickInterval;
                if (runner.IsFar)
                    far++;
                if (interval > 0f)
                {
                    // Coming back from the slow far rate: don't wait out the old long interval
                    if (runner.NextTickTime > now + interval)
                        runner.NextTickTime = now + interval;

                    if (now < runner.NextTickTime)
                        continue;

                    runner.NextTickTime += interval;
                    if (runner.NextTickTime <= now)
                        runner.NextTickTime = now + interval;
                }

                runner.ManagerTick(now);
                ticks++;
            }

            TicksLastFrame = ticks;
            FarCount = far;
            TickAllMarker.End();
        }

        private void OnApplicationQuit() => _quitting = true;

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }
    }
}
