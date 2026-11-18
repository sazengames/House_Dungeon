using System;
using System.Collections.Generic;
using GameCreator.Runtime.Inventory;
using UnityEngine;

namespace DemonIncursion.Raid
{
    /// <summary>
    /// A place to leave the raid. Stand inside the circle for Extract Time seconds while it's
    /// open. Open can be: always; only between two minutes of the raid; by chance (rolled when
    /// the raid starts, so some exits are closed this run); or only with an item (a key, a
    /// keycard, a flare...), optionally used up.
    /// </summary>
    [AddComponentMenu("Game Creator/Raid/Extraction Point")]
    public class ExtractionPoint : MonoBehaviour
    {
        public enum Rule
        {
            Always,
            TimeWindow,
            Chance,
            NeedsItem
        }

        private static readonly List<ExtractionPoint> ALL = new List<ExtractionPoint>();
        public static IReadOnlyList<ExtractionPoint> All => ALL;

        // EXPOSED MEMBERS: -----------------------------------------------------------------------

        [SerializeField] private string m_PointName = "Extraction";
        [SerializeField] private float m_Radius = 3f;
        [SerializeField] private float m_ExtractTime = 5f;

        [SerializeField] private Rule m_Rule = Rule.Always;

        [Tooltip("Time Window: open from this minute of the raid...")]
        [SerializeField] private float m_OpenFromMinute = 0f;
        [Tooltip("...until this minute")]
        [SerializeField] private float m_OpenUntilMinute = 999f;

        [Tooltip("Chance: how likely this exit is open this raid (0-1)")]
        [Range(0f, 1f)]
        [SerializeField] private float m_Chance = 0.5f;

        [Tooltip("Needs Item: the player must carry one of these")]
        [SerializeField] private Item m_RequiredItem;
        [SerializeField] private bool m_ConsumeItem = true;

        [Tooltip("Show this exit in the HUD's list even while it's closed")]
        [SerializeField] private bool m_ShowWhenClosed = true;

        // MEMBERS: -------------------------------------------------------------------------------

        [NonSerialized] private bool m_RolledOpen = true;

        // PROPERTIES: ----------------------------------------------------------------------------

        public string Name => this.m_PointName;
        public float ExtractTime => Mathf.Max(0f, this.m_ExtractTime);
        public float Progress { get; private set; }
        public bool PlayerInside { get; private set; }
        public bool ShowWhenClosed => this.m_ShowWhenClosed;
        public Rule OpenRule => this.m_Rule;

        // INITIALIZERS: --------------------------------------------------------------------------

        private void OnEnable()
        {
            if (!ALL.Contains(this)) ALL.Add(this);
        }

        private void OnDisable() => ALL.Remove(this);

        internal void OnRaidStart()
        {
            this.m_RolledOpen = this.m_Rule != Rule.Chance || UnityEngine.Random.value <= this.m_Chance;
            this.Progress = 0f;
        }

        // UPDATE: --------------------------------------------------------------------------------

        private void Update()
        {
            RaidDirector director = RaidDirector.Active;
            if (director == null || director.IsEnding)
            {
                this.PlayerInside = false;
                return;
            }

            GameObject player = director.Player;
            this.PlayerInside = player != null && this.Contains(player.transform.position);

            if (!this.PlayerInside || !this.IsOpen(director, out _))
            {
                this.Progress = 0f;
                return;
            }

            this.Progress += Time.deltaTime;
            if (this.Progress < this.ExtractTime) return;

            if (this.m_Rule == Rule.NeedsItem && this.m_ConsumeItem && this.m_RequiredItem != null)
            {
                Bag bag = PlayerBag(player);
                if (bag != null) bag.Content.RemoveType(this.m_RequiredItem);
            }

            director.Extract(this.m_PointName);
        }

        // PUBLIC METHODS: ------------------------------------------------------------------------

        /// <summary>Is the exit usable right now? 'reason' says why not (for the HUD).</summary>
        public bool IsOpen(RaidDirector director, out string reason)
        {
            reason = string.Empty;
            switch (this.m_Rule)
            {
                case Rule.Always:
                    return true;

                case Rule.TimeWindow:
                {
                    float minute = director != null ? director.Elapsed / 60f : 0f;
                    if (minute < this.m_OpenFromMinute)
                    {
                        reason = $"opens in {Clock((this.m_OpenFromMinute - minute) * 60f)}";
                        return false;
                    }

                    if (minute >= this.m_OpenUntilMinute)
                    {
                        reason = "closed";
                        return false;
                    }

                    return true;
                }

                case Rule.Chance:
                    if (!this.m_RolledOpen) reason = "unavailable";
                    return this.m_RolledOpen;

                case Rule.NeedsItem:
                {
                    if (this.m_RequiredItem == null) return true;

                    Bag bag = PlayerBag(director != null ? director.Player : null);
                    bool has = bag != null && bag.Content.ContainsType(this.m_RequiredItem, 1);
                    if (!has) reason = $"needs {this.m_RequiredItem.Info.Name(bag != null ? bag.Args : null)}";
                    return has;
                }
            }

            return true;
        }

        public bool Contains(Vector3 point)
        {
            Vector3 offset = point - this.transform.position;
            offset.y = 0f;
            return offset.sqrMagnitude <= this.m_Radius * this.m_Radius;
        }

        public static string Clock(float seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{total / 60:00}:{total % 60:00}";
        }

        // PRIVATE METHODS: -----------------------------------------------------------------------

        private static Bag PlayerBag(GameObject player)
        {
            if (player == null) return null;
            Bag bag = player.GetComponent<Bag>();
            return bag != null ? bag : player.GetComponentInChildren<Bag>();
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.8f);
            Vector3 center = this.transform.position;
            const int segments = 40;
            Vector3 previous = center + new Vector3(this.m_Radius, 0f, 0f);
            for (int i = 1; i <= segments; ++i)
            {
                float angle = i / (float) segments * Mathf.PI * 2f;
                Vector3 next = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * this.m_Radius;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnEnterPlayMode]
        private static void ResetStatics() => ALL.Clear();
#endif
    }
}
