using UnityEngine;

public class Ladder : MonoBehaviour, IInteractable
{

    [SerializeField] private Transform destinationA;
    [SerializeField] private Transform destinationB;
    
    public void Interact(PlayerMovement player)
    {
        var playerPos = player.transform.position;

        var distToUp = Vector3.Distance(playerPos, destinationB.position);
        var distToDown = Vector3.Distance(playerPos, destinationA.position);

        if (distToUp < distToDown)
            player.ClimbLadder(destinationA);
        else
            player.ClimbLadder(destinationB);
    }

    public string GetInteractPrompt()
    {
        return "Use ladder";
        
    }
}