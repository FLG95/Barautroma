using UnityEngine;

public class Ladder : MonoBehaviour
{
    [SerializeField] private BoxCollider collider;

    [SerializeField] private Transform destinationA;

    [SerializeField] private Transform destinationB;


    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private void Start()
    {
        collider.isTrigger = true;
    }


    private void OnTriggerStay(Collider other)
    {
        if (other.gameObject.CompareTag("Player"))
        {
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