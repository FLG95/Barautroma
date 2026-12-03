using System;
using UnityEngine;
using UnityEngine.PlayerLoop;

public class Ladder : MonoBehaviour
{
    [SerializeField]
    private BoxCollider collider;
    
    [SerializeField]
    private Transform destinationA;

    [SerializeField]
    private Transform destinationB;
    
    

    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        collider.isTrigger = true;

    }
    
    
    private void OnTriggerStay(Collider other)
    {
        if (other.gameObject.CompareTag("Player"))
        {
            PlayerMovement player = other.gameObject.GetComponent<PlayerMovement>();
            if (player != null)
            {
                Vector3 playerPos = player.transform.position;
                
                float distToUp = Vector3.Distance(playerPos, destinationB.position);
                float distToDown = Vector3.Distance(playerPos, destinationA.position);

                if (distToUp < distToDown)
                {
                    player.ClimbLadder(destinationA);
                }
                else
                {
                    player.ClimbLadder(destinationB);
                }
            }
        }
    }
}
