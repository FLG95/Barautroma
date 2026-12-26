using UnityEngine;

public class HotbarController : MonoBehaviour
{
    public InventoryContainer playerInventory;
    public int selectedIndex = 0;

    private InventoryUIManager uiManager;

    private void Awake()
    {
        uiManager = FindFirstObjectByType<InventoryUIManager>();
    }

    public void NextSlot()
    {
        if (playerInventory == null || playerInventory.size == 0) return;
        selectedIndex = (selectedIndex + 1) % playerInventory.size;
        uiManager?.UpdateSelectionVisual();
    }

    public void PreviousSlot()
    {
        if (playerInventory == null || playerInventory.size == 0) return;
        selectedIndex = (selectedIndex - 1 + playerInventory.size) % playerInventory.size;
        uiManager?.UpdateSelectionVisual();
    }

    public void SelectSlot(int index)
    {
        if (playerInventory == null || index < 0 || index >= playerInventory.size) return;
        selectedIndex = index;
        uiManager?.UpdateSelectionVisual();
    }

    public InventorySlot GetSelectedSlot() => playerInventory.slots[selectedIndex];
}