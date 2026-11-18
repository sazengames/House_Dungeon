using System;
using System.Collections;
using GameCreator.Runtime.Inventory;
using UnityEngine;

namespace DemonIncursion.Raid
{
    /// <summary>
    /// Put it next to a Bag that must travel between the hub and raids. Use the same Key for the
    /// same bag in every scene: "player" on the player's inventory, "pouch" on the secure pouch,
    /// "stash" on the hub stash. Lose On Death empties the bag after dying or missing extraction.
    /// </summary>
    [AddComponentMenu("Game Creator/Inventory/Raid Bag Persistence")]
    [DisallowMultipleComponent]
    public class RaidBagPersistence : MonoBehaviour
    {
        [SerializeField] private string m_Key = "player";
        [Tooltip("Empty this bag after dying or not extracting in time (the player's inventory)")]
        [SerializeField] private bool m_LoseOnDeath = true;

        [NonSerialized] private Bag m_Bag;
        [NonSerialized] private bool m_Restored;

        public string Key => this.m_Key;
        public bool LoseOnDeath => this.m_LoseOnDeath;

        public Bag Bag
        {
            get
            {
                if (this.m_Bag == null) this.m_Bag = this.GetComponent<Bag>();
                if (this.m_Bag == null) this.m_Bag = this.GetComponentInChildren<Bag>(true);
                return this.m_Bag;
            }
        }

        private void OnEnable() => RaidSession.Register(this);

        // Game Creator fills bags with their starting items in Awake; restore after that.
        private IEnumerator Start()
        {
            yield return null;
            RaidSession.Restore(this.m_Key, this.Bag);
            this.m_Restored = true;
        }

        private void OnDisable() => RaidSession.Unregister(this);

        // Leaving the scene any other way (Game Creator's Load Scene) still remembers the bag.
        private void OnDestroy()
        {
            if (this.m_Restored && this.Bag != null) RaidSession.Capture(this.m_Key, this.Bag);
        }
    }
}
