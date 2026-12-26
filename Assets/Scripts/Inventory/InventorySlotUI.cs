using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class InventorySlotUI : MonoBehaviour, IPointerClickHandler
{
    public Image iconImage;
    public TextMeshProUGUI amountText;
    public Image background;

    private InventoryContainer parentInventory;
    private int slotIndex;
    private InventoryUIManager uiManager;

    public void Setup(InventoryContainer inv, int index, InventoryUIManager manager)
    {
        parentInventory = inv;
        slotIndex = index;
        uiManager = manager;
        Refresh();
    }

    public void Refresh()
    {
        InventorySlot slot = parentInventory.slots[slotIndex];

        if (slot.IsEmpty)
        {
            iconImage.enabled = false;
            amountText.text = "";
        }
        else
        {
            iconImage.enabled = true;
            iconImage.sprite = slot.item.icon;
            amountText.text = slot.amount > 1 ? slot.amount.ToString() : "";
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        // Si un coffre est ouvert, le clic transfère l'objet vers l'autre inventaire
        if (uiManager.currentChest != null)
        {
            InventorySlot slot = parentInventory.slots[slotIndex];
            if (slot.IsEmpty) return;

            InventoryContainer target = (parentInventory == uiManager.playerInventory)
                ? uiManager.currentChest
                : uiManager.playerInventory;

            if (target.AddItem(slot.item, slot.amount))
            {
                slot.Clear();
                parentInventory.NotifyChanged();
            }
        }
    }
}