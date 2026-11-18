using System;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GameCreator.Runtime.Inventory.UnityUI
{
    [AddComponentMenu("Game Creator/UI/Inventory/Bag Cell UI")]
    [Icon(RuntimePaths.PACKAGES + "Inventory/Editor/Gizmos/GizmoItemUI.png")]
    
    public class BagCellUI : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerClickHandler,
        ISubmitHandler,
        IDragHandler,
        IBeginDragHandler,
        IEndDragHandler
    {
        public static event Action<BagCellUI> EventHoverEnter;
        public static event Action<BagCellUI> EventHoverExit;
        public static event Action<BagCellUI> EventSelect;
        public static event Action<BagCellUI, PointerEventData> EventBeginDrag;
        public static event Action<BagCellUI, PointerEventData> EventEndDrag;

        // DEMON INCURSION: rotation and dragging between bags -----------------------------------

        /// <summary>
        /// True while the item being dragged should land turned 90 degrees from how it lies now.
        /// Flip it during a drag (R key, drag menu). Cleared when a drag starts and ends.
        /// </summary>
        public static bool DragRotated { get; set; }

        /// <summary>
        /// Optional. Called when an item is dropped on a cell of another bag, instead of the
        /// default transfer. Arguments: dragged cell, target cell, top-left corner where the item
        /// would land, whether it lands turned. Return true if the drop was handled.
        /// Used to ask how many items of a stack to move.
        /// </summary>
        public static Func<BagCellUI, BagCellUI, Vector2Int, bool, bool> CrossBagDrop { get; set; }

        // DEMON INCURSION: asked before a stack of 2+ is dropped on the ground (point = where).
        // Return true when it took over (e.g. opened a "how many?" popup).
        public static Func<BagCellUI, Vector3, bool> StackDropToWorld { get; set; }

        // DEMON INCURSION: the frame a drag ended in a handled drop, so other drop targets
        // listening to the same drag (Bag Drop Target) don't move the item a second time.
        public static int DropHandledFrame { get; private set; } = -1;

        // DEMON INCURSION: lets windows that aren't made of Bag Cell UIs (the UI Toolkit
        // inventory) take a dragged item. Called before the item would fall into the world.
        // Return true when the pointer was over such a window (handled or not), so the item
        // isn't dropped on the ground behind it.
        public static Func<BagCellUI, PointerEventData, bool> ExternalDrop { get; set; }

        private static TBagUI s_OtherDragUI;
        
        #if UNITY_EDITOR

        [UnityEditor.InitializeOnEnterPlayMode]
        private static void InitializeOnEnterPlayMode()
        {
            EventHoverEnter = null;
            EventHoverExit = null;
            EventSelect = null;
            EventBeginDrag = null;
            EventEndDrag = null;
            DragRotated = false;      // DEMON INCURSION
            CrossBagDrop = null;
            StackDropToWorld = null;
            ExternalDrop = null;      // DEMON INCURSION
            DropHandledFrame = -1;
            s_OtherDragUI = null;
        }
        
        #endif
        
        private enum EnumOnDrop
        {
            Nothing,
            Move,
            MoveCombine
        }
        
        private enum EnumOnChoose
        {
            Nothing,
            Select,
            Use,
            Dismantle,
            SendToBag,
            Equip,
            Unequip,
            SplitStack
        }
        
        // EXPOSED MEMBERS: -----------------------------------------------------------------------

        [SerializeField] private CanvasGroup m_TranslucentDrag;
        [SerializeField] private GameObject m_ActiveIsDrag;
        [SerializeField] private GameObject m_ActiveCanDrop;
        [SerializeField] private GameObject m_ActiveCannotDrop;
        
        [SerializeField] protected CellContentUI m_CellInfo = new CellContentUI();
        [SerializeField] protected CellMerchantUI m_CellMerchant = new CellMerchantUI();

        [SerializeField] private GameObject m_ActiveSelection;
        [SerializeField] private bool m_CanDrag = true;

        [SerializeField] private EnumOnDrop m_OnDrop = EnumOnDrop.MoveCombine;
        [SerializeField] private EnumOnChoose m_OnChoose = EnumOnChoose.Select;

        [SerializeField] private PropertyGetDecimal m_DismantleChance = GetDecimalDecimal.Create(0.5f);
        
        [SerializeField] private bool m_AllowSendEquipment;
        [SerializeField] private PropertyGetGameObject m_SendToBag = GetGameObjectPlayer.Create();

        // MEMBERS: -------------------------------------------------------------------------------

        [NonSerialized] private bool m_HasPointer;
        
        // PROPERTIES: ----------------------------------------------------------------------------

        [field: NonSerialized] public Cell Cell { get; private set; }
        [field: NonSerialized] public TBagUI BagUI { get; private set; }

        [field: NonSerialized] public Vector2Int Position { get; private set; }

        // EVENTS: --------------------------------------------------------------------------------

        public event Action<BagCellUI> EventRefreshUI;

        // UPDATE METHODS: ------------------------------------------------------------------------

        private void Update()
        {
            this.m_CellInfo.RefreshCooldown(
                this.BagUI != null ? this.BagUI.Bag : null, 
                this.Cell?.Item
            );
        }

        private void OnEnable()
        {
            this.m_CellMerchant.EventTrade -= this.OnTrade;
            this.m_CellMerchant.EventTrade += this.OnTrade;
            
            this.m_HasPointer = false;
            this.SetupEvents();

            if (this.m_ActiveIsDrag != null) this.m_ActiveIsDrag.SetActive(false);
            if (this.m_ActiveCanDrop != null) this.m_ActiveCanDrop.SetActive(false);
            if (this.m_ActiveCannotDrop != null) this.m_ActiveCannotDrop.SetActive(false);
        }

        private void OnDisable()
        {
            this.m_CellMerchant.EventTrade -= this.OnTrade;
            
            if (this.m_HasPointer) this.OnPointerExit(null);
            if (this.BagUI == null) return;
            
            this.BagUI.EventDragBegin -= this.OnBagDragBegin;
            this.BagUI.EventDragUpdate -= this.OnBagDragUpdate;
            this.BagUI.EventDragEnd -= this.OnBagDragEnd;
        }
        
        public void OnCreate(TBagUI bagUI)
        {
            this.BagUI = bagUI;
            this.SetupEvents();
        }

        private void SetupEvents()
        {
            if (this.BagUI == null) return;
            
            this.BagUI.EventDragBegin -= this.OnBagDragBegin;
            this.BagUI.EventDragUpdate -= this.OnBagDragUpdate;
            this.BagUI.EventDragEnd -= this.OnBagDragEnd;
            
            this.BagUI.EventDragBegin += this.OnBagDragBegin;
            this.BagUI.EventDragUpdate += this.OnBagDragUpdate;
            this.BagUI.EventDragEnd += this.OnBagDragEnd;
        }

        // PUBLIC METHODS: ------------------------------------------------------------------------

        public virtual void RefreshUI(int i, int j)
        {
            this.Position = new Vector2Int(i, j);
            
            this.Cell = this.BagUI.Bag.Content.GetContent(this.Position);

            bool useSingleChunk = this.BagUI.Bag.Content.CellsAsChunks == false;
            this.m_CellInfo.RefreshUI(this.BagUI.Bag, this.Position, useSingleChunk);
            this.m_CellMerchant.RefreshUI(this.BagUI, this.Position);

            this.RefreshActiveSelection();
            this.EventRefreshUI?.Invoke(this);

            Item item = this.Cell?.RootRuntimeItem?.Item;
            this.gameObject.SetActive(
                this.BagUI.FilterByParent == null ||
                item != null && item.InheritsFrom(this.BagUI.FilterByParent.ID)
            );
        }

        // PRIVATE CALLBACKS: ---------------------------------------------------------------------

        private void OnTrade()
        {
            if (this.BagUI == null) return;
            this.BagUI.RefreshUI();
        }
        
        public void OnPointerEnter(PointerEventData _)
        {
            if (this.Cell?.RootRuntimeItem == null) return;

            this.m_HasPointer = true;
            this.m_CellInfo.OnHover(this.Cell?.RootRuntimeItem);
            EventHoverEnter?.Invoke(this);
        }
        
        public void OnPointerExit(PointerEventData _)
        {
            this.m_HasPointer = false;
            EventHoverExit?.Invoke(this);
        }

        public void OnPointerClick(PointerEventData data)
        {
            // DEMON INCURSION: right/middle click belong to the item menu and quick equip
            if (data.button != PointerEventData.InputButton.Left) return;
            this.OnChoose(data);
        }
        public void OnSubmit(BaseEventData data) => this.OnChoose(data);

        private void OnChoose(BaseEventData data)
        {
            if (this.Cell?.RootRuntimeItem == null) return;
            
            switch (this.m_OnChoose)
            {
                case EnumOnChoose.Nothing:
                    break;
                
                case EnumOnChoose.Select:
                    this.Select();
                    data.Use();
                    break;
                
                case EnumOnChoose.Use:
                    this.Use();
                    data.Use();
                    break;
                
                case EnumOnChoose.Dismantle:
                    float chance = (float) this.m_DismantleChance.Get(this.BagUI.Bag.Args);
                    this.Dismantle(chance);
                    data.Use();
                    break;
                
                case EnumOnChoose.SendToBag:
                    Bag sendToBag = this.m_SendToBag.Get<Bag>(this.BagUI.Bag.Args);
                    this.SendToBag(sendToBag);
                    data.Use();
                    break;

                case EnumOnChoose.Equip:
                    this.Equip();
                    data.Use();
                    break;
                
                case EnumOnChoose.Unequip:
                    this.Unequip();
                    data.Use();
                    break;
                
                case EnumOnChoose.SplitStack:
                    this.Split();
                    data.Use();
                    break;
                
                default: throw new ArgumentOutOfRangeException();
            }

            if (this.Cell?.RootRuntimeItem == null)
            {
                this.OnPointerExit(null);
            }
        }

        public void OnDrag(PointerEventData data)
        {
            if (this.BagUI == null) return; // DEMON INCURSION: empty placeholder slots have no bag UI
            this.BagUI.ReceiveEventDragUpdate(this, data);

            // DEMON INCURSION: let another open bag highlight where the item would land.
            TBagUI other = data.pointerEnter != null ? data.pointerEnter.Get<BagCellUI>()?.BagUI : null;
            if (other == this.BagUI) other = null;

            if (s_OtherDragUI != null && s_OtherDragUI != other) s_OtherDragUI.ReceiveEventDragEnd(this, data);
            if (other != null) other.ReceiveEventDragUpdate(this, data);
            s_OtherDragUI = other;
        }

        public void OnBeginDrag(PointerEventData data)
        {
            if (!this.m_CanDrag) return;
            if (this.BagUI == null) return; // DEMON INCURSION: empty placeholder slots have no bag UI

            DragRotated = false; // DEMON INCURSION
            s_OtherDragUI = null;
            
            EventBeginDrag?.Invoke(this, data);
            this.BagUI.ReceiveEventDragBegin(this, data);
            data.Use();
        }
        
        public void OnEndDrag(PointerEventData data)
        {
            if (!this.m_CanDrag) return;
            if (this.BagUI == null) return; // DEMON INCURSION: empty placeholder slots have no bag UI
            if (this.Cell?.RootRuntimeItem != null)
            {
                bool successfulDrag =
                    this.OnEndDragSocket(data) ||
                    this.OnEndDragCell(data)   ||
                    this.OnEndDragEquip(data)  ||
                    this.OnEndDragExternal(data) || // DEMON INCURSION
                    this.OnEndDragToWorld(data);

                if (successfulDrag)
                {
                    DropHandledFrame = Time.frameCount; // DEMON INCURSION
                    data.Use();
                    EventSystem.current.SetSelectedGameObject(data.pointerCurrentRaycast.gameObject, data);
                }   
            }

            EventEndDrag?.Invoke(this, data);
            this.BagUI.ReceiveEventDragEnd(this, data);

            // DEMON INCURSION
            if (s_OtherDragUI != null) s_OtherDragUI.ReceiveEventDragEnd(this, data);
            s_OtherDragUI = null;
            DragRotated = false;
        }
        
        private void OnBagDragBegin(BagCellUI dragCellUI, PointerEventData data)
        {
            bool isDragging = this.Cell == dragCellUI.Cell && this.Cell?.RootRuntimeItem != null;
            if (this.m_ActiveIsDrag != null) this.m_ActiveIsDrag.SetActive(isDragging);
            if (this.m_TranslucentDrag != null) this.m_TranslucentDrag.alpha = isDragging ? 0.5f : 1f;
            if (this.m_ActiveCanDrop != null) this.m_ActiveCanDrop.SetActive(false);
            if (this.m_ActiveCannotDrop != null) this.m_ActiveCannotDrop.SetActive(false);
        }
        
        private void OnBagDragUpdate(BagCellUI dragCellUI, PointerEventData data)
        {
            bool isDropCell = this.BagUI.CandidateDropPositions.Contains(this.Position);
            bool canDrop = this.BagUI.CandidateDropValid;
            
            if (this.m_ActiveCanDrop != null) this.m_ActiveCanDrop.SetActive(isDropCell && canDrop);
            if (this.m_ActiveCannotDrop != null) this.m_ActiveCannotDrop.SetActive(isDropCell && !canDrop);
        }

        private void OnBagDragEnd(BagCellUI dragCellUI, PointerEventData data)
        {
            if (this.m_TranslucentDrag != null) this.m_TranslucentDrag.alpha = 1f;
            if (this.m_ActiveIsDrag != null) this.m_ActiveIsDrag.SetActive(false);
            if (this.m_ActiveCanDrop != null) this.m_ActiveCanDrop.SetActive(false);
            if (this.m_ActiveCannotDrop != null) this.m_ActiveCannotDrop.SetActive(false);
        }
        
        // DROP METHODS: --------------------------------------------------------------------------
        
        private bool OnEndDragSocket(PointerEventData data)
        {
            if (data.pointerEnter == null) return false;
            
            SocketUI targetSocketUI = data.pointerEnter.Get<SocketUI>();
            return targetSocketUI != null && targetSocketUI.OnDropCellUI(this);
        }
        
        private bool OnEndDragCell(PointerEventData data)
        {
            if (data.pointerEnter == null) return false;
            
            BagCellUI targetCellUI = data.pointerEnter.Get<BagCellUI>();
            return targetCellUI != null && targetCellUI.OnDropCellUI(this);
        }

        private bool OnEndDragEquip(PointerEventData data)
        {
            // DEMON INCURSION: the slot may sit under one of its own child graphics or another
            // overlay, so look through everything under the pointer, not just the top object.
            BagEquipUI equipUI = FindUnderPointer<BagEquipUI>(data);
            return equipUI != null && equipUI.OnDropCellUI(this);
        }

        // DEMON INCURSION
        private static readonly List<RaycastResult> s_Raycasts = new List<RaycastResult>();

        private static T FindUnderPointer<T>(PointerEventData data) where T : Component
        {
            if (data.pointerEnter != null)
            {
                T found = data.pointerEnter.GetComponentInParent<T>();
                if (found != null) return found;
            }

            if (EventSystem.current == null) return null;

            s_Raycasts.Clear();
            EventSystem.current.RaycastAll(data, s_Raycasts);

            foreach (RaycastResult result in s_Raycasts)
            {
                if (result.gameObject == null) continue;
                T found = result.gameObject.GetComponentInParent<T>();
                if (found != null) return found;
            }

            return null;
        }

        // DEMON INCURSION
        private bool OnEndDragExternal(PointerEventData data)
        {
            return ExternalDrop != null && ExternalDrop(this, data);
        }

        // DEMON INCURSION: the world part of a drop, for UIs that aren't Bag Cell UIs.
        // Returns false when the pointer isn't over anything. Over a Trigger it sends the drop
        // command (onTrigger = true) and the caller is done; otherwise 'point' is where the
        // items should land, within maxDistance of the wearer.
        public static bool RaycastWorldDrop(Bag bag, Vector2Int position, Vector2 screenPoint,
            float maxDistance, out bool onTrigger, out Vector3 point)
        {
            onTrigger = false;
            point = default;
            if (bag == null) return false;

            Camera cam = ShortcutMainCamera.Instance.Get<Camera>();
            if (cam == null) return false;

            Ray ray = cam.ScreenPointToRay(screenPoint);
            if (!Physics.Raycast(ray, out RaycastHit hit) || hit.collider == null) return false;

            Trigger trigger = hit.collider.Get<Trigger>();
            if (trigger != null)
            {
                Cell cell = bag.Content.GetContent(position);
                if (cell == null || cell.Available) return false;

                Item.LastItemDropped = cell.Peek();
                trigger.OnReceiveCommand(new CommandArgs(
                    EventInventoryOnDropItem.COMMAND_DROP_ITEM,
                    bag.gameObject
                ));

                onTrigger = true;
                return true;
            }

            Transform origin = bag.Wearer != null ? bag.Wearer.transform : bag.transform;
            Vector3 direction = Vector3.ClampMagnitude(hit.point - origin.position, maxDistance);
            point = origin.position + direction;
            return true;
        }

        private bool OnEndDragToWorld(PointerEventData data)
        {
            Camera cam = ShortcutMainCamera.Instance.Get<Camera>();
            if (cam == null) return false;

            Ray ray = cam.ScreenPointToRay(data.position);
            if (!Physics.Raycast(ray, out RaycastHit hit) || hit.collider == null)
            {
                return false;
            }

            Trigger trigger = hit.collider.Get<Trigger>();
            if (trigger != null)
            {
                Item.LastItemDropped = this.Cell.Peek();
                CommandArgs commandArgs = new CommandArgs(
                    EventInventoryOnDropItem.COMMAND_DROP_ITEM,
                    this.BagUI.Bag.gameObject
                );
                
                trigger.OnReceiveCommand(commandArgs);
                return true;
            }

            if (this.BagUI == null || !this.BagUI.CanDropOutside) return false;

            Vector3 wearerPosition = this.BagUI.Bag.Wearer.transform.position;
            Vector3 direction = hit.point - wearerPosition;
                
            direction = Vector3.ClampMagnitude(direction, this.BagUI.MaxDropDistance);
            Vector3 point = wearerPosition + direction;
            int dropAmount = TBagUI.DropAmount switch
            {
                TBagUI.EnumDropAmount.One => 1,
                TBagUI.EnumDropAmount.Stack => this.Cell.Count,
                _ => throw new ArgumentOutOfRangeException()
            };
            
            // DEMON INCURSION: ask how many when a stack is dropped
            if (this.Cell.Count > 1 && StackDropToWorld != null && StackDropToWorld(this, point))
            {
                return true;
            }

            Item.LastItemDropped = this.Cell.Peek();
            GameObject[] instances = this.BagUI.Bag.Content.Drop(
                this.Position, 
                dropAmount, 
                point
            );
                
            return instances.Length > 0;
        }

        // INTERNAL CALLBACKS: --------------------------------------------------------------------
        
        internal bool OnDropCellUI(BagCellUI dropCellUI)
        {
            if (dropCellUI == null) return false;
            if (dropCellUI == this) return false;
            if (this.m_CellInfo.Bag == null) return false;

            // DEMON INCURSION: dropped from another bag
            if (this.m_CellInfo.Bag != dropCellUI.m_CellInfo.Bag)
            {
                return this.OnDropFromOtherBag(dropCellUI);
            }
            
            IBagContent content = this.m_CellInfo.Bag.Content;

            // DEMON INCURSION: the item was turned during the drag
            if (DragRotated && content is BagContentGrid grid)
            {
                return this.m_OnDrop != EnumOnDrop.Nothing &&
                       grid.MoveRotated(dropCellUI.Position, this.Position);
            }

            return this.m_OnDrop switch
            {
                EnumOnDrop.Nothing => false,
                EnumOnDrop.Move => content.Move(dropCellUI.Position, this.Position, true),
                EnumOnDrop.MoveCombine => content.Combine(dropCellUI.Position, this.Position) ||
                                          content.Move(dropCellUI.Position, this.Position, true),
                _ => throw new ArgumentOutOfRangeException()
            };
        }
        
        // PUBLIC METHODS: ------------------------------------------------------------------------

        public void Select()
        {
            this.m_CellInfo.OnSelect(this.Cell?.RootRuntimeItem);
            EventSelect?.Invoke(this);
        }
        
        public void Use()
        {
            if (this.Cell == null || this.Cell.Available) return;
            this.m_CellInfo.Bag.Content.Use(this.Position);
        }

        public void Dismantle(float chance)
        {
            if (this.Cell == null || this.Cell.Available) return;
            this.Cell.Peek().Dismantle(chance);
        }
        
        public void SendToBag(Bag bag)
        {
            if (this.Cell == null || this.Cell.Available) return;

            int times = TBagUI.TransferAmount switch
            {
                TBagUI.EnumTransferAmount.One => 1,
                TBagUI.EnumTransferAmount.Stack => this.Cell.Count,
                _ => throw new ArgumentOutOfRangeException()
            };

            for (int i = 0; i < times; ++i)
            {
                RuntimeItem runtimeItem = this.Cell.Peek();
                
                if (bag.Content.CanAdd(runtimeItem, true) == false) return;
                if (this.m_AllowSendEquipment == false)
                {
                    RuntimeItem rootRuntimeItem = this.Cell.RootRuntimeItem;
                    if (runtimeItem.Bag.Equipment.IsEquipped(rootRuntimeItem))
                    {
                        return;
                    }    
                }
                
                RuntimeItem removeRuntimeItem = this.BagUI.Bag.Content.Remove(runtimeItem);
                if (removeRuntimeItem != null) bag.Content.Add(removeRuntimeItem, true);   
            }
        }

        public void Equip()
        {
            if (this.Cell == null || this.Cell.Available) return;
            
            RuntimeItem runtimeItem = this.Cell.RootRuntimeItem;
            this.m_CellInfo.Bag.Equipment.Equip(runtimeItem);
        }
        
        public void Unequip()
        {
            if (this.Cell == null || this.Cell.Available) return;
            
            RuntimeItem runtimeItem = this.Cell.RootRuntimeItem;
            this.m_CellInfo.Bag.Equipment.Unequip(runtimeItem);
        }

        public void Drop(float randomRadius = 1f)
        {
            if (this.Cell == null || this.Cell.Available) return;
            
            RuntimeItem runtimeItem = this.Cell.Peek();
            if (!runtimeItem.Item.HasPrefab) return;
            if (!runtimeItem.Item.CanDrop) return;

            Transform target = this.BagUI.Bag.Wearer != null
                ? this.BagUI.Bag.Wearer.transform
                : this.BagUI.Bag.transform;
            
            int times = TBagUI.DropAmount switch
            {
                TBagUI.EnumDropAmount.One => 1,
                TBagUI.EnumDropAmount.Stack => this.Cell.Count,
                _ => throw new ArgumentOutOfRangeException()
            };

            for (int i = 0; i < times; ++i)
            {
                this.BagUI.Bag.Content.Drop(
                    this.Position, 1, 
                    target.position + UnityEngine.Random.insideUnitSphere * randomRadius
                );
            }
        }

        public void Destroy()
        {
            if (this.Cell == null || this.Cell.Available) return;
            
            RuntimeItem runtimeItem = this.Cell.Peek();
            this.BagUI.Bag.Content.Remove(runtimeItem);
        }

        public void Split()
        {
            if (this.Cell == null || this.Cell.Available) return;
            if (this.Cell.Count <= 1) return;
            
            if (!this.BagUI.Bag.Content.CanAddType(this.Cell.Item, false)) return;

            int splitAmount = TBagUI.SplitAmount switch
            {
                TBagUI.EnumSplitAmount.One => 1,
                TBagUI.EnumSplitAmount.Half => this.Cell.Count / 2,
                _ => throw new ArgumentOutOfRangeException()
            };

            RuntimeItem runtimeItem = this.BagUI.Bag.Content.Remove(this.Position);
            Vector2Int newPosition = this.BagUI.Bag.Content.Add(runtimeItem, false);

            if (newPosition == TBagContent.INVALID)
            {
                this.BagUI.Bag.Content.Add(runtimeItem, this.Position, true);
                return;
            }
            
            for (int i = 1; i < splitAmount; ++i)
            {
                runtimeItem = this.BagUI.Bag.Content.Remove(this.Position);
                this.BagUI.Bag.Content.Add(runtimeItem, newPosition, true);
            }
        }
        
        // DEMON INCURSION: dragging between bags ------------------------------------------------

        private bool OnDropFromOtherBag(BagCellUI dropCellUI)
        {
            if (this.m_OnDrop == EnumOnDrop.Nothing) return false;
            if (dropCellUI.Cell == null || dropCellUI.Cell.Available) return false;

            RuntimeItem item = dropCellUI.Cell.RootRuntimeItem;
            Bag fromBag = dropCellUI.m_CellInfo.Bag;

            Vector2Int grabOffset = dropCellUI.Position - fromBag.Content.FindStartPosition(dropCellUI.Position);
            bool turn = DragRotated && item.CanRotate;
            if (turn) grabOffset = BagContentGrid.TurnOffset(item, grabOffset);

            Vector2Int root = this.Position - grabOffset;
            bool rotated = item.IsRotated != turn;

            if (!CanTransfer(fromBag, dropCellUI.Position, this.m_CellInfo.Bag, this.Position, root, rotated))
            {
                return false;
            }

            if (CrossBagDrop != null) return CrossBagDrop(dropCellUI, this, root, rotated);

            int amount = TBagUI.TransferAmount == TBagUI.EnumTransferAmount.Stack
                ? dropCellUI.Cell.Count
                : 1;

            return Transfer(fromBag, dropCellUI.Position, this.m_CellInfo.Bag, this.Position, root, rotated, amount) > 0;
        }

        /// <summary>
        /// Can the item at fromPosition go into toBag? pointerPosition is the square under the
        /// mouse (used to stack onto an existing pile), root is where the item's top-left corner
        /// would land. Equipped items can't leave their bag.
        /// </summary>
        public static bool CanTransfer(Bag fromBag, Vector2Int fromPosition, Bag toBag,
            Vector2Int pointerPosition, Vector2Int root, bool rotated)
        {
            if (fromBag == null || toBag == null || fromBag == toBag) return false;

            Cell cell = fromBag.Content.GetContent(fromPosition);
            if (cell == null || cell.Available) return false;

            RuntimeItem item = cell.Peek();
            if (fromBag.Equipment.IsEquipped(cell.RootRuntimeItem)) return false;

            if (toBag.Content is not BagContentGrid grid) return toBag.Content.CanAdd(item, true);

            Cell below = toBag.Content.GetContent(pointerPosition);
            if (below != null && !below.Available && below.CanStack(item)) return true;

            return grid.CanAddAt(item, root, rotated);
        }

        /// <summary>
        /// Moves up to 'amount' items of the stack at fromPosition into toBag and returns how many
        /// moved. In a grid bag they land at root (or onto the pile under pointerPosition).
        /// </summary>
        public static int Transfer(Bag fromBag, Vector2Int fromPosition, Bag toBag,
            Vector2Int pointerPosition, Vector2Int root, bool rotated, int amount)
        {
            if (!CanTransfer(fromBag, fromPosition, toBag, pointerPosition, root, rotated)) return 0;

            Cell cell = fromBag.Content.GetContent(fromPosition);
            Vector2Int fromRoot = fromBag.Content.FindStartPosition(fromPosition);
            BagContentGrid grid = toBag.Content as BagContentGrid;

            Cell below = toBag.Content.GetContent(pointerPosition);
            Vector2Int target = below != null && !below.Available && below.CanStack(cell.Peek())
                ? toBag.Content.FindStartPosition(pointerPosition)
                : root;

            int moved = 0;
            for (int i = 0; i < amount; ++i)
            {
                if (cell == null || cell.Available) break;

                RuntimeItem item = cell.Peek();
                bool fits = grid != null
                    ? grid.CanAddAt(item, target, rotated)
                    : toBag.Content.CanAdd(item, true);
                if (!fits) break;

                RuntimeItem removed = fromBag.Content.Remove(item);
                if (removed == null) break;

                bool added = grid != null
                    ? grid.Add(removed, target, true, rotated)
                    : toBag.Content.Add(removed, true) != TBagContent.INVALID;

                if (!added)
                {
                    // Put it back where it came from.
                    if (!fromBag.Content.Add(removed, fromRoot, true)) fromBag.Content.Add(removed, true);
                    break;
                }

                moved += 1;
                cell = fromBag.Content.GetContent(fromRoot);
            }

            return moved;
        }

        // PUBLIC STATIC METHODS: -----------------------------------------------------------------

        public static void Deselect()
        {
            RuntimeItem.UI_LastItemSelected = null;
            EventSelect?.Invoke(null);
        }
        
        // PRIVATE METHODS: -----------------------------------------------------------------------

        private void RefreshActiveSelection()
        {
            if (this.m_ActiveSelection != null)
            {
                RuntimeItem runtimeItem = this.Cell is { Available: false } 
                    ? this.Cell.RootRuntimeItem 
                    : null;
                
                if (runtimeItem == null || RuntimeItem.UI_LastItemSelected == null)
                {
                    this.m_ActiveSelection.SetActive(false);
                }
                else
                {
                    int currentHash = runtimeItem.RuntimeID.Hash;
                    int selectionHash = RuntimeItem.UI_LastItemSelected.RuntimeID.Hash;
                    this.m_ActiveSelection.SetActive(currentHash == selectionHash);
                }
            }
        }
    }
}