using System;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;
using GameCreator.Runtime.Inventory.UnityUI;
using GameCreator.Runtime.Variables;
using UnityEngine;

// One Drop button for everything.
//  - Items listed in "Stack Drops" drop their WHOLE stack as ONE pickup object
//    that remembers the amount.
//  - Every other item falls back to the package's normal drop.
//
// Setup:
//  1. On each Item asset listed in Stack Drops, turn OFF "Can Drop" so the
//     package's own per-unit drop is skipped for it.
//  2. Put this component on any object in your UI scene. Assign the Bag UI and
//     add one entry per stack item: the Item, plus its own pickup prefab.
//  3. Each pickup prefab needs a Local Name Variables component with a Number
//     variable called "amount", and a Trigger/Hotspot that runs Add Item
//     (that item, amount = the variable) and then destroys the object.
//  4. On your Drop button, replace the On Click call (SelectedCellUI.Drop)
//     with StackDropHandler.DropSelected.

public class StackDropHandler : MonoBehaviour
{
    [Serializable]
    private class StackDrop
    {
        public Item m_Item;
        public GameObject m_PickupPrefab;
    }

    [SerializeField] private TBagUI m_BagUI;
    [SerializeField] private StackDrop[] m_StackDrops;
    [SerializeField] private string m_AmountVariable = "amount";
    [SerializeField] private float m_RandomRadius = 1f;

    private BagCellUI m_Selected;

    private void OnEnable()
    {
        BagCellUI.EventSelect -= this.OnSelect;
        BagCellUI.EventSelect += this.OnSelect;
    }

    private void OnDisable()
    {
        BagCellUI.EventSelect -= this.OnSelect;
    }

    private void OnSelect(BagCellUI cellUI)
    {
        this.m_Selected = cellUI;
    }

    // Hook this to the Drop button's On Click.
    public void DropSelected()
    {
        if (this.m_Selected == null) return;

        Cell cell = this.m_Selected.Cell;
        if (cell == null || cell.Available) return;

        Bag bag = this.m_Selected.BagUI != null ? this.m_Selected.BagUI.Bag : this.m_BagUI != null ? this.m_BagUI.Bag : null;
        if (this.TryDropStack(bag, this.m_Selected.Position, cell.Count, null)) return;

        // Not a stack item: use the package's normal drop.
        this.m_Selected.Drop(this.m_RandomRadius);
    }

    // Drops 'amount' of the stack at 'position' as ONE pickup that remembers the amount.
    // Returns false (and does nothing) when the item isn't listed in Stack Drops.
    public bool TryDropStack(Bag bag, Vector2Int position, int amount, Vector3? point)
    {
        if (bag == null || amount < 1) return false;

        Cell cell = bag.Content.GetContent(position);
        if (cell == null || cell.Available) return false;

        StackDrop stackDrop = this.FindStackDrop(cell.Item);
        if (stackDrop == null || stackDrop.m_PickupPrefab == null) return false;

        Transform origin = bag.Wearer != null ? bag.Wearer.transform : bag.transform;
        Vector3 at = point ?? origin.position + UnityEngine.Random.insideUnitSphere * this.m_RandomRadius;

        // Each unit is its own RuntimeItem.
        amount = Mathf.Min(amount, cell.Count);
        int removed = 0;

        for (int i = 0; i < amount; ++i)
        {
            Cell current = bag.Content.GetContent(position);
            if (current == null || current.Available) break;

            if (bag.Content.Remove(current.Peek()) != null) removed += 1;
        }

        if (removed == 0) return true;

        // Spawn ONE pickup and store the amount on it.
        GameObject instance = Instantiate(stackDrop.m_PickupPrefab, at, Quaternion.identity);
        LocalNameVariables variables = instance.GetComponent<LocalNameVariables>();
        if (variables != null) variables.Set(this.m_AmountVariable, removed);
        return true;
    }

    // True when this item drops as one stack pickup.
    public bool Handles(Item item)
    {
        StackDrop stackDrop = this.FindStackDrop(item);
        return stackDrop != null && stackDrop.m_PickupPrefab != null;
    }

    private StackDrop FindStackDrop(Item item)
    {
        if (this.m_StackDrops == null) return null;

        foreach (StackDrop stackDrop in this.m_StackDrops)
        {
            if (stackDrop.m_Item == item) return stackDrop;
        }

        return null;
    }
}
