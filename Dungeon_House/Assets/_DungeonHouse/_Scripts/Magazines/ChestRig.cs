// DEMON INCURSION: chest rig (reload plan, phase 2).
// A rig is an equippable item with a "mag-pockets" number property. Its pockets are a second
// GC2 Bag on the player (the Rig Bag) that only takes magazines; it has one row per pocket.
// Reloads take magazines from the rig first at normal speed, and from the backpack only when
// the rig has nothing fuller, at Backpack Reload Speed. Taking the rig off (or swapping to a
// smaller one) moves the magazines from the lost pockets into the backpack, or the floor.
using System;
using System.Collections;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using UnityEngine;

namespace DemonIncursion
{
    [AddComponentMenu("Game Creator/Inventory/Chest Rig")]
    [DisallowMultipleComponent]
    public class ChestRig : MonoBehaviour
    {
        [Tooltip("The player's main bag. Empty = the Bag on this object")]
        [SerializeField] private Bag m_Backpack;

        [Tooltip("A Grid Bag on a child object that holds the rig's pockets: Width 1, Height 1. " +
                 "If it has Bag Grid Rules, Max Height must be at least the biggest rig's pockets")]
        [SerializeField] private Bag m_RigBag;

        [Tooltip("Number property on rig items: how many magazine pockets they give")]
        [SerializeField] private string m_PocketsProperty = "mag-pockets";

        [Tooltip("Reload speed when the magazine comes from the backpack (1 = normal, 0.6 = 40% slower)")]
        [SerializeField] private PropertyGetDecimal m_BackpackReloadSpeed = GetDecimalDecimal.Create(0.6f);

        private static readonly Dictionary<Bag, ChestRig> ByRigBag = new Dictionary<Bag, ChestRig>();

        public static event Action<ChestRig> EventChange;

        [NonSerialized] private bool m_Started;
        [NonSerialized] private bool m_RefreshQueued;
        [NonSerialized] private bool m_Busy;

        // PROPERTIES: ----------------------------------------------------------------------------

        public Bag Backpack => this.m_Backpack != null ? this.m_Backpack : this.GetComponent<Bag>();
        public Bag RigBag => this.m_RigBag;

        /// <summary>Pockets the equipped rig gives (0 = no rig).</summary>
        [field: NonSerialized] public int Pockets { get; private set; }
        public bool HasRig => this.Pockets > 0;

        // not saved by Unity: a RuntimeItem can't be created while Unity serializes the component
        [field: NonSerialized] public RuntimeItem EquippedRig { get; private set; }

        public float BackpackReloadSpeed(Args args) => (float) this.m_BackpackReloadSpeed.Get(args);

        // STATIC: --------------------------------------------------------------------------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            ByRigBag.Clear();
            EventChange = null;
            BagContentGrid.DemonCanAccept = Accepts;
        }

        public static ChestRig Of(Character character)
        {
            if (character == null) return null;
            ChestRig rig = character.GetComponent<ChestRig>();
            if (rig != null) return rig;
            rig = character.GetComponentInChildren<ChestRig>();
            return rig != null ? rig : null;
        }

        public static ChestRig OfRigBag(Bag bag) =>
            bag != null && ByRigBag.TryGetValue(bag, out ChestRig rig) && rig != null ? rig : null;

        // The rig bag only takes magazines, and nothing at all without a rig on.
        private static bool Accepts(Bag bag, RuntimeItem item)
        {
            ChestRig rig = OfRigBag(bag);
            if (rig == null || rig.m_Busy) return true;
            return rig.HasRig && MagazineInventory.IsMagazine(item);
        }

        // LIFECYCLE: -----------------------------------------------------------------------------

        private void Awake()
        {
            if (this.m_RigBag != null) ByRigBag[this.m_RigBag] = this;
        }

        private void Start()
        {
            Bag backpack = this.Backpack;
            if (backpack == null || this.m_RigBag == null)
            {
                Debug.LogWarning("[Chest Rig] Needs a Backpack bag and a Rig Bag.", this);
                return;
            }

            if (backpack == this.m_RigBag)
            {
                Debug.LogWarning("[Chest Rig] The Rig Bag must be a different Bag from the backpack.", this);
                return;
            }

            backpack.Equipment.EventEquip += this.OnEquipmentChange;
            backpack.Equipment.EventUnequip += this.OnEquipmentChange;
            this.m_Started = true;

            // saved bags may still be loading: never spill on the first refresh
            this.StartCoroutine(this.RefreshLater(false));
        }

        private void OnDestroy()
        {
            if (this.m_RigBag != null && ByRigBag.TryGetValue(this.m_RigBag, out ChestRig rig) && rig == this)
            {
                ByRigBag.Remove(this.m_RigBag);
            }

            Bag backpack = this.Backpack;
            if (this.m_Started && backpack != null)
            {
                backpack.Equipment.EventEquip -= this.OnEquipmentChange;
                backpack.Equipment.EventUnequip -= this.OnEquipmentChange;
            }
        }

        private void OnEquipmentChange(RuntimeItem item, int slot)
        {
            if (this.m_RefreshQueued || !this.isActiveAndEnabled) return;
            this.StartCoroutine(this.RefreshLater(true));
        }

        private IEnumerator RefreshLater(bool allowSpill)
        {
            this.m_RefreshQueued = true;
            yield return null; // let the equip / unequip finish first
            this.m_RefreshQueued = false;
            this.Refresh(allowSpill);
        }

        // REFRESH: -------------------------------------------------------------------------------

        /// <summary>
        /// Reads the equipped rig and sizes the pockets to it. With allowSpill, magazines in
        /// pockets the rig no longer has go to the backpack (or the floor).
        /// </summary>
        public void Refresh(bool allowSpill)
        {
            Bag backpack = this.Backpack;
            if (backpack == null || this.m_RigBag == null) return;

            this.Pockets = this.ReadPockets(backpack, out RuntimeItem rigItem);
            this.EquippedRig = rigItem;

            // heal magazines left without a square by an earlier resize
            if (this.m_RigBag.Content is BagContentGrid grid) grid.RehomeCutOffItems();

            if (allowSpill) this.SpillBeyond(this.Pockets);

            int width = Mathf.Max(1, this.m_RigBag.Shape.MaxWidth);
            int wanted = Mathf.Max(1, Mathf.CeilToInt(this.Pockets / (float) width));
            wanted = Mathf.Max(wanted, this.LastUsedRow() + 1); // never cut off pockets still holding magazines

            int current = this.m_RigBag.Shape.MaxHeight; // the bag's own Height (the grid can lag behind after a load)
            if (wanted > current)
            {
                if (!this.m_RigBag.Shape.IncreaseHeight(wanted - current))
                {
                    Debug.LogWarning($"[Chest Rig] The Rig Bag can't grow to {wanted} rows: raise Max Height " +
                                     "on its Bag Grid Rules.", this.m_RigBag);
                }
            }
            else if (wanted < current)
            {
                this.m_RigBag.Shape.DecreaseHeight(current - wanted);
            }

            EventChange?.Invoke(this);
        }

        private int ReadPockets(Bag backpack, out RuntimeItem rigItem)
        {
            rigItem = null;
            int best = 0;

            for (int i = 0; i < backpack.Equipment.Count; ++i)
            {
                RuntimeItem item;
                try
                {
                    IdString id = backpack.Equipment.GetSlotRootRuntimeItemID(i);
                    if (string.IsNullOrEmpty(id.String)) continue;
                    item = backpack.Content.GetRuntimeItem(id);
                }
                catch
                {
                    continue;
                }

                if (!MagazineInventory.AssetProp(item, this.m_PocketsProperty, out RuntimeProperty pockets)) continue;

                int count = Mathf.Max(0, Mathf.RoundToInt(pockets.Number));
                if (count <= best) continue;

                best = count;
                rigItem = item;
            }

            return best;
        }

        // Pocket number of a cell: left to right, top to bottom.
        private int PocketIndex(Vector2Int position) =>
            position.y * Mathf.Max(1, this.m_RigBag.Shape.MaxWidth) + position.x;

        private int LastUsedRow()
        {
            int last = -1;
            foreach (Cell cell in this.m_RigBag.Content.CellList)
            {
                if (cell == null || cell.Available) continue;
                Vector2Int position = this.m_RigBag.Content.FindPosition(cell.RootRuntimeItemID);
                if (position != TBagContent.INVALID) last = Mathf.Max(last, position.y + cell.RootRuntimeItem.GridHeight - 1);
            }

            return last;
        }

        private void SpillBeyond(int pockets)
        {
            List<RuntimeItem> spill = new List<RuntimeItem>();
            foreach (Cell cell in this.m_RigBag.Content.CellList)
            {
                if (cell == null || cell.Available) continue;

                Vector2Int position = this.m_RigBag.Content.FindPosition(cell.RootRuntimeItemID);
                bool lost = position == TBagContent.INVALID || this.PocketIndex(position) >= pockets;
                bool wrongItem = !MagazineInventory.IsMagazine(cell.RootRuntimeItem);
                if (lost || wrongItem) spill.AddRange(AllIn(cell));
            }

            if (spill.Count == 0) return;

            Character character = this.GetComponentInParent<Character>();
            Bag backpack = this.Backpack;

            this.m_Busy = true;
            try
            {
                foreach (RuntimeItem item in spill)
                {
                    if (this.m_RigBag.Content.Remove(item) == null) continue;
                    if (!MagazineInventory.Store(item, backpack, null))
                    {
                        MagazineInventory.DropAtFeet(character, backpack, item);
                    }
                }
            }
            finally
            {
                this.m_Busy = false;
            }
        }

        private static List<RuntimeItem> AllIn(Cell cell)
        {
            List<RuntimeItem> items = new List<RuntimeItem>();
            foreach (IdString id in cell.List)
            {
                RuntimeItem item = cell.Get(id);
                if (item != null) items.Add(item);
            }

            return items;
        }

        // POCKETS: -------------------------------------------------------------------------------

        public int UsedPockets()
        {
            int used = 0;
            if (this.m_RigBag == null) return 0;

            foreach (Cell cell in this.m_RigBag.Content.CellList)
            {
                if (cell != null && !cell.Available) used++;
            }

            return used;
        }

        public int FreePockets() => Mathf.Max(0, this.Pockets - this.UsedPockets());

        /// <summary>Puts a magazine (already out of any bag) into a free pocket.</summary>
        public bool TryAddToPocket(RuntimeItem magazine)
        {
            if (!this.HasRig || !MagazineInventory.IsMagazine(magazine) || this.m_RigBag == null) return false;
            if (this.FreePockets() <= 0) return false;
            return this.m_RigBag.Content.Add(magazine, false) != TBagContent.INVALID;
        }
    }
}
