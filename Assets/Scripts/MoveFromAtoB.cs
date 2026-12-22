using UnityEngine;

public class Ladder : MonoBehaviour
{

    [SerializeField] private Transform destinationA;

    [SerializeField] private Transform destinationB;

    
    private void OnTriggerStay(Collider other)
    {
        if (other.gameObject.CompareTag("Player"))
        {
            Debug.Log(other.gameObject.name);
            var player = other.gameObject.GetComponent<PlayerMovement>();
            if (player != null)
            {
                var playerPos = player.transform.position;

                var distToUp = Vector3.Distance(playerPos, destinationB.position);
                var distToDown = Vector3.Distance(playerPos, destinationA.position);

                if (distToUp < distToDown)
                    player.ClimbLadder(destinationA);
                else
                    player.ClimbLadder(destinationB);
            }
        }
    }
}