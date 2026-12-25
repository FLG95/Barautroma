using System.Collections.Generic;
using UnityEngine;

public class SubmarineRoom : MonoBehaviour
{
    [Header("Simulation d'eau (Volumétrique)")]
    public SubmarineRoomWater roomWater;

    [Header("État (lecture seule, synchronisé depuis SubmarineRoomWater)")]
    [Range(0f, 1f)] public float floodLevel = 0f;

    [Header("Pompe de drainage")]
    public bool pumpActive = true;
    public float pumpPower = 2f; // Volume d'eau vidé par seconde (m³/s)

    [Header("Brèches actives")]
    public List<HullBreach> activeBreaches = new List<HullBreach>();

    [Header("Mode manuel (optionnel / debug)")]
    private bool isFlooding = false;
    [SerializeField] private float manualFloodRate = 10f;
    
    [Header("Coque reliée à cette salle")]
    public List<SubmarineHull> hullSegments = new List<SubmarineHull>();

    private SubmarineNavigation _sub;

    private void Awake()
    {
        if (roomWater == null)
            roomWater = GetComponent<SubmarineRoomWater>();

        _sub = GetComponentInParent<SubmarineNavigation>();
    }

    private void FixedUpdate()
    {
        if (roomWater == null) return;

        float dt = Time.fixedDeltaTime;
        float depth = Mathf.Max(0f, -transform.position.y);

        // 1. Apport de tous les segments de coque endommagés
        foreach (var hull in hullSegments)
        {
            if (hull == null || !hull.IsLeaking) continue;

            float inflow = hull.GetEffectiveLeakRate(depth, roomWater.FloodRatio) * dt;
            roomWater.AddWater(inflow);

            if (roomWater.visualGrid != null && inflow > 0.0001f)
                roomWater.visualGrid.AddWaterAtWorldPos(hull.transform.position, inflow);
        }

        // 2. Eau manuelle (debug)
        if (isFlooding)
        {
            roomWater.AddWater(manualFloodRate * dt);
        }

        // 3. Synchronise la pompe avec SubmarineRoomWater (évite de pomper deux fois)
        roomWater.pumpActive = pumpActive;
        roomWater.pumpRateM3s = pumpPower;

        // 4. Met à jour la lecture du niveau d'eau pour l'UI et le joueur
        floodLevel = roomWater.FloodRatio;
    }

    // Retourne la hauteur d'eau en World Space.
    // Utilisé par PlayerMovement et UnderwaterEnvironmentController.
    public float GetWaterWorldY(Vector3 worldPos)
    {
        if (roomWater == null || roomWater.FloodRatio <= 0.001f)
            return float.MinValue;

        return roomWater.GetWorldSurfaceY();
    }

    public void SetIsFlooding(bool value) => isFlooding = value;
    public bool GetIsFlooding() => isFlooding;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            var movement = other.GetComponent<PlayerMovement>();
            if (movement != null)
            {
                movement.SetSubmarineRoom(this);
                movement.SetBoardedSubmarine(_sub);
            }

            var underwater = other.GetComponent<UnderwaterEnvironmentController>();
            if (underwater != null) underwater.SetCurrentRoom(this);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            var movement = other.GetComponent<PlayerMovement>();
            if (movement != null)
            {
                movement.ClearCurrentRoom(this);
            }

            var underwater = other.GetComponent<UnderwaterEnvironmentController>();
            if (underwater != null) underwater.ClearCurrentRoom(this);
        }
    }

    public void AddBreach(HullBreach breach)
    {
        if (breach != null && !activeBreaches.Contains(breach))
            activeBreaches.Add(breach);
    }

    public void RemoveBreach(HullBreach breach)
    {
        if (breach != null)
            activeBreaches.Remove(breach);
    }

    public void AddWater(float amount)
    {
        if (roomWater != null)
            roomWater.AddWater(amount);
    }

    public void SetSubmarine(SubmarineNavigation sub)
    {
        _sub = sub;
    }
    
    public void RegisterHull(SubmarineHull hull)
    {
        if (hull != null && !hullSegments.Contains(hull))
            hullSegments.Add(hull);
    }

    public void UnregisterHull(SubmarineHull hull)
    {
        if (hull != null)
            hullSegments.Remove(hull);
    }
}