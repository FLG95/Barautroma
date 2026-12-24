using System.Collections.Generic;
using UnityEngine;

public class SubmarineRoom : MonoBehaviour
{
    [Header("Simulation d'eau")]
    public SubmarineWaterGrid waterGrid;
    public float maxWaterHeight = 2.5f; // Hauteur plafond utilisée pour calculer floodLevel (0..1)

    [Header("État (lecture seule, calculé depuis la grille)")]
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

    private BoxCollider _roomTrigger;
    private SubmarineNavigation _sub;

    private void Awake()
    {
        _roomTrigger = GetComponent<BoxCollider>();

        if (waterGrid == null)
        {
            var manager = GetComponentInParent<SubmarineBuilderManager>();
            if (manager != null)
                waterGrid = manager.GetWaterGridAtWorldPos(transform.position);
        }

        _sub = GetComponentInParent<SubmarineNavigation>();
    }

    private void FixedUpdate()
    {
        if (waterGrid == null) return;

        foreach (var breach in activeBreaches)
        {
            if (breach == null) continue;

            // Direction garantie vers l'intérieur de CETTE salle
            Vector3 toRoomCenter = transform.position - breach.transform.position;
            toRoomCenter.y = 0f;

            Vector3 injectPos = breach.transform.position;
            if (toRoomCenter.sqrMagnitude > 0.0001f)
            {
                // Décale d'une bonne demi-cellule vers l'intérieur de la pièce
                injectPos += toRoomCenter.normalized * (waterGrid.cellSize * 0.75f);
            }

            waterGrid.AddWaterAtWorldPos(injectPos, breach.leakRate * Time.fixedDeltaTime);
        }
        
        // 1. Eau manuelle (debug)
        if (isFlooding)
        {
            waterGrid.AddWaterAtWorldPos(transform.position, manualFloodRate * Time.fixedDeltaTime);
        }

        // 2. Pompe de drainage (retire de l'eau à l'emplacement de la salle)
        if (pumpActive && currentWater > 0.001f)
        {
            waterGrid.AddWaterAtWorldPos(transform.position, -pumpPower * Time.fixedDeltaTime);
        }
        
        foreach (var breach in activeBreaches)
        {
            if (breach != null)
                waterGrid.AddWaterAtWorldPos(breach.transform.position, breach.leakRate * Time.fixedDeltaTime);
        }

        // 3. Met à jour la lecture du niveau d'eau de la salle depuis la grille
        SampleWaterFromGrid();
    }

    private void SampleWaterFromGrid()
    {
        if (waterGrid == null || waterGrid.waterHeight == null || waterGrid.isSolid == null)
            return;

        // Utilise le trigger de la salle pour couvrir toute sa surface X/Z
        Vector3 size = _roomTrigger != null ? _roomTrigger.size : new Vector3(2f, 2f, 2f);
        Vector3 center = _roomTrigger != null ? transform.TransformPoint(_roomTrigger.center) : transform.position;
        Vector3 half = size * 0.5f;

        Vector3 localCenter = waterGrid.transform.InverseTransformPoint(center) - waterGrid.originLocal;

        int xMin = Mathf.Clamp(Mathf.FloorToInt((localCenter.x - half.x) / waterGrid.cellSize), 0, waterGrid.width - 1);
        int xMax = Mathf.Clamp(Mathf.FloorToInt((localCenter.x + half.x) / waterGrid.cellSize), 0, waterGrid.width - 1);
        int zMin = Mathf.Clamp(Mathf.FloorToInt((localCenter.z - half.z) / waterGrid.cellSize), 0, waterGrid.depth - 1);
        int zMax = Mathf.Clamp(Mathf.FloorToInt((localCenter.z + half.z) / waterGrid.cellSize), 0, waterGrid.depth - 1);

        float sum = 0f;
        int count = 0;

        for (int z = zMin; z <= zMax; z++)
        {
            for (int x = xMin; x <= xMax; x++)
            {
                int i = z * waterGrid.width + x;
                if (!waterGrid.isSolid[i])
                {
                    sum += waterGrid.waterHeight[i];
                    count++;
                }
            }
        }

        currentWater = count > 0 ? sum / count : 0f;

        float floorHeight = Mathf.Max(0.1f, waterGrid.floorMaxY - waterGrid.floorMinY);
        floodLevel = Mathf.Clamp01(currentWater / floorHeight);
    }

    // Retourne la hauteur d'eau en World Space à l'emplacement du centre de la salle.
    // Utilisé par PlayerMovement et UnderwaterEnvironmentController.
    public float GetWaterWorldY()
    {
        if (waterGrid == null) return float.MinValue;

        Vector3 localPos = waterGrid.transform.InverseTransformPoint(transform.position);
        localPos.y = waterGrid.originLocal.y + currentWater;
        return waterGrid.transform.TransformPoint(localPos).y;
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
                Debug.Log(_sub);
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
        if (waterGrid != null)
            waterGrid.AddWaterAtWorldPos(transform.position, amount);
    }

    public void SetSubmarine(SubmarineNavigation sub)
    {
        _sub = sub;
    }
}