using System;
using Unity.Collections;
using UnityEngine;

public class CommandSubmarine : MonoBehaviour
{
    
    private SubmarineNavigation _submarine;
    
    private void Awake()
    {
        if (_submarine == null)
            _submarine = transform.parent.parent.GetComponentInChildren<SubmarineNavigation>();
    }
    
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player") && other.TryGetComponent(out PlayerMovement player))
        {
            player.SetNearbySubmarine(_submarine);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player") && other.TryGetComponent(out PlayerMovement player))
        {
            player.SetNearbySubmarine(null);
        }
    }
}
