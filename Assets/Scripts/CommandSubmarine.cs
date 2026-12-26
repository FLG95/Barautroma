using UnityEngine;

public class CommandSubmarine : MonoBehaviour, IInteractable
{
    private SubmarineNavigation _submarine;

    private void Awake()
    {
        if (_submarine == null)
            _submarine = transform.parent.parent.GetComponentInChildren<SubmarineNavigation>();
    }
    
    public void Interact(PlayerMovement player)
    {
        player.TogglePiloting(_submarine);
    }

    public string GetInteractPrompt()
    {
        return "Piloter le Sous marin";
    }
    
}