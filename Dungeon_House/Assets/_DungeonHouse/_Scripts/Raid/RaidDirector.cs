using System;
using System.Reflection;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;

namespace DemonIncursion.Raid
{
    /// <summary>
    /// One per raid scene. Watches for the player's death and ends the raid when the player
    /// extracts or dies (or, only if Time Limit is on, runs out of time: missing in action),
    /// then goes back to the hub after a short pause. Elapsed time is still counted for exits
    /// that open after a few minutes.
    /// </summary>
    [AddComponentMenu("Game Creator/Raid/Raid Director")]
    [DisallowMultipleComponent]
    public class RaidDirector : MonoBehaviour
    {
        private static readonly PropertyInfo IS_DEAD = typeof(Character).GetProperty(
            "IsDead", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        public static RaidDirector Active { get; private set; }

        // EXPOSED MEMBERS: -----------------------------------------------------------------------

        [Tooltip("Scene loaded when the raid ends (must be in the Build Profile's scene list)")]
        [SerializeField] private string m_HubScene = "Hub";

        [Tooltip("Off: raids have no timer. On: when Raid Minutes run out the player is missing in action and loses their gear")]
        [SerializeField] private bool m_TimeLimit = false;

        [Tooltip("Raid length, only used when Time Limit is on")]
        [SerializeField] private float m_RaidMinutes = 20f;

        [SerializeField] private PropertyGetGameObject m_Player = GetGameObjectPlayer.Create();

        [Tooltip("End the raid when the player character dies. Turn off to end it yourself with the Raid: Player Killed instruction")]
        [SerializeField] private bool m_DetectDeath = true;

        [Tooltip("Seconds the result stays on screen before the hub loads")]
        [SerializeField] private float m_EndDelay = 3f;

        [Space(12)]
        [Header("On Raid Start  (runs when the raid scene begins)")]
        [SerializeField] private RunInstructionsList m_OnRaidStart = new RunInstructionsList();

        [Space(12)]
        [Header("On Extracted  (runs when the player escapes through an exit)")]
        [SerializeField] private RunInstructionsList m_OnExtracted = new RunInstructionsList();

        [Space(12)]
        [Header("On Killed  (runs when the player dies in the raid)")]
        [SerializeField] private RunInstructionsList m_OnKilled = new RunInstructionsList();

        [Space(12)]
        [Header("On Time Up  (runs when the time limit runs out: missing in action)")]
        [SerializeField] private RunInstructionsList m_OnTimeUp = new RunInstructionsList();

        // MEMBERS: -------------------------------------------------------------------------------

        [NonSerialized] private float m_StartTime;
        [NonSerialized] private float m_EndAt;
        [NonSerialized] private string m_ExitName = string.Empty;

        // PROPERTIES: ----------------------------------------------------------------------------

        public float Elapsed => this.IsEnding ? this.m_EndElapsed : Time.time - this.m_StartTime;
        public float Duration => Mathf.Max(1f, this.m_RaidMinutes * 60f);
        /// <summary>Seconds left, or 0 when the raid has no time limit.</summary>
        public float TimeLeft => this.m_TimeLimit ? Mathf.Max(0f, this.Duration - this.Elapsed) : 0f;
        public bool HasTimeLimit => this.m_TimeLimit;

        public bool IsEnding { get; private set; }
        public RaidResult Ending { get; private set; } = RaidResult.None;
        public string ExitName => this.m_ExitName;

        public GameObject Player => this.m_Player.Get(this.gameObject);

        [NonSerialized] private float m_EndElapsed;

        // INITIALIZERS: --------------------------------------------------------------------------

        private void OnEnable() => Active = this;

        private void OnDisable()
        {
            if (Active == this) Active = null;
        }

        private void Start()
        {
            this.m_StartTime = Time.time;
            RaidSession.BeginRaid();

            foreach (ExtractionPoint exit in ExtractionPoint.All) exit.OnRaidStart();
            _ = this.m_OnRaidStart.Run(new Args(this.gameObject, this.Player));
        }

        // UPDATE: --------------------------------------------------------------------------------

        private void Update()
        {
            if (this.IsEnding)
            {
                if (Time.unscaledTime >= this.m_EndAt)
                {
                    this.enabled = false;
                    RaidSession.EndRaid(this.Ending, this.m_ExitName, this.m_EndElapsed, this.m_HubScene);
                }

                return;
            }

            if (this.m_DetectDeath && this.IsPlayerDead())
            {
                this.End(RaidResult.Killed, string.Empty);
                return;
            }

            if (this.m_TimeLimit && this.TimeLeft <= 0f) this.End(RaidResult.MissingInAction, string.Empty);
        }

        // PUBLIC METHODS: ------------------------------------------------------------------------

        public void Extract(string exitName) => this.End(RaidResult.Extracted, exitName);
        public void PlayerKilled() => this.End(RaidResult.Killed, string.Empty);

        public void End(RaidResult result, string exitName)
        {
            if (this.IsEnding || result == RaidResult.None) return;

            this.m_EndElapsed = Time.time - this.m_StartTime;
            this.IsEnding = true;
            this.Ending = result;
            this.m_ExitName = exitName ?? string.Empty;
            this.m_EndAt = Time.unscaledTime + Mathf.Max(0f, this.m_EndDelay);

            if (result != RaidResult.Extracted) RaidSession.LoseGear();

            Args args = new Args(this.gameObject, this.Player);
            switch (result)
            {
                case RaidResult.Extracted: _ = this.m_OnExtracted.Run(args); break;
                case RaidResult.Killed: _ = this.m_OnKilled.Run(args); break;
                case RaidResult.MissingInAction: _ = this.m_OnTimeUp.Run(args); break;
            }
        }

        // PRIVATE METHODS: -----------------------------------------------------------------------

        private bool IsPlayerDead()
        {
            if (IS_DEAD == null) return false;

            GameObject player = this.Player;
            Character character = player != null ? player.GetComponent<Character>() : null;
            if (character == null) return false;

            try
            {
                return IS_DEAD.GetValue(character) is bool dead && dead;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
