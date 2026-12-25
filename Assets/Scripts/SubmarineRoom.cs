using System.Collections.Generic;
using UnityEngine;

public class SubmarineRoom : MonoBehaviour
{
    [Header("Simulation d'eau (Volumétrique)")]
    public SubmarineRoomWater roomWater;

    [Header("État (lecture seule, synchronisé depuis SubmarineRoomWater)")]
    public float currentWater = 0f;
    [Range(0f, 1f)] public float floodLevel = 0f;

    [Header("Pompe de drainage")]
    public bool pumpActive = true;
    public float pumpPower = 2f; // Volume d'eau vidé par seconde (m³/s)

    [Header("Brèches actives")]
    public List<HullBreach> activeBreaches = new List<HullBreach>();

    [Header("Mode manuel (optionnel / debug)")]
    private bool isFlooding = false;
    [SerializeField] private float manualFloodRate = 10f;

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
        float visualDelta = 0f;

        // 1. Apport des brèches actives
        foreach (var breach in activeBreaches)
        {
            if (breach == null) continue;
            float amount = breach.leakRate * dt;
            roomWater.AddWater(amount);
            visualDelta += amount;
        }

        // 2. Eau manuelle (debug)
        if (isFlooding)
        {
            float amount = manualFloodRate * dt;
            roomWater.AddWater(amount);
            visualDelta += amount;
        }

        // 3. Synchronise la pompe avec SubmarineRoomWater (évite de pomper deux fois)
        roomWater.pumpActive = pumpActive;
        roomWater.pumpRateM3s = pumpPower;

        // 4. Met à jour la grille visuelle si une brèche, le debug ou la pompe modifie l'eau
        if (roomWater.visualGrid != null)
        {
            if (Mathf.Abs(visualDelta) > 0.0001f)
                roomWater.visualGrid.AddWaterAtWorldPos(transform.position, visualDelta);

            if (pumpActive && roomWater.FloodRatio > 0.001f)
                roomWater.visualGrid.AddWaterAtWorldPos(transform.position, -pumpPower * dt);
        }

        // 5. Met à jour la lecture du niveau d'eau pour l'UI et le joueur
        floodLevel = roomWater.FloodRatio;
        currentWater = floodLevel * roomWater.MaxVolume;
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
        {
            roomWater.AddWater(amount);
            if (roomWater.visualGrid != null)
                roomWater.visualGrid.AddWaterAtWorldPos(transform.position, amount);
        }
    }

    public void SetSubmarine(SubmarineNavigation sub)
    {
        _sub = sub;
    }
}