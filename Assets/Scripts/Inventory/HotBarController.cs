using UnityEngine;

public class HotbarController : MonoBehaviour
{
    public InventoryContainer playerInventory;
    public HeldItemController heldItemController;
    public int selectedIndex = 0;

    private InventoryUIManager uiManager;

    private void Awake()
    {
        uiManager = FindAnyObjectByType<InventoryUIManager>();
        if (heldItemController == null)
            heldItemController = GetComponent<HeldItemController>();
    }

    public void NextSlot()
    {
        if (playerInventory == null || playerInventory.size == 0) return;
        selectedIndex = (selectedIndex + 1) % playerInventory.size;
        uiManager?.UpdateSelectionVisual();
        heldItemController?.RefreshHeldItem();
    }

    public void PreviousSlot()
    {
        if (playerInventory == null || playerInventory.size == 0) return;
        selectedIndex = (selectedIndex - 1 + playerInventory.size) % playerInventory.size;
        uiManager?.UpdateSelectionVisual();
        heldItemController?.RefreshHeldItem();
    }

    public void SelectSlot(int index)
    {
        if (playerInventory == null || index < 0 || index >= playerInventory.size) return;
        selectedIndex = index;
        uiManager?.UpdateSelectionVisual();
        heldItemController?.RefreshHeldItem();
    }

    public InventorySlot GetSelectedSlot() => playerInventory.slots[selectedIndex];
}