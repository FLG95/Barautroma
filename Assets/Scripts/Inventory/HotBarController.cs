using UnityEngine;
using UnityEngine.InputSystem;

public class HotbarController : MonoBehaviour
{
    public InventoryContainer playerInventory;
    public int selectedIndex = 0;

    [Header("Input Actions")]
    public InputActionReference scrollAction; // Action type Value (Vector2 ou Axis)
    public InputActionReference closeAction;  // Action Escape (Button)

    private InventoryUIManager uiManager;

    private void Awake()
    {
        uiManager = FindFirstObjectByType<InventoryUIManager>();
    }

    private void OnEnable()
    {
        if (scrollAction != null) scrollAction.action.Enable();
        if (closeAction != null)
        {
            closeAction.action.Enable();
            closeAction.action.performed += OnClosePerformed;
        }
    }

    private void OnDisable()
    {
        if (scrollAction != null) scrollAction.action.Disable();
        if (closeAction != null)
        {
            closeAction.action.performed -= OnClosePerformed;
            closeAction.action.Disable();
        }
    }

    private void Update()
    {
        if (playerInventory == null || playerInventory.size == 0) return;

        // 1. Molette via Input Action
        if (scrollAction != null)
        {
            float scrollY = scrollAction.action.ReadValue<Vector2>().y;
            if (scrollY > 0.1f)
            {
                selectedIndex = (selectedIndex - 1 + playerInventory.size) % playerInventory.size;
                uiManager?.UpdateSelectionVisual();
            }
            else if (scrollY < -0.1f)
            {
                selectedIndex = (selectedIndex + 1) % playerInventory.size;
                uiManager?.UpdateSelectionVisual();
            }
        }

        // 2. Touches 1 à 9 via Keyboard.current (New Input System)
        var kb = Keyboard.current;
        if (kb != null)
        {
            for (int i = 0; i < playerInventory.size && i < 9; i++)
            {
                if (kb[Key.Digit1 + i].wasPressedThisFrame)
                {
                    selectedIndex = i;
                    uiManager?.UpdateSelectionVisual();
                }
            }
        }
    }

    private void OnClosePerformed(InputAction.CallbackContext ctx)
    {
        if (uiManager != null && uiManager.currentChest != null)
            uiManager.CloseChest();
    }

    public InventorySlot GetSelectedSlot() => playerInventory.slots[selectedIndex];
}