using System;
using UnityEngine;
using UnityEngine.Rendering;

public class UnderwaterEnvironmentController : MonoBehaviour
{
    [Header("Références visuelles")]
    [SerializeField] private GameObject fogOverlay;
    [SerializeField] private Volume underwaterVolume;
    [SerializeField] private Transform cameraTransform;
    
    [Header("État")]
    public bool isInsideSubmarine = true;
    private SubmarineRoom _currentRoom;
    private HealthAndOxygen _playerHealth; // <--- 1. Ajoute la référence

    [SerializeField] private bool useOceanSurfaceY = false;
    [SerializeField] private float oceanSurfaceY = 0f;
    

    private void Start()
    {
        _playerHealth = GetComponent<HealthAndOxygen>();
    }

    private void Update()
    {
        bool isSubmerged = !isInsideSubmarine;
        
        if (isInsideSubmarine && _currentRoom != null && cameraTransform != null)
        {
            if (_currentRoom.floodLevel > 0.001f)
            {
                isSubmerged = cameraTransform.position.y < _currentRoom.GetWaterWorldY(cameraTransform.position);
            }
        }

        if (isSubmerged && useOceanSurfaceY && cameraTransform != null)
        {
            isSubmerged = cameraTransform.position.y < oceanSurfaceY;
        }

        // <--- 2. Met à jour la dépletion d'oxygène selon si la tête est sous l'eau
        if (_playerHealth != null)
        {
            _playerHealth.SetOxygenDepletion(isSubmerged);
        }

        if (fogOverlay != null && fogOverlay.activeSelf != isSubmerged)
        {
            fogOverlay.SetActive(isSubmerged);
        }

        if (underwaterVolume != null)
        {
            float targetWeight = isSubmerged ? 1f : 0f;
            underwaterVolume.weight = Mathf.MoveTowards(underwaterVolume.weight, targetWeight, Time.deltaTime * 6f);
        }
    }

    public void SetIsInsideSubmarine(bool value)
    {
        isInsideSubmarine = value;
    }

    public void SetCurrentRoom(SubmarineRoom room)
    {
        _currentRoom = room;
    }

    public void ClearCurrentRoom(SubmarineRoom room)
    {
        if (_currentRoom == room)
        {
            _currentRoom = null;
        }
    }
}