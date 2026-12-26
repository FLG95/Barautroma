using UnityEngine;

[RequireComponent(typeof(InventoryContainer))]
public class ChestInteractable : MonoBehaviour, IInteractable
{
    private InventoryContainer _chestInventory;
    private InventoryUIManager _uiManager;

    private void Awake()
    {
        _chestInventory = GetComponent<InventoryContainer>();
        _uiManager = FindAnyObjectByType<InventoryUIManager>();
        
    }

    public InventoryContainer GetInventory() => _chestInventory;

    public void Interact(PlayerMovement player)
    {
        if (_uiManager == null) return;

        if (_uiManager.currentChest == _chestInventory)
            _uiManager.CloseChest();
        else
            _uiManager.OpenChest(_chestInventory);
    }

    public string GetInteractPrompt()
    {
        return "Ouvrir le coffre";
    }
}