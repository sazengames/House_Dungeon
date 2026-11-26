using System;
using System.Collections.Generic;
using GameCreator.Runtime.Common;
using UnityEngine;

namespace GameCreator.Runtime.Inventory
{
    [Serializable]
    public class BagContentGrid : TBagContent
    {
        [Serializable]
        public class Matrix : TSerializableMatrix2D<IdString>
        {
            public Matrix() : base() 
            { }
            
            public Matrix(int width, int height) : base(width, height) 
            { }
        }
        
        // EXPOSED MEMBERS: -----------------------------------------------------------------------

        [SerializeField] private Cells m_Cells = new Cells();
        [SerializeField] private Stack m_Stack = new Stack();
        [SerializeField] private Matrix m_Matrix = new Matrix();

        // DEMON INCURSION: hidden rows and rotation -----------------------------------------------
        [NonSerialized] private BagGridRules m_Rules;
        [NonSerialized] private bool m_AllowHidden;
        [NonSerialized] private bool m_Syncing;

        // DEMON INCURSION: lets our code refuse items in a bag (the chest rig only takes
        // magazines). Not asked while a saved bag is loading.
        public static Func<Bag, RuntimeItem, bool> DemonCanAccept;
        private bool Refuses(RuntimeItem runtimeItem) =>
            !this.m_AllowHidden && DemonCanAccept != null && runtimeItem != null && !DemonCanAccept(this.Bag, runtimeItem);
        
        // PROPERTIES: ----------------------------------------------------------------------------

        public override List<Cell> CellList => new List<Cell>(this.m_Cells.Values);

        public override List<Bucket> RuntimeItemsClone
        {
            get
            {
                List<Bucket> result = new List<Bucket>();
                for (int i = 0; i < this.m_Matrix.MatrixHeight; ++i)
                {
                    for (int j = 0; j < this.m_Matrix.MatrixWidth; ++j)
                    {
                        bool valid = this.m_Matrix.TryGet(j, i, out IdString rootRuntimeItemId);
                        if (!valid) continue;

                        if (this.m_Cells.TryGetValue(rootRuntimeItemId, out Cell cell))
                        {
                            RuntimeItem[] runtimeItems = new RuntimeItem[cell.Count];
                            List<IdString> cellRuntimeItemIds = cell.List;
                            for (int k = 0; k < cellRuntimeItemIds.Count; ++k)
                            {
                                RuntimeItem runtimeItemCopy = cell.Get(cellRuntimeItemIds[k]);
                                runtimeItems[k] = CloneUtils.Deep(runtimeItemCopy);
                            }
                            
                            result.Add(new Bucket(runtimeItems));
                        }
                        else
                        {
                            RuntimeItem[] runtimeItems = Array.Empty<RuntimeItem>();
                            result.Add(new Bucket(runtimeItems));
                        }
                    }
                }

                return result;
            }
        }
        
        public override bool CellsAsChunks => true;

        // INITIALIZERS: --------------------------------------------------------------------------

        public override void OnAwake(Bag bag)
        {
            base.OnAwake(bag);

            // DEMON INCURSION: the matrix also holds the hidden rows under the visible grid.
            this.m_Rules = bag.GetComponent<BagGridRules>();
            
            this.m_Matrix = new Matrix(
                this.Bag.Shape.MaxWidth, 
                this.Bag.Shape.MaxHeight + this.HiddenRows
            );

            this.Bag.Equipment.EventChange -= this.OnEquipmentChange;
            this.Bag.Equipment.EventChange += this.OnEquipmentChange;
        }

        // CHECKERS: ------------------------------------------------------------------------------

        public override bool IsAvailable(Vector2Int position, Vector2Int size)
        {
            for (int offsetX = 0; offsetX < size.x; ++offsetX)
            {
                for (int offsetY = 0; offsetY < size.y; ++offsetY)
                {
                    int positionX = position.x + offsetX;
                    int positionY = position.y + offsetY;

                    bool exists = this.m_Matrix.TryGet(
                        positionX,
                        positionY,
                        out IdString runtimeItemID
                    );

                    if (!exists) return false;
                    if (!string.IsNullOrEmpty(runtimeItemID.String)) return false;
                }
            }

            return true;
        }

        public override bool CanAdd(RuntimeItem runtimeItem, bool allowStack)
        {
            if (runtimeItem == null) return false;
            if (this.Refuses(runtimeItem)) return false; // DEMON INCURSION
            if (this.m_Cells.ContainsKey(runtimeItem.RuntimeID)) return false;
            if (this.m_Stack.ContainsKey(runtimeItem.RuntimeID)) return false;

            foreach (KeyValuePair<IdString, Cell> entry in this.m_Cells)
            {
                if (allowStack && entry.Value.CanStack(runtimeItem)) return true;
            }

            Vector2Int position = this.FindAvailableSpace(runtimeItem);
            return position != INVALID;
        }

        public override bool CanAddType(Item item, bool allowStack)
        {
            if (item == null) return false;
            
            RuntimeItem tempRuntimeItem = new RuntimeItem(item);
            return this.CanAdd(tempRuntimeItem, allowStack);
        }

        public override bool CanMove(Vector2Int positionA, Vector2Int positionB, bool allowStack)
        {
            Vector2Int rootPositionSource = this.FindRoot(positionA);
            Vector2Int rootPositionTarget = positionB - (positionA - rootPositionSource);
            
            Cell cellA = this.GetContent(positionA);
            if (cellA == null || cellA.Available) return false;
            
            bool isAvailable = this.IsAvailableFor(cellA.RootRuntimeItem, rootPositionTarget, cellA.RootRuntimeItemID);
            if (isAvailable) return true;
            
            Cell cellB = this.GetContent(positionB);
            if (cellB == null || cellB.Available) return false;
            
            if (cellA.RootRuntimeItemID == cellB.RootRuntimeItemID) return false;
            return allowStack && cellB.CanStack(cellA.RootRuntimeItem);
        }

        public override bool Contains(IdString runtimeItemID)
        {
            runtimeItemID = this.FindStackRoot(runtimeItemID);
            return this.m_Cells.ContainsKey(runtimeItemID);
        }

        public override bool Contains(RuntimeItem runtimeItem)
        {
            return runtimeItem != null && this.Contains(runtimeItem.RuntimeID);
        }

        public override bool ContainsType(Item item, int amount)
        {
            int count = 0;
            foreach (KeyValuePair<IdString, Cell> entry in this.m_Cells)
            {
                if (entry.Value.Available) continue;
                if (entry.Value.ContainsType(item.ID))
                {
                    count += entry.Value.Count;
                    if (count >= amount) return true;
                }
            }

            return false;
        }

        // GETTERS: -------------------------------------------------------------------------------

        public override RuntimeItem GetRuntimeItem(IdString runtimeItemID)
        {
            if (this.m_Stack.TryGetValue(runtimeItemID, out IdString rootRuntimeItemID))
            {
                return this.m_Cells[rootRuntimeItemID].Get(runtimeItemID);
            }

            return this.m_Cells.TryGetValue(runtimeItemID, out Cell cell)
                ? cell.Get(runtimeItemID)
                : null;
        }

        public override Cell GetContent(Vector2Int position)
        {
            if (!this.m_Matrix.TryGet(position, out IdString runtimeItemID)) return null;
            return this.m_Cells.TryGetValue(runtimeItemID, out Cell cell) ? cell : null;
        }

        public override Vector2Int FindPosition(IdString runtimeItemID)
        {
            runtimeItemID = this.FindStackRoot(runtimeItemID);
            for (int i = 0; i < this.m_Matrix.MatrixWidth; ++i)
            {
                for (int j = 0; j < this.m_Matrix.MatrixHeight; ++j)
                {
                    IdString matrixRuntimeItemID = this.m_Matrix[i, j];
                    if (matrixRuntimeItemID.Hash == runtimeItemID.Hash)
                    {
                        return new Vector2Int(i, j);
                    }
                }
            }

            return INVALID;
        }

        public override Vector2Int FindStartPosition(Vector2Int position)
        {
            return this.FindRoot(position);
        }
        
        public override int CountFreeSpaces()
        {
            if (this.Bag.Shape.HasInfiniteWidth) return int.MaxValue;
            if (this.Bag.Shape.HasInfiniteHeight) return int.MaxValue;

            int freeSpaces = 0;
            for (int i = 0; i < this.m_Matrix.MatrixWidth; ++i)
            {
                for (int j = 0; j < this.VisibleHeight; ++j) // DEMON INCURSION: hidden rows don't count
                {
                    if (this.m_Matrix[i, j] == IdString.EMPTY)
                    {
                        freeSpaces += 1;
                    }
                }
            }

            return freeSpaces;
        }

        // SETTERS: -------------------------------------------------------------------------------

        public override bool Move(Vector2Int positionA, Vector2Int positionB, bool allowStack)
        {
            Vector2Int rootPositionSource = this.FindRoot(positionA);
            Vector2Int rootPositionTarget = positionB - (positionA - rootPositionSource);
            
            if (rootPositionSource == INVALID) return false;
            if (!this.CanMove(positionA, positionB, allowStack)) return false;
            
            Cell cellA = this.GetContent(positionA);
            Cell cellB = this.GetContent(positionB);
            
            if (allowStack && cellB != null && cellA != cellB)
            {
                while (cellA.Count > 0 && this.CanMove(positionA, positionB, true))
                {
                    RuntimeItem removeRuntimeItem = this.Remove(positionA);
                    this.Add(removeRuntimeItem, positionB, true);
                }

                return true;
            }

            int width = cellA.RootRuntimeItem.GridWidth;   // DEMON INCURSION: rotation
            int height = cellA.RootRuntimeItem.GridHeight;
            
            IdString rootRuntimeID = this.m_Matrix[rootPositionSource];

            for (int i = 0; i < width; ++i)
            {
                for (int j = 0; j < height; ++j)
                {
                    Vector2Int offset = new Vector2Int(i, j);
                    this.m_Matrix[rootPositionSource + offset] = IdString.EMPTY;
                }
            }
            
            for (int i = 0; i < width; ++i)
            {
                for (int j = 0; j < height; ++j)
                {
                    Vector2Int offset = new Vector2Int(i, j);
                    this.m_Matrix[rootPositionTarget + offset] = rootRuntimeID;
                }
            }

            this.ExecuteEventChange();
            return true;
        }

        public override bool Add(RuntimeItem runtimeItem, Vector2Int position, bool allowStack)
        {
            if (runtimeItem == null) return false;
            if (this.Refuses(runtimeItem)) return false; // DEMON INCURSION
            if (this.Contains(runtimeItem)) return false;

            RuntimeItem.Bag_LastItemAttemptedAdd = runtimeItem;
            
            IdString rootRuntimeItemID = this.m_Matrix[position];
            if (this.m_Cells.TryGetValue(rootRuntimeItemID, out Cell cell))
            {
                // DEMON INCURSION: a stack always shares the rotation of its first item.
                bool wasRotated = runtimeItem.IsRotated;
                runtimeItem.IsRotated = cell.RootRuntimeItem != null && cell.RootRuntimeItem.IsRotated;

                if (cell.Add(runtimeItem, allowStack))
                {
                    this.m_Stack[runtimeItem.RuntimeID] = rootRuntimeItemID;
                    
                    runtimeItem.Bag = this.Bag;
                    RuntimeItem.Bag_LastItemAdded = runtimeItem;
            
                    this.ExecuteEventAdd(runtimeItem);
                    this.ExecuteEventChange();
                    
                    return true;
                }

                runtimeItem.IsRotated = wasRotated;
            }
            
            IdString runtimeItemID = runtimeItem.RuntimeID;
            if (!this.IsAvailableFor(runtimeItem, position, runtimeItemID)) return false;
            
            this.m_Cells.Add(runtimeItemID, new Cell(runtimeItem));
            
            int width = runtimeItem.GridWidth;   // DEMON INCURSION: rotation
            int height = runtimeItem.GridHeight;

            for (int i = 0; i < width; ++i)
            {
                for (int j = 0; j < height; ++j)
                {
                    Vector2Int offset = new Vector2Int(i, j);
                    this.m_Matrix[position + offset] = runtimeItemID;
                }
            }

            runtimeItem.Bag = this.Bag;
            RuntimeItem.Bag_LastItemAdded = runtimeItem;
            
            this.ExecuteEventAdd(runtimeItem);
            this.ExecuteEventChange();

            return true;
        }

        public override Vector2Int Add(RuntimeItem runtimeItem, bool allowStack)
        {
            if (this.Refuses(runtimeItem)) return INVALID; // DEMON INCURSION
            for (int i = 0; i < this.m_Matrix.MatrixWidth; ++i)
            {
                for (int j = 0; j < this.VisibleHeight; ++j) // DEMON INCURSION: never stack into hidden rows
                {
                    Vector2Int stackPosition = new Vector2Int(i, j);
                    IdString parentRuntimeItemID = this.m_Matrix[stackPosition];
                    if (this.m_Cells.TryGetValue(parentRuntimeItemID, out Cell cell))
                    {
                        if (allowStack && cell.CanStack(runtimeItem))
                        {
                            return this.Add(runtimeItem, stackPosition, true)
                                ? stackPosition
                                : INVALID;
                        }
                    }
                }
            }
            
            Vector2Int availablePosition = this.FindAvailableSpace(runtimeItem, out bool needsRotation);
            if (availablePosition == INVALID) return INVALID;

            // DEMON INCURSION: turn the item if that's the only way it fits.
            if (needsRotation) runtimeItem.IsRotated = !runtimeItem.IsRotated;
            
            return this.Add(runtimeItem, availablePosition, allowStack)
                ? availablePosition
                : INVALID;
        }

        public override RuntimeItem AddType(Item item, Vector2Int position, bool allowStack)
        {
            if (item == null) return null;

            RuntimeItem runtimeItem = item.CreateRuntimeItem(this.Bag.Args);
            return this.Add(runtimeItem, position, allowStack)
                ? runtimeItem
                : null;
        }

        public override RuntimeItem AddType(Item item, bool allowStack)
        {
            if (item == null) return null;
            
            RuntimeItem runtimeItem = item.CreateRuntimeItem(this.Bag.Args);
            return this.Add(runtimeItem, allowStack) != INVALID
                ? runtimeItem
                : null;
        }

        public override RuntimeItem Remove(Vector2Int position)
        {
            return this.Remove(position, null);
        }

        public override RuntimeItem Remove(RuntimeItem runtimeItem)
        {
            if (runtimeItem == null) return null;
            
            Vector2Int position = this.FindPosition(runtimeItem.RuntimeID);
            return position != INVALID ? this.Remove(position, runtimeItem) : null;
        }

        public override RuntimeItem RemoveType(Item item)
        {
            if (item == null) return null;

            foreach (KeyValuePair<IdString, Cell> entry in this.m_Cells)
            {
                if (entry.Value.Available) continue;
                if (entry.Value.ContainsType(item.ID))
                {
                    Vector2Int position = this.FindPosition(entry.Value.RootRuntimeItemID);
                    if (position != INVALID) return this.Remove(position);
                }
            }
            
            for (int i = 0; i < this.m_Matrix.MatrixWidth; ++i)
            {
                for (int j = 0; j < this.m_Matrix.MatrixHeight; ++j)
                {
                    IdString rootRuntimeItemID = this.m_Matrix[i, j];
                    if (this.m_Cells.TryGetValue(rootRuntimeItemID, out Cell cell))
                    {
                        if (cell.Available) continue;
                        if (cell.Item.ID.Hash == item.ID.Hash)
                        {
                            Vector2Int position = new Vector2Int(i, j);
                            return this.Remove(position);
                        }
                    }
                }
            }
        
            return null;
        }

        public override void Sort(Func<int, int, int> comparison)
        { }
        
        // PROTECTED METHODS: ---------------------------------------------------------------------

        protected override void OnChangeShape()
        {
            base.OnChangeShape();

            // DEMON INCURSION: the hidden rows stay under the visible grid when it grows.
            int hiddenRows = this.HiddenRows;
            int oldVisible = this.m_Matrix.MatrixHeight - hiddenRows;
            int newVisible = this.Bag.Shape.MaxHeight;

            Matrix matrix = new Matrix(
                this.Bag.Shape.MaxWidth, 
                newVisible + hiddenRows
            );

            int width = Mathf.Min(this.m_Matrix.MatrixWidth, matrix.MatrixWidth);
            int height = Mathf.Min(Mathf.Max(0, oldVisible), newVisible);

            for (int i = 0; i < width; ++i)
            {
                for (int j = 0; j < height; ++j)
                {
                    matrix[i, j] = this.m_Matrix[i, j];
                }

                for (int k = 0; k < hiddenRows; ++k)
                {
                    int from = oldVisible + k;
                    if (from < 0 || from >= this.m_Matrix.MatrixHeight) continue;
                    matrix[i, newVisible + k] = this.m_Matrix[i, from];
                }
            }

            this.m_Matrix = matrix;
            this.RehomeCutOffItems(); // DEMON INCURSION
        }

        // DEMON INCURSION: when the bag shrinks, items whose squares were cut off would stay listed
        // without a place (they can't be found, moved or removed). Give them a free place instead;
        // what doesn't fit goes to DemonCutOff (dropped next to the wearer) or is dropped by GC2.
        public static Action<Bag, RuntimeItem> DemonCutOff;

        public void RehomeCutOffItems()
        {
            List<Cell> cutOff = new List<Cell>();
            foreach (Cell cell in this.m_Cells.Values)
            {
                if (cell == null || cell.Available) continue;
                if (this.FindPosition(cell.RootRuntimeItemID) == INVALID) cutOff.Add(cell);
            }

            if (cutOff.Count == 0) return;

            List<RuntimeItem> items = new List<RuntimeItem>();
            foreach (Cell cell in cutOff)
            {
                foreach (IdString id in new List<IdString>(cell.List))
                {
                    RuntimeItem item = cell.Get(id);
                    if (item != null) items.Add(item);
                    this.m_Stack.Remove(id);
                }

                this.m_Cells.Remove(cell.RootRuntimeItemID);
            }

            foreach (RuntimeItem item in items)
            {
                bool allow = this.m_AllowHidden;
                this.m_AllowHidden = true; // it was already in this bag: don't let DemonCanAccept refuse it
                bool placed = this.Add(item, true) != INVALID;
                this.m_AllowHidden = allow;
                if (placed) continue;

                item.Bag = null;
                Debug.LogWarning($"[Bag] '{item.Item.name}' had no room after '{this.Bag.name}' got smaller and was taken out.", this.Bag);
                if (DemonCutOff != null) DemonCutOff(this.Bag, item);
                else if (item.Item.HasPrefab && item.Item.CanDrop)
                {
                    Transform origin = this.Bag.Wearer != null ? this.Bag.Wearer.transform : this.Bag.transform;
                    Item.Drop(item, origin.position + origin.forward * 0.5f, Quaternion.identity);
                }
            }

            this.ExecuteEventChange();
        }

        // DEMON INCURSION: PUBLIC API ------------------------------------------------------------

        /// <summary>Rows under the visible grid that hold equipped items (see Bag Grid Rules).</summary>
        public int HiddenRows => this.m_Rules != null ? this.m_Rules.HiddenRows : 0;

        /// <summary>Rows the player can see and use.</summary>
        public int VisibleHeight => Math.Max(0, this.m_Matrix.MatrixHeight - this.HiddenRows);

        public bool RotationAllowed => this.m_Rules == null || this.m_Rules.AllowRotation;

        public bool IsHiddenPosition(Vector2Int position) => position.y >= this.VisibleHeight;

        /// <summary>Can the item at this position turn 90 degrees where it is?</summary>
        public bool CanRotate(Vector2Int position)
        {
            if (!this.RotationAllowed) return false;

            Vector2Int root = this.FindRoot(position);
            if (root == INVALID) return false;

            Cell cell = this.GetContent(root);
            if (cell == null || cell.Available || !cell.RootRuntimeItem.CanRotate) return false;

            RuntimeItem item = cell.RootRuntimeItem;
            return this.IsAvailableFor(
                item.GridHeight, item.GridWidth, root,
                this.IsHiddenPosition(root), cell.RootRuntimeItemID
            );
        }

        /// <summary>Turns the item at this position 90 degrees, keeping its top-left corner.</summary>
        public bool Rotate(Vector2Int position)
        {
            if (!this.CanRotate(position)) return false;

            Vector2Int root = this.FindRoot(position);
            Cell cell = this.GetContent(root);

            this.Place(cell, root, root, !cell.RootRuntimeItem.IsRotated);
            this.ExecuteEventChange();
            return true;
        }

        /// <summary>Like CanMove, but the item lands turned the other way.</summary>
        public bool CanMoveRotated(Vector2Int positionA, Vector2Int positionB)
        {
            if (!this.RotationAllowed) return false;

            Vector2Int rootA = this.FindRoot(positionA);
            if (rootA == INVALID) return false;

            Cell cell = this.GetContent(rootA);
            if (cell == null || cell.Available || !cell.RootRuntimeItem.CanRotate) return false;

            RuntimeItem item = cell.RootRuntimeItem;
            Vector2Int target = RotatedRoot(item, positionA - rootA, positionB);

            return this.IsAvailableFor(
                item.GridHeight, item.GridWidth, target,
                false, cell.RootRuntimeItemID
            );
        }

        /// <summary>Moves the item so the grabbed square lands on positionB, turned 90 degrees.</summary>
        public bool MoveRotated(Vector2Int positionA, Vector2Int positionB)
        {
            if (!this.CanMoveRotated(positionA, positionB)) return false;

            Vector2Int rootA = this.FindRoot(positionA);
            Cell cell = this.GetContent(rootA);
            Vector2Int target = RotatedRoot(cell.RootRuntimeItem, positionA - rootA, positionB);

            this.Place(cell, rootA, target, !cell.RootRuntimeItem.IsRotated);
            this.ExecuteEventChange();
            return true;
        }

        /// <summary>Can the item be added with its top-left corner here, turned or not?</summary>
        public bool CanAddAt(RuntimeItem runtimeItem, Vector2Int position, bool rotated)
        {
            if (runtimeItem == null || runtimeItem.Item == null) return false;
            if (this.Refuses(runtimeItem)) return false; // DEMON INCURSION

            Cell cell = this.GetContent(position);
            if (cell != null && !cell.Available) return cell.CanStack(runtimeItem);

            bool turn = rotated && this.RotationAllowed && runtimeItem.CanRotate;
            Shape shape = runtimeItem.Item.Shape;

            return this.IsAvailableFor(
                turn ? shape.Height : shape.Width,
                turn ? shape.Width : shape.Height,
                position, false, runtimeItem.RuntimeID
            );
        }

        /// <summary>Adds the item with its top-left corner here, turned or not.</summary>
        public bool Add(RuntimeItem runtimeItem, Vector2Int position, bool allowStack, bool rotated)
        {
            if (runtimeItem == null) return false;

            bool previous = runtimeItem.IsRotated;
            runtimeItem.IsRotated = rotated && this.RotationAllowed && runtimeItem.CanRotate;

            if (this.Add(runtimeItem, position, allowStack)) return true;

            runtimeItem.IsRotated = previous;
            return false;
        }

        /// <summary>
        /// Sort button / hotkey: tops up partial stacks of the same item, then repacks the
        /// visible grid biggest items first, turning an item when that is the only way it fits.
        /// Equipped items in the hidden rows stay where they are. If the new layout can't hold
        /// everything, nothing moves. Returns true if anything changed.
        /// </summary>
        public bool SortAndStack()
        {
            if (this.Bag == null) return false;
            bool changed = this.MergeStacks();

            List<Cell> cells = new List<Cell>();
            Dictionary<IdString, Vector2Int> roots = new Dictionary<IdString, Vector2Int>();
            Dictionary<IdString, bool> turned = new Dictionary<IdString, bool>();

            foreach (Cell cell in this.m_Cells.Values)
            {
                if (cell == null || cell.Available) continue;

                Vector2Int root = this.FindPosition(cell.RootRuntimeItemID);
                if (root == INVALID || this.IsHiddenPosition(root)) continue;

                cells.Add(cell);
                roots[cell.RootRuntimeItemID] = root;
                turned[cell.RootRuntimeItemID] = cell.RootRuntimeItem.IsRotated;
            }

            if (cells.Count == 0)
            {
                if (changed) this.ExecuteEventChange();
                return changed;
            }

            cells.Sort((a, b) =>
            {
                RuntimeItem x = a.RootRuntimeItem;
                RuntimeItem y = b.RootRuntimeItem;

                int area = (y.GridWidth * y.GridHeight).CompareTo(x.GridWidth * x.GridHeight);
                if (area != 0) return area;

                int tall = Mathf.Max(y.GridWidth, y.GridHeight).CompareTo(Mathf.Max(x.GridWidth, x.GridHeight));
                if (tall != 0) return tall;

                int name = string.CompareOrdinal(x.Item.name, y.Item.name);
                return name != 0 ? name : b.Count.CompareTo(a.Count);
            });

            // Lift everything off the visible grid, then put it back in order.
            foreach (Cell cell in cells) this.Write(cell, roots[cell.RootRuntimeItemID], IdString.EMPTY);

            List<Cell> placed = new List<Cell>();
            Dictionary<IdString, Vector2Int> newRoots = new Dictionary<IdString, Vector2Int>();
            bool fits = true;

            foreach (Cell cell in cells)
            {
                RuntimeItem item = cell.RootRuntimeItem;
                int width = item.IsRotated ? item.GridHeight : item.GridWidth;
                int height = item.IsRotated ? item.GridWidth : item.GridHeight;

                // Lying flat first (wider than tall), standing up only if that's all that fits.
                bool rotated = width < height && this.RotationAllowed && item.CanRotate;
                Vector2Int target = this.FindSpace(
                    rotated ? height : width, rotated ? width : height, 0, this.VisibleHeight
                );

                if (target == INVALID && this.RotationAllowed && item.CanRotate)
                {
                    rotated = !rotated;
                    target = this.FindSpace(
                        rotated ? height : width, rotated ? width : height, 0, this.VisibleHeight
                    );
                }

                if (target == INVALID)
                {
                    fits = false;
                    break;
                }

                SetRotated(cell, rotated);
                this.Write(cell, target, cell.RootRuntimeItemID);
                placed.Add(cell);
                newRoots[cell.RootRuntimeItemID] = target;
            }

            if (!fits)
            {
                // Undo: back to exactly where everything was.
                foreach (Cell cell in placed) this.Write(cell, newRoots[cell.RootRuntimeItemID], IdString.EMPTY);
                foreach (Cell cell in cells)
                {
                    SetRotated(cell, turned[cell.RootRuntimeItemID]);
                    this.Write(cell, roots[cell.RootRuntimeItemID], cell.RootRuntimeItemID);
                }

                if (changed) this.ExecuteEventChange();
                return changed;
            }

            this.ExecuteEventChange();
            return true;
        }

        /// <summary>
        /// Tops up partial stacks: moves items from smaller piles of the same item onto bigger
        /// ones until they are full. Equipped and hidden items are left alone.
        /// </summary>
        public bool MergeStacks()
        {
            if (this.Bag == null) return false;

            Dictionary<int, List<Cell>> groups = new Dictionary<int, List<Cell>>();
            foreach (Cell cell in this.m_Cells.Values)
            {
                if (cell == null || cell.Available || cell.Item == null) continue;
                if (this.Bag.Equipment.IsEquipped(cell.RootRuntimeItem)) continue;

                Vector2Int root = this.FindPosition(cell.RootRuntimeItemID);
                if (root == INVALID || this.IsHiddenPosition(root)) continue;

                int key = cell.Item.ID.Hash;
                if (!groups.TryGetValue(key, out List<Cell> list))
                {
                    list = new List<Cell>();
                    groups[key] = list;
                }

                list.Add(cell);
            }

            bool changed = false;
            foreach (List<Cell> list in groups.Values)
            {
                if (list.Count < 2) continue;
                list.Sort((a, b) => b.Count.CompareTo(a.Count));

                for (int i = 0; i < list.Count; ++i)
                {
                    Cell target = list[i];
                    if (target.Available) continue;

                    for (int j = list.Count - 1; j > i; --j)
                    {
                        Cell source = list[j];
                        while (!source.Available && !target.Available && target.CanStack(source.Peek()))
                        {
                            Vector2Int targetRoot = this.FindPosition(target.RootRuntimeItemID);
                            Vector2Int sourceRoot = this.FindPosition(source.RootRuntimeItemID);
                            if (targetRoot == INVALID || sourceRoot == INVALID) break;

                            RuntimeItem moving = source.Peek();
                            RuntimeItem removed = this.Remove(moving);
                            if (removed == null) break;

                            if (!this.Add(removed, targetRoot, true))
                            {
                                if (!this.Add(removed, sourceRoot, true)) this.Add(removed, true);
                                break;
                            }

                            changed = true;
                        }
                    }
                }
            }

            return changed;
        }

        // Writes 'id' into every square the cell covers when its corner is at 'root'.
        private void Write(Cell cell, Vector2Int root, IdString id)
        {
            RuntimeItem item = cell.RootRuntimeItem;
            for (int i = 0; i < item.GridWidth; ++i)
            {
                for (int j = 0; j < item.GridHeight; ++j)
                {
                    this.m_Matrix[root + new Vector2Int(i, j)] = id;
                }
            }
        }

        private static void SetRotated(Cell cell, bool rotated)
        {
            foreach (IdString id in cell.List)
            {
                RuntimeItem stacked = cell.Get(id);
                if (stacked != null) stacked.IsRotated = rotated;
            }
        }

        /// <summary>
        /// Moves equipped items into the hidden rows and unequipped ones back into the grid.
        /// Runs by itself whenever equipment changes or an item leaves the bag.
        /// </summary>
        public void SyncHiddenRows()
        {
            if (this.HiddenRows <= 0 || this.m_Syncing || this.m_AllowHidden) return;
            if (this.Bag == null || this.Bag.Equipment == null) return;

            this.m_Syncing = true;
            bool changed = false;

            try
            {
                foreach (Cell cell in new List<Cell>(this.m_Cells.Values))
                {
                    if (cell == null || cell.Available) continue;

                    RuntimeItem item = cell.RootRuntimeItem;
                    Vector2Int root = this.FindPosition(cell.RootRuntimeItemID);
                    if (root == INVALID) continue;

                    bool isHidden = this.IsHiddenPosition(root);
                    bool shouldHide = this.Bag.Equipment.IsEquipped(item) &&
                                      (this.m_Rules == null || this.m_Rules.ShouldHide(item));

                    if (shouldHide == isHidden) continue;

                    int fromRow = shouldHide ? this.VisibleHeight : 0;
                    int toRow = shouldHide ? this.m_Matrix.MatrixHeight : this.VisibleHeight;

                    bool rotated = item.IsRotated;
                    Vector2Int target = this.FindSpace(
                        item.GridWidth, item.GridHeight, fromRow, toRow, cell.RootRuntimeItemID
                    );

                    if (target == INVALID && this.RotationAllowed && item.CanRotate)
                    {
                        target = this.FindSpace(
                            item.GridHeight, item.GridWidth, fromRow, toRow, cell.RootRuntimeItemID
                        );
                        rotated = !rotated;
                    }

                    if (target == INVALID)
                    {
                        Debug.LogWarning(shouldHide
                            ? $"[Bag Grid Rules] Not enough hidden rows for equipped '{item.Item.name}'. Add more Hidden Rows."
                            : $"[Bag Grid Rules] No free space to show unequipped '{item.Item.name}'. It stays hidden until space frees up.");
                        continue;
                    }

                    this.Place(cell, root, target, rotated);
                    changed = true;
                }
            }
            finally
            {
                this.m_Syncing = false;
            }

            if (changed) this.ExecuteEventChange();
        }

        public override void OnLoad(TokenBagItems tokenBagItems)
        {
            // Saved items may sit in the hidden rows; let them back in while loading.
            this.m_AllowHidden = true;
            try
            {
                base.OnLoad(tokenBagItems);
            }
            finally
            {
                this.m_AllowHidden = false;
            }
        }

        private void OnEquipmentChange(RuntimeItem runtimeItem, int index)
        {
            this.SyncHiddenRows();
        }

        // Clears the item's squares at 'from' and fills them at 'to' with the new rotation.
        // Every item in a stack shares the rotation.
        private void Place(Cell cell, Vector2Int from, Vector2Int to, bool rotated)
        {
            RuntimeItem root = cell.RootRuntimeItem;
            IdString rootID = cell.RootRuntimeItemID;

            for (int i = 0; i < root.GridWidth; ++i)
            {
                for (int j = 0; j < root.GridHeight; ++j)
                {
                    this.m_Matrix[from + new Vector2Int(i, j)] = IdString.EMPTY;
                }
            }

            foreach (IdString id in cell.List)
            {
                RuntimeItem stacked = cell.Get(id);
                if (stacked != null) stacked.IsRotated = rotated;
            }

            for (int i = 0; i < root.GridWidth; ++i)
            {
                for (int j = 0; j < root.GridHeight; ++j)
                {
                    this.m_Matrix[to + new Vector2Int(i, j)] = rootID;
                }
            }
        }

        // Where the top-left corner goes so the grabbed square stays under the pointer after a
        // quarter turn (clockwise when turning on, counter-clockwise when turning off).
        private static Vector2Int RotatedRoot(RuntimeItem item, Vector2Int grabOffset, Vector2Int pointer)
        {
            return pointer - TurnOffset(item, grabOffset);
        }

        /// <summary>Where a grabbed square ends up inside the item after a quarter turn.</summary>
        public static Vector2Int TurnOffset(RuntimeItem item, Vector2Int grabOffset)
        {
            return item.IsRotated
                ? new Vector2Int(grabOffset.y, item.GridWidth - 1 - grabOffset.x)
                : new Vector2Int(item.GridHeight - 1 - grabOffset.y, grabOffset.x);
        }

        // PRIVATE METHODS: -----------------------------------------------------------------------

        private IdString FindStackRoot(IdString runtimeItemID)
        {
            return this.m_Stack.TryGetValue(runtimeItemID, out IdString sourceRuntimeItemID) 
                ? sourceRuntimeItemID 
                : runtimeItemID;
        }

        // DEMON INCURSION: sized by the runtime item so rotation counts.
        private bool IsAvailableFor(RuntimeItem runtimeItem, Vector2Int rootPosition, params IdString[] ignoreRuntimeItemIDs)
        {
            return this.IsAvailableFor(
                runtimeItem.GridWidth, runtimeItem.GridHeight,
                rootPosition, this.m_AllowHidden, ignoreRuntimeItemIDs
            );
        }

        private bool IsAvailableFor(int runtimeItemWidth, int runtimeItemHeight, Vector2Int rootPosition,
            bool allowHidden, params IdString[] ignoreRuntimeItemIDs)
        {
            int maxRow = allowHidden ? this.m_Matrix.MatrixHeight : this.VisibleHeight;
            
            for (int i = 0; i < runtimeItemWidth; ++i)
            {
                for (int j = 0; j < runtimeItemHeight; ++j)
                {
                    int positionX = rootPosition.x + i;
                    int positionY = rootPosition.y + j;

                    if (positionX < 0) return false;
                    if (positionY < 0) return false;
                    
                    if (positionX >= this.m_Matrix.MatrixWidth) return false;
                    if (positionY >= this.m_Matrix.MatrixHeight) return false;
                    if (positionY >= maxRow) return false; // DEMON INCURSION: hidden rows
        
                    IdString cellRuntimeItemID = this.m_Matrix[positionX, positionY];
                    if (!string.IsNullOrEmpty(cellRuntimeItemID.String))
                    {
                        bool matchIgnoreRuntimeItemID = false;
                        foreach (IdString ignoreRuntimeItemID in ignoreRuntimeItemIDs)
                        {
                            if (cellRuntimeItemID.Hash == ignoreRuntimeItemID.Hash)
                            {
                                matchIgnoreRuntimeItemID = true;
                                break;
                            }
                        }

                        if (!matchIgnoreRuntimeItemID) return false;
                    }
                }
            }
        
            return true;
        }

        private Vector2Int FindAvailableSpace(RuntimeItem runtimeItem)
        {
            return this.FindAvailableSpace(runtimeItem, out _);
        }

        // DEMON INCURSION: searches the visible rows only, first as the item is turned now and
        // then turned the other way. needsRotation says which one fit.
        private Vector2Int FindAvailableSpace(RuntimeItem runtimeItem, out bool needsRotation)
        {
            needsRotation = false;

            Vector2Int position = this.FindSpace(
                runtimeItem.GridWidth, runtimeItem.GridHeight,
                0, this.VisibleHeight, runtimeItem.RuntimeID
            );

            if (position != INVALID || !this.RotationAllowed || !runtimeItem.CanRotate) return position;

            position = this.FindSpace(
                runtimeItem.GridHeight, runtimeItem.GridWidth,
                0, this.VisibleHeight, runtimeItem.RuntimeID
            );

            needsRotation = position != INVALID;
            return position;
        }

        private Vector2Int FindSpace(int width, int height, int fromRow, int toRow, params IdString[] ignore)
        {
            for (int j = fromRow; j < toRow; ++j)
            {
                for (int i = 0; i < this.m_Matrix.MatrixWidth; ++i)
                {
                    Vector2Int position = new Vector2Int(i, j);
                    if (j + height > toRow) continue;
                    if (this.IsAvailableFor(width, height, position, true, ignore)) return position;
                }
            }

            return INVALID;
        }

        private Vector2Int FindRoot(Vector2Int position)
        {
            if (!this.m_Matrix.TryGet(position, out IdString runtimeItemID)) return INVALID;

            while (position.x > 0)
            {
                IdString currentRuntimeItemID = this.m_Matrix[
                    position.x - 1, 
                    position.y
                ];

                if (currentRuntimeItemID.Hash != runtimeItemID.Hash) break;
                position.x -= 1;
            }
            
            while (position.y > 0)
            {
                IdString currentRuntimeItemID = this.m_Matrix[
                    position.x, 
                    position.y - 1
                ];

                if (currentRuntimeItemID.Hash != runtimeItemID.Hash) break;
                position.y -= 1;
            }

            return position;
        }
        
        private RuntimeItem Remove(Vector2Int position, RuntimeItem runtimeItem)
        {
            RuntimeItem.Bag_LastItemAttemptedRemove = runtimeItem;
            
            position = this.FindRoot(position);
            Cell cell = this.GetContent(position);
            
            if (cell == null || cell.Available) return null;

            runtimeItem = runtimeItem != null 
                ? cell.Remove(runtimeItem.RuntimeID) 
                : cell.Pop();
            
            if (runtimeItem == null) return null;
            this.m_Stack.Remove(runtimeItem.RuntimeID);

            if (cell.Count == 0)
            {
                this.m_Cells.Remove(runtimeItem.RuntimeID);
                
                int width = runtimeItem.GridWidth;   // DEMON INCURSION: rotation
                int height = runtimeItem.GridHeight;

                for (int i = 0; i < width; ++i)
                {
                    for (int j = 0; j < height; ++j)
                    {
                        Vector2Int offset = new Vector2Int(i, j);
                        this.m_Matrix[position + offset] = IdString.EMPTY;
                    }
                }
            }
            
            RuntimeItem.Bag_LastItemRemoved = runtimeItem;
            this.Bag.Equipment.Unequip(runtimeItem);
            
            runtimeItem.Bag = null;

            this.ExecuteEventRemove(runtimeItem);
            this.ExecuteEventChange();

            this.SyncHiddenRows(); // DEMON INCURSION: freed space may let a hidden item come back

            return runtimeItem;
        }
    }
}