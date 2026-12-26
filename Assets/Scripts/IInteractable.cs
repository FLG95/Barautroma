using UnityEngine;

public interface IInteractable
{
    void Interact(PlayerMovement player);
    string GetInteractPrompt(); // Optionnel : utile pour afficher "[E] Ouvrir le coffre"
}
