using System;
using UnityEngine;

public class InventoryContainer : MonoBehaviour
{
    public int size = 9;
    public InventorySlot[] slots;
    
    // Événement déclenché dès que l'inventaire change (pour rafraîchir l'UI)
    public event Action OnInventoryChanged;

    private void Awake()
    {
        if (slots == null || slots.Length != size)
        {
            slots = new InventorySlot[size];
            for (int i = 0; i < size; i++)
                slots[i] = new InventorySlot();
        }
    }

    public bool AddItem(ItemData item, int amount)
    {
        if (item == null || amount <= 0) return false;

        // 1. Essayer de remplir les stacks existants
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].item == item && slots[i].amount < item.maxStack)
            {
                int spaceLeft = item.maxStack - slots[i].amount;
                int toAdd = Mathf.Min(spaceLeft, amount);
                slots[i].amount += toAdd;
                amount -= toAdd;

                if (amount <= 0)
                {
                    OnInventoryChanged?.Invoke();
                    return true;
                }
            }
        }

        // 2. Chercher une case vide
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].IsEmpty)
            {
                int toAdd = Mathf.Min(item.maxStack, amount);
                slots[i].Set(item, toAdd);
                amount -= toAdd;

                if (amount <= 0)
                {
                    OnInventoryChanged?.Invoke();
                    return true;
                }
            }
        }

        OnInventoryChanged?.Invoke();
        return amount <= 0; // Retourne false s'il n'y avait plus assez de place
    }

    // Échange ou empile deux cases (même entre deux inventaires différents)
    public static void SwapOrStack(InventoryContainer invA, int indexA, InventoryContainer invB, int indexB)
    {
        InventorySlot slotA = invA.slots[indexA];
        InventorySlot slotB = invB.slots[indexB];

        if (slotA.IsEmpty && slotB.IsEmpty) return;

        // Si c'est le même objet, on empile
        if (!slotA.IsEmpty && slotA.item == slotB.item && slotB.amount < slotB.item.maxStack)
        {
            int spaceLeft = slotB.item.maxStack - slotB.amount;
            int toTransfer = Mathf.Min(spaceLeft, slotA.amount);
            slotB.amount += toTransfer;
            slotA.amount -= toTransfer;

            if (slotA.amount <= 0) slotA.Clear();
        }
        else // Sinon, on échange les deux cases
        {
            ItemData tempItem = slotA.item;
            int tempAmount = slotA.amount;

            slotA.Set(slotB.item, slotB.amount);
            slotB.Set(tempItem, tempAmount);
        }

        invA.NotifyChanged();
        if (invA != invB) invB.NotifyChanged();
    }

    public void NotifyChanged() => OnInventoryChanged?.Invoke();
}