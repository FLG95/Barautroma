using System;
using System.Collections.Generic;
using UnityEngine;

public class SubmarineRoom : MonoBehaviour
{
    [Header("Surface de l'eau")]
    [SerializeField] private Transform waterPlane;
    [SerializeField] private Transform fullLocalY; // Repère du niveau max

    [Header("Dimensions & Eau")]
    public float volume = 30f; // Ex: petit sas = 8, grande salle = 60
    public float currentWater = 0f;
    [Range(0f, 1f)] public float floodLevel = 0f; // 0 = vide, 1 = plein

    [Header("Pompe de drainage")]
    public bool pumpActive = true;
    public float pumpPower = 2f; // Volume d'eau vidé par seconde (m³/s)

    [Header("Brèches actives")]
    public List<HullBreach> activeBreaches = new List<HullBreach>();

    [Header("Mode manuel (optionnel / debug)")]
    private bool isFlooding = false;
    [SerializeField] private float manualFloodRate = 10f;

    private float emptyLocalY;
    private float maxHeight;

    private void Awake()
    {
        if (waterPlane != null)
        {
            emptyLocalY = waterPlane.localPosition.y;
            waterPlane.gameObject.SetActive(false);
        }

        if (waterPlane != null && fullLocalY != null)
        {
            maxHeight = waterPlane.parent != null
                ? waterPlane.parent.InverseTransformPoint(fullLocalY.position).y
                : fullLocalY.position.y;
        }
    }

    private void Update()
    {
        if (waterPlane == null || fullLocalY == null) return;

        // 1. Eau qui entre par les brèches actives
        float inflow = 0f;
        foreach (var breach in activeBreaches)
        {
            if (breach != null)
                inflow += breach.leakRate;
        }

        // Ajout du mode manuel si tu veux tester sans brèche
        if (isFlooding)
            inflow += manualFloodRate;

        currentWater += inflow * Time.deltaTime;

        // 2. Pompe de drainage (ne vide que s'il y a de l'eau)
        if (pumpActive && currentWater > 0f)
        {
            currentWater -= pumpPower * Time.deltaTime;
        }

        // 3. Clamp et calcul du ratio 0..1
        currentWater = Mathf.Clamp(currentWater, 0f, volume);
        floodLevel = volume > 0f ? currentWater / volume : 0f;

        // 4. Mise à jour visuelle (en localPosition comme dans ton script d'origine)
        Vector3 pos = waterPlane.localPosition;
        pos.y = Mathf.Lerp(emptyLocalY, maxHeight, floodLevel);
        waterPlane.localPosition = pos;

        // 5. Désactive le Plane quand la salle est sèche
        bool hasWater = floodLevel > 0.001f;
        if (waterPlane.gameObject.activeSelf != hasWater)
        {
            waterPlane.gameObject.SetActive(hasWater);
        }
    }

    public float GetWaterWorldY()
    {
        return waterPlane != null ? waterPlane.position.y : float.MinValue;
    }

    public void SetIsFlooding(bool value)
    {
        isFlooding = value;
    }

    public bool GetIsFlooding()
    {
        return isFlooding;
    }


    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            other.GetComponent<PlayerMovement>().SetSubmarineRoom(this);
            other.GetComponent<UnderwaterEnvironmentController>().SetCurrentRoom(this);
        }
    }
    
    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            other.GetComponent<PlayerMovement>().ClearCurrentRoom(this);
            other.GetComponent<UnderwaterEnvironmentController>().ClearCurrentRoom(this);
        }
    }
    
    public void SetWaterReferences(Transform plane, Transform maxYMarker)
    {
        waterPlane = plane;
        fullLocalY = maxYMarker;

        if (waterPlane != null)
        {
            emptyLocalY = waterPlane.localPosition.y;
        }

        if (waterPlane != null && fullLocalY != null)
        {
            maxHeight = waterPlane.parent != null
                ? waterPlane.parent.InverseTransformPoint(fullLocalY.position).y
                : fullLocalY.position.y;
        }
    }
    
    public void AddBreach(HullBreach breach)
    {
        if (breach != null && !activeBreaches.Contains(breach))
        {
            activeBreaches.Add(breach);
        }
    }

    public void RemoveBreach(HullBreach breach)
    {
        if (breach != null)
        {
            activeBreaches.Remove(breach);
        }
    }
    
    public float GetEmptyWorldY()
    {
        if (waterPlane == null) return transform.position.y;
        return waterPlane.parent != null
            ? waterPlane.parent.TransformPoint(new Vector3(waterPlane.localPosition.x, emptyLocalY, waterPlane.localPosition.z)).y
            : waterPlane.position.y;
    }

    public float GetMaxWorldY()
    {
        return fullLocalY != null ? fullLocalY.position.y : transform.position.y;
    }

    public void AddWater(float amount)
    {
        currentWater = Mathf.Clamp(currentWater + amount, 0f, volume);
    }
    
    public float GetEmptyLocalYIn(Transform referenceSpace)
    {
        if (waterPlane == null) return referenceSpace.InverseTransformPoint(transform.position).y;

        Vector3 localEmptyPos = new Vector3(waterPlane.localPosition.x, emptyLocalY, waterPlane.localPosition.z);
        Vector3 worldEmptyPos = waterPlane.parent != null
            ? waterPlane.parent.TransformPoint(localEmptyPos)
            : localEmptyPos;

        return referenceSpace.InverseTransformPoint(worldEmptyPos).y;
    }

    public float GetMaxLocalYIn(Transform referenceSpace)
    {
        Vector3 worldMaxPos = fullLocalY != null ? fullLocalY.position : transform.position;
        return referenceSpace.InverseTransformPoint(worldMaxPos).y;
    }

    public float GetWaterLocalYIn(Transform referenceSpace)
    {
        Vector3 worldPos = waterPlane != null ? waterPlane.position : transform.position;
        return referenceSpace.InverseTransformPoint(worldPos).y;
    }
    
    public void ApplyWaterVisual()
    {
        if (waterPlane == null || fullLocalY == null) return;

        currentWater = Mathf.Clamp(currentWater, 0f, volume);
        floodLevel = volume > 0f ? currentWater / volume : 0f;

        Vector3 pos = waterPlane.localPosition;
        pos.y = Mathf.Lerp(emptyLocalY, maxHeight, floodLevel);
        waterPlane.localPosition = pos;

        bool hasWater = floodLevel > 0.001f;
        if (waterPlane.gameObject.activeSelf != hasWater)
            waterPlane.gameObject.SetActive(hasWater);
    }
    
}