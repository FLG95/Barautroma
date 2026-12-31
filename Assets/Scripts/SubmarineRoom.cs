using System.Collections.Generic;
using UnityEngine;

public class SubmarineRoom : MonoBehaviour
{
    [Header("Simulation d'eau (Volumétrique)")]
    private SubmarineRoomWater roomWater;

    [Header("État (lecture seule, synchronisé depuis SubmarineRoomWater)")]
    [Range(0f, 1f)] public float floodLevel = 0f;

    [Header("Pompe de drainage")]
    public bool pumpActive = true;
    public float pumpPower = 2f; // Volume d'eau vidé par seconde (m³/s)
    
    [Header("Mode manuel (optionnel / debug)")]
    private bool isFlooding = false;
    [SerializeField] private float manualFloodRate = 10f;
    
    [Header("Coque reliée à cette salle")]
    public List<SubmarineHull> hullSegments = new List<SubmarineHull>();

    private SubmarineNavigation _sub;
    private SubmarineWaterGrid _submarineWaterGrid;

    private void Awake()
    {
        if (roomWater == null)
            roomWater = GetComponent<SubmarineRoomWater>();

        if (roomWater != null && roomWater.visualGrid != null)
            _submarineWaterGrid = roomWater.visualGrid.GetComponent<SubmarineWaterGrid>();
        else
            _submarineWaterGrid = GetComponentInChildren<SubmarineWaterGrid>();

        _sub = GetComponentInParent<SubmarineNavigation>();
    }

    private void FixedUpdate()
    {
        if (roomWater == null) return;

        float dt = Time.fixedDeltaTime;
        float depth = Mathf.Max(0f, -transform.position.y);

        // 1. Apport global des brèches dans roomWater (pour floodLevel / UI / flottabilité)
        //    L'injection visuelle/3D est désormais gérée uniquement par SubmarineHull -> SubmarineWater3DLogic
        foreach (var hull in hullSegments)
        {
            if (hull == null || !hull.IsLeaking) continue;

            float inflow = hull.GetEffectiveLeakRate(depth, roomWater.FloodRatio) * dt;
            roomWater.AddWater(inflow);
        }

        // 2. Eau manuelle (debug)
        if (isFlooding)
        {
            float manualInflow = manualFloodRate * dt;
            roomWater.AddWater(manualInflow);

            if (_submarineWaterGrid != null)
            {
                float cellVol = Mathf.Max(0.01f, _submarineWaterGrid.cellSize * _submarineWaterGrid.cellSize * _submarineWaterGrid.cellSize);
                _submarineWaterGrid.AddWaterVolumeAtWorldPos(transform.position, manualInflow);
                
            }
        }

        // 3. Synchronise la pompe avec SubmarineRoomWater
        roomWater.pumpActive = pumpActive;
        roomWater.pumpRateM3s = pumpPower;

        // 4. Met à jour la lecture du niveau d'eau pour l'UI et le joueur
        floodLevel = roomWater.FloodRatio;
    }

    // Retourne la hauteur d'eau exacte à la position worldPos depuis la grille visuelle
    public float GetWaterWorldY(Vector3 worldPos)
    {
        if (roomWater == null) return float.MinValue;

        SubmarineWaterGrid grid = roomWater.visualGrid;
        if (grid != null && grid.waterHeight != null && grid.waterHeight.Length > 0)
        {
            int i = grid.WorldToCellIndex(worldPos);
            float h = grid.waterHeight[i];
            if (h <= 0.005f) return float.MinValue;

            Vector3 localSurface = new Vector3(0f, grid.originLocal.y + h, 0f);
            return grid.transform.TransformPoint(localSurface).y;
        }

        // Fallback si pas de grille visuelle
        if (roomWater.FloodRatio <= 0.001f)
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
        else if (other.TryGetComponent<EnemyFollowAI>(out var enemy) ||
                 (enemy = other.GetComponentInParent<EnemyFollowAI>()) != null)
        {
            enemy.SetSubmarineRoom(this);
            var passenger = enemy.GetComponent<SubmarinePassenger>();
            if (passenger != null) passenger.SetBoardedSubmarine(_sub);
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
        else if (other.TryGetComponent<EnemyFollowAI>(out var enemy) ||
                 (enemy = other.GetComponentInParent<EnemyFollowAI>()) != null)
        {
            enemy.ClearCurrentRoom(this);
        }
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
    
    public Vector3 GetRandomPointInRoom(float margin = 0.8f, bool useFullHeight = true, float fixedLocalY = 0f)
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box == null)
            return transform.position;

        Vector3 halfSize = box.size * 0.5f;
        float maxX = Mathf.Max(0f, halfSize.x - margin);
        float maxY = Mathf.Max(0f, halfSize.y - margin);
        float maxZ = Mathf.Max(0f, halfSize.z - margin);

        Vector3 localPoint = box.center + new Vector3(
            Random.Range(-maxX, maxX),
            useFullHeight ? Random.Range(-maxY, maxY) : fixedLocalY - box.center.y,
            Random.Range(-maxZ, maxZ)
        );

        return transform.TransformPoint(localPoint);
    }
}