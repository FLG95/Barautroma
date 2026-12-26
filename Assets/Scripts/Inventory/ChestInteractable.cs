using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(InventoryContainer))]
public class ChestInteractable : MonoBehaviour
{
    public InputActionReference interactAction; // Action type Button (ex: touche E)
    private InventoryContainer chestInventory;
    private InventoryUIManager uiManager;
    private bool playerInRange;

    private void Awake()
    {
        chestInventory = GetComponent<InventoryContainer>();
        uiManager = FindFirstObjectByType<InventoryUIManager>();
    }

    private void OnEnable()
    {
        if (interactAction != null)
        {
            interactAction.action.Enable();
            interactAction.action.performed += OnInteract;
        }
    }

    private void OnDisable()
    {
        if (interactAction != null)
        {
            interactAction.action.performed -= OnInteract;
            interactAction.action.Disable();
        }
    }

    private void OnInteract(InputAction.CallbackContext ctx)
    {
        if (uiManager == null) return;

        // 1. Si ce coffre est déjà ouvert, on le ferme toujours (peu importe playerInRange)
        if (uiManager.currentChest == chestInventory)
        {
            uiManager.CloseChest();
            return;
        }

        // 2. Sinon, on l'ouvre uniquement si le joueur est à portée
        if (playerInRange)
        {
            uiManager.OpenChest(chestInventory);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player")) playerInRange = true;
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerInRange = false;
            if (uiManager.currentChest == chestInventory)
                uiManager.CloseChest();
        }
    }
}