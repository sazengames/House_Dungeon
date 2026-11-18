using System;
using System.Collections.Generic;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using UnityEngine;

namespace DemonIncursion.Inventory
{
    /// <summary>
    /// Put it next to the Bag on anything that can be looted (a metal box, a dead raider...).
    /// The container window shows its Name and Icon in the side panel.
    /// Name From = Contents uses the item inside when there is only one kind (handy for a pile).
    /// Without this component the window shows the object's name.
    /// </summary>
    [AddComponentMenu("Game Creator/Inventory/Loot Container")]
    [DisallowMultipleComponent]
    public class LootContainer : MonoBehaviour
    {
        public enum Source { Fixed, Contents }

        // EXPOSED MEMBERS: -----------------------------------------------------------------------

        [SerializeField] private string m_ContainerName = "Container";
        [Tooltip("Picture shown in the container window (a crate, a body, a safe...)")]
        [SerializeField] private Sprite m_Icon;
        [Tooltip("Fixed: always the name and icon above. Contents: the item inside when there is only one kind")]
        [SerializeField] private Source m_NameFrom = Source.Fixed;

        [Tooltip("Destroy this object once it is empty and its window is closed")]
        [SerializeField] private bool m_DestroyWhenEmpty;

        // MEMBERS: -------------------------------------------------------------------------------

        [NonSerialized] private Bag m_Bag;
        [NonSerialized] private bool m_Listening;
        [NonSerialized] private bool m_HadItems;
        [NonSerialized] private bool m_Dirty = true;

        // PROPERTIES: ----------------------------------------------------------------------------

        public Bag Bag => this.m_Bag;
        public string DisplayName { get; private set; }
        public Sprite Icon { get; private set; }
        public bool IsEmpty { get; private set; } = true;

        public event Action EventChange;

        // INITIALIZERS: --------------------------------------------------------------------------

        private void Awake()
        {
            this.m_Bag = this.GetComponent<Bag>();
            if (this.m_Bag == null) this.m_Bag = this.GetComponentInChildren<Bag>(true);

            this.DisplayName = this.m_ContainerName;
            this.Icon = this.m_Icon;
        }

        private void OnEnable()
        {
            this.Listen(true);
            this.m_Dirty = true;
        }

        private void OnDisable() => this.Listen(false);

        private void Listen(bool on)
        {
            if (this.m_Bag == null || this.m_Bag.Content == null || on == this.m_Listening) return;

            if (on) this.m_Bag.Content.EventChange += this.OnChange;
            else this.m_Bag.Content.EventChange -= this.OnChange;
            this.m_Listening = on;
        }

        private void OnChange() => this.m_Dirty = true;

        private void LateUpdate()
        {
            if (!this.m_Listening) this.Listen(true);

            if (this.m_Dirty)
            {
                this.m_Dirty = false;
                this.Refresh();
            }

            if (this.m_DestroyWhenEmpty && this.m_HadItems && this.IsEmpty &&
                this.m_Bag != null && !this.IsShown())
            {
                Destroy(this.gameObject);
            }
        }

        // A window can show this bag even when the bag's own UI flag says closed (e.g. after
        // the inventory next to it was closed), so look for any open window on this bag.
        private bool IsShown()
        {
            if (this.m_Bag.IsUIOpen) return true;
            foreach (GameCreator.Runtime.Inventory.UnityUI.TBagUI window in
                     FindObjectsByType<GameCreator.Runtime.Inventory.UnityUI.TBagUI>())
            {
                if (window != null && window.isActiveAndEnabled && window.Bag == this.m_Bag) return true;
            }

            return false;
        }

        // PUBLIC METHODS: ------------------------------------------------------------------------

        public void Refresh()
        {
            List<Cell> cells = new List<Cell>();
            if (this.m_Bag != null && this.m_Bag.Content != null)
            {
                foreach (Cell cell in this.m_Bag.Content.CellList)
                {
                    if (cell != null && !cell.Available && cell.Item != null) cells.Add(cell);
                }
            }

            this.IsEmpty = cells.Count == 0;
            if (!this.IsEmpty) this.m_HadItems = true;

            this.DisplayName = this.m_ContainerName;
            this.Icon = this.m_Icon;

            if (this.m_NameFrom == Source.Contents && !this.IsEmpty)
            {
                HashSet<Item> kinds = new HashSet<Item>();
                int total = 0;
                foreach (Cell cell in cells)
                {
                    kinds.Add(cell.Item);
                    total += cell.Count;
                }

                if (kinds.Count == 1)
                {
                    Args args = this.m_Bag.Args;
                    string itemName = cells[0].Item.Info.Name(args);
                    if (!string.IsNullOrEmpty(itemName)) this.DisplayName = total > 1 ? $"{itemName} x{total}" : itemName;

                    Sprite sprite = cells[0].Item.Info.Sprite(args);
                    if (sprite != null) this.Icon = sprite;
                }
            }

            this.EventChange?.Invoke();
        }
    }
}
