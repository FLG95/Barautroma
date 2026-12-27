using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(PanelRenderer))]
public class InventoryUIManager : MonoBehaviour
{
    public InventoryContainer playerInventory;
    public HotbarController hotbar;
    public InventoryContainer currentChest;

    [Header("Contrôles à bloquer quand un coffre est ouvert")]
    [Tooltip("Glissez ici votre script de déplacement du joueur et celui de la caméra")]
    public PlayerMovement playerMovement;
    

    private PanelRenderer panelRenderer;
    private VisualElement hotbarContainer;
    private VisualElement chestPanel;
    private VisualElement chestGrid;
    private VisualElement _crosshair;
    private VisualElement _hotbar;
    
    private Label _interactionPrompt;

    private List<VisualElement> hotbarSlots = new List<VisualElement>();
    private List<VisualElement> chestSlots = new List<VisualElement>();
    
    private int _lastUIVersion = -1;

    // ... OnEnable, OnDisable, OnUIReloaded, CreateSlotElement, OnSlotClicked, BuildHotbar restent identiques ...

    public void OpenChest(InventoryContainer chest)
    {
        if (currentChest != null)
            currentChest.OnInventoryChanged -= RefreshChest;

        currentChest = chest;
        currentChest.OnInventoryChanged += RefreshChest;

        chestGrid.Clear();
        chestSlots.Clear();

        for (int i = 0; i < currentChest.size; i++)
        {
            var slotEl = CreateSlotElement(currentChest, i);
            chestGrid.Add(slotEl);
            chestSlots.Add(slotEl);
        }

        chestPanel.style.display = DisplayStyle.Flex;
        RefreshChest();

        // Afficher la souris et bloquer joueur + caméra
        SetGameplayActive(false);
        
        if (_crosshair != null) _crosshair.style.display = DisplayStyle.None; // ou DisplayStyle.Flex pour la réafficher
    }

    public void CloseChest()
    {
        if (currentChest != null)
        {
            currentChest.OnInventoryChanged -= RefreshChest;
            currentChest = null;
        }
        chestPanel.style.display = DisplayStyle.None;

        // Cacher la souris et réactiver joueur + caméra
        SetGameplayActive(true);
        if (_crosshair != null) _crosshair.style.display = DisplayStyle.Flex;

    }
    
    private void SetGameplayActive(bool active)
    {
        UnityEngine.Cursor.lockState = active ? CursorLockMode.Locked : CursorLockMode.None;
        UnityEngine.Cursor.visible = !active;

        if (playerMovement != null)
            playerMovement.SetInventoryOpen(!active);
    }

    private void OnEnable()
    {
        panelRenderer = GetComponent<PanelRenderer>();
        
        if (playerInventory != null)
            playerInventory.OnInventoryChanged += RefreshHotbar;

        // Subscribe to receive the root VisualElement
        panelRenderer.RegisterUIReloadCallback(OnUIReloaded);
    }

    private void OnDisable()
    {
        if (panelRenderer != null)
            panelRenderer.UnregisterUIReloadCallback(OnUIReloaded);

        if (playerInventory != null)
            playerInventory.OnInventoryChanged -= RefreshHotbar;
        if (currentChest != null)
            currentChest.OnInventoryChanged -= RefreshChest;
    }

    private void OnUIReloaded(PanelRenderer renderer, VisualElement root, int version)
    {
        if (version == _lastUIVersion) return;
        _lastUIVersion = version;

        hotbarContainer = root.Q<VisualElement>("hotbar");
        chestPanel = root.Q<VisualElement>("chest-panel");
        chestGrid = root.Q<VisualElement>("chest-grid");
        _crosshair = root.Q<VisualElement>("crosshair");
        _interactionPrompt = root.Q<Label>("interaction-prompt");
        _hotbar = root.Q<VisualElement>("hotbar");
        
        BuildHotbar();
        CloseChest();
    }
    
    private VisualElement CreateSlotElement(InventoryContainer container, int index)
    {
        var slotEl = new VisualElement();
        slotEl.AddToClassList("slot");

        var icon = new VisualElement { name = "icon" };
        icon.AddToClassList("slot-icon");
        icon.pickingMode = PickingMode.Ignore;

        var amount = new Label { name = "amount" };
        amount.AddToClassList("slot-amount");
        amount.pickingMode = PickingMode.Ignore;

        slotEl.Add(icon);
        slotEl.Add(amount);

        // Clic sur la case : transfère entre le joueur et le coffre ouvert
        slotEl.RegisterCallback<ClickEvent>(evt => OnSlotClicked(container, index));

        return slotEl;
    }

    private void OnSlotClicked(InventoryContainer sourceInv, int index)
    {
        if (currentChest == null) return;

        InventorySlot slot = sourceInv.slots[index];
        if (slot.IsEmpty) return;

        InventoryContainer targetInv = (sourceInv == playerInventory)
            ? currentChest
            : playerInventory;

        if (targetInv.AddItem(slot.item, slot.amount))
        {
            slot.Clear();
            sourceInv.NotifyChanged();
        }
    }

    private void BuildHotbar()
    {
        hotbarContainer.Clear();
        hotbarSlots.Clear();

        for (int i = 0; i < playerInventory.size; i++)
        {
            var slotEl = CreateSlotElement(playerInventory, i);
            hotbarContainer.Add(slotEl);
            hotbarSlots.Add(slotEl);
        }

        RefreshHotbar();
        UpdateSelectionVisual();
    }

    public void UpdateSelectionVisual()
    {
        for (int i = 0; i < hotbarSlots.Count; i++)
        {
            hotbarSlots[i].EnableInClassList("slot-selected", i == hotbar.selectedIndex);
        }
    }

    private void RefreshHotbar()
    {
        for (int i = 0; i < hotbarSlots.Count; i++)
            UpdateSlotUI(hotbarSlots[i], playerInventory.slots[i]);
    }

    private void RefreshChest()
    {
        if (currentChest == null) return;
        for (int i = 0; i < chestSlots.Count; i++)
            UpdateSlotUI(chestSlots[i], currentChest.slots[i]);
    }

    private void UpdateSlotUI(VisualElement slotEl, InventorySlot slot)
    {
        var icon = slotEl.Q<VisualElement>("icon");
        var amount = slotEl.Q<Label>("amount");

        if (slot.IsEmpty)
        {
            icon.style.backgroundImage = null;
            amount.text = "";
        }
        else
        {
            icon.style.backgroundImage = new StyleBackground(slot.item.icon);
            amount.text = slot.amount > 1 ? slot.amount.ToString() : "";
        }
    }
    
    public void SetCrosshairVisible(bool isVisible)
    {
        if (_crosshair != null)
            _crosshair.style.display = isVisible ? DisplayStyle.Flex : DisplayStyle.None;
    }
    
    public void SetInteractionPrompt(string text)
    {
        if (_interactionPrompt == null) return;

        if (string.IsNullOrEmpty(text))
        {
            _interactionPrompt.style.display = DisplayStyle.None;
        }
        else
        {
            _interactionPrompt.text = text;
            _interactionPrompt.style.display = DisplayStyle.Flex;
        }
    }
    
    public void SetHotbarVisible(bool isVisible)
    {
        if (_hotbar != null)
            _hotbar.style.display = isVisible ? DisplayStyle.Flex : DisplayStyle.None;
    }
}