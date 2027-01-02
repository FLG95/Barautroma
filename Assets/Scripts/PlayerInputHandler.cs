using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerMovement))]
public class PlayerInputHandler : MonoBehaviour
{
    private PlayerMovement _playerMovement;
    private HotbarController _hotbarController;
    private InventoryUIManager _uiManager;
    private HeldItemController _heldItemController;
    private Submarine3DSonar _sonar;

    private void Awake()
    {
        _playerMovement = GetComponent<PlayerMovement>();
        _hotbarController = GetComponent<HotbarController>();
        _uiManager = FindAnyObjectByType<InventoryUIManager>();
        _heldItemController = GetComponent<HeldItemController>();
        _sonar = FindAnyObjectByType<Submarine3DSonar>();
    }

    // --- Mouvement & Sous-marin ---

    public void OnMove(InputAction.CallbackContext context)
    {
        _playerMovement.SetMoveInput(context.ReadValue<Vector2>());
    }

    public void OnJump(InputAction.CallbackContext context)
    {
        if (context.performed)
            _playerMovement.HandleJumpPerformed();
        else if (context.canceled)
            _playerMovement.HandleJumpCanceled();
    }

    public void OnSprint(InputAction.CallbackContext context)
    {
        if (context.performed)
            _playerMovement.SetSprinting(true);
        else if (context.canceled)
            _playerMovement.SetSprinting(false);
    }

    public void OnCrouch(InputAction.CallbackContext context)
    {
        if (context.performed)
            _playerMovement.SetCrouching(true);
        else if (context.canceled)
            _playerMovement.SetCrouching(false);
    }

    public void OnInteract(InputAction.CallbackContext context)
    {
        if (context.performed)
            _playerMovement.HandleInteractPerformed();
        else if (context.canceled)
            _playerMovement.HandleInteractCanceled();
    }

    public void OnMousePosition(InputAction.CallbackContext context)
    {
        _playerMovement.SetPointerScreenPos(context.ReadValue<Vector2>());
    }

    public void OnLeftClick(InputAction.CallbackContext context)
    {
        if (_playerMovement.GetIsPiloting())
        {
            if (context.performed)
                _playerMovement.SetHoldingNavigate(true);
            else if (context.canceled)
                _playerMovement.SetHoldingNavigate(false);
            return;
        }

        if (_heldItemController == null) return;

        if (context.performed)
            _heldItemController.StartUseHeldItem(_playerMovement);
        else if (context.canceled)
            _heldItemController.StopUseHeldItem(_playerMovement);
    }

    public void OnRightClick(InputAction.CallbackContext context)
    {
        if (_playerMovement.GetIsPiloting() && _sonar != null)
        {
            if (context.performed)
                _sonar.SetRotating(true);
            else if (context.canceled)
                _sonar.SetRotating(false);
            return;
        }

        if (context.performed)
            _playerMovement.CancelSubmarineNavigation();
    }

    public void OnFloodingSubmarine(InputAction.CallbackContext context)
    {
        if (context.performed)
            _playerMovement.ToggleRoomFlooding();
    }

    // --- Inventaire & Hotbar ---

    // Action: Value -> Vector2 (Mouse Scroll)
    public void OnScroll(InputAction.CallbackContext context)
    {
        if (!context.performed || _hotbarController == null) return;

        float scrollY = context.ReadValue<Vector2>().y;
        if (scrollY > 0.1f)
            _hotbarController.PreviousSlot();
        else if (scrollY < -0.1f)
            _hotbarController.NextSlot();
    }

    // Action: Button (Escape)
    public void OnClose(InputAction.CallbackContext context)
    {
        if (!context.performed) return;

        if (_uiManager != null && _uiManager.currentChest != null)
            _uiManager.CloseChest();
    }

    // Optionnel : si tu crées une action SelectSlot (touche 1-9) en Value -> Float ou via des actions séparées
    public void OnSelectSlot1(InputAction.CallbackContext ctx) { if (ctx.performed) _hotbarController?.SelectSlot(0); }
    public void OnSelectSlot2(InputAction.CallbackContext ctx) { if (ctx.performed) _hotbarController?.SelectSlot(1); }
    public void OnSelectSlot3(InputAction.CallbackContext ctx) { if (ctx.performed) _hotbarController?.SelectSlot(2); }
    public void OnSelectSlot4(InputAction.CallbackContext ctx) { if (ctx.performed) _hotbarController?.SelectSlot(3); }
    public void OnSelectSlot5(InputAction.CallbackContext ctx) { if (ctx.performed) _hotbarController?.SelectSlot(4); }
    public void OnSelectSlot6(InputAction.CallbackContext ctx) { if (ctx.performed) _hotbarController?.SelectSlot(5); }
    public void OnSelectSlot7(InputAction.CallbackContext ctx) { if (ctx.performed) _hotbarController?.SelectSlot(6); }
    public void OnSelectSlot8(InputAction.CallbackContext ctx) { if (ctx.performed) _hotbarController?.SelectSlot(7); }
    public void OnSelectSlot9(InputAction.CallbackContext ctx) { if (ctx.performed) _hotbarController?.SelectSlot(8); }
}