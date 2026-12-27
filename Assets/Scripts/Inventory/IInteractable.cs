using UnityEngine;

public interface IInteractable
{
    void Interact(PlayerMovement player);
    string GetInteractText();
}
