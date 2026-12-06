using System;
using UnityEngine;

public class CommandSubmarine : MonoBehaviour
{
    
    Submarine submarine;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        submarine = transform.parent.Find("SubmarineBody")?.GetComponent<Submarine>();
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    private void OnTriggerStay(Collider other)
    {
        if (other.gameObject.CompareTag("Player"))
        {
            PlayerMovement player = other.gameObject.GetComponent<PlayerMovement>();
            if (player != null)
            {
                player.MoveSubmarine(submarine);
                
            }
        }
        
    }
}
