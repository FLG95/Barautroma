using System.Collections.Generic;
using UnityEngine;

public class SubmarineRoom : MonoBehaviour
{
    [Header("Dimensions locales de la salle")]
    public Vector3 roomSize = new Vector3(4f, 3f, 4f);

    [Header("Référence de la grille (source de vérité unique)")]
    public SubmarineWaterGrid visualGrid;

    [HideInInspector] public List<WaterGap> connectedGaps = new List<WaterGap>();

    [Header("État (lecture seule, synchronisé depuis la grille)")]
    [Range(0f, 1f)] public float floodLevel = 0f;

    [Header("Pompe de drainage")]
    public WaterPump pump;
    public bool pumpActive = true;

    [Header("Mode manuel (optionnel / debug)")]
    private bool isFlooding = false;
    [SerializeField] private float manualFloodRate = 10f;

    [Header("Coque reliée à cette salle")]
    public List<SubmarineHull> hullSegments = new List<SubmarineHull>();
    
    [Header("Pression océanique (débit entrant en m³/s)")]
    public float directOceanInflow = 0f; // Uniquement les brèches de CETTE salle
    public float oceanInflowRate = 0f;   // Débit total (direct ou propagé)
    public bool isPressurizedByOcean => oceanInflowRate > 0.05f;
    
    private SubmarineNavigation _sub;

    public SubmarineWaterGrid Grid
    {
        get
        {
            if (visualGrid == null)
                visualGrid = GetComponentInChildren<SubmarineWaterGrid>();
            return visualGrid;
        }
    }

    public float MaxVolume => Grid != null ? Grid.GetMaxVolume() : Mathf.Max(0.01f, roomSize.x * roomSize.y * roomSize.z);
    public float WaterVolume => Grid != null ? Grid.GetTotalWaterVolume() : 0f;
    public float FloodRatio => Mathf.Clamp01(WaterVolume / MaxVolume);
    public bool IsFull => WaterVolume >= MaxVolume - 0.001f;

    private void Awake()
    {
        if (visualGrid == null)
            visualGrid = GetComponentInChildren<SubmarineWaterGrid>();

        if (pump == null)
            pump = GetComponentInChildren<WaterPump>();

        if (pump != null)
            pump.SetActive(pumpActive);

        _sub = GetComponentInParent<SubmarineNavigation>();
    }

    private void FixedUpdate()
    {
        if (Grid == null) return;

        float dt = Time.fixedDeltaTime;

        // 1. Eau manuelle (debug)
        if (isFlooding)
        {
            AddWater(manualFloodRate * dt);
        }

        // 2. Synchronise l'état d'activation avec le script de la pompe
        if (pump != null && pump.isActive != pumpActive)
        {
            pump.SetActive(pumpActive);
        }

        // 3. Met à jour la lecture du niveau d'eau pour l'UI et le joueur
        floodLevel = FloodRatio;
        
        // La salle a au moins la pression de ses propres brèches
        if (directOceanInflow > 0f)
            oceanInflowRate = Mathf.Max(oceanInflowRate, directOceanInflow);
        
    }
    
    public void AddWater(float volumeDelta, SubmarineRoom ignoreSource = null)
    {
        if (Grid == null || Mathf.Abs(volumeDelta) <= 0.00001f) return;

        if (volumeDelta > 0f)
            Grid.AddWaterVolumeDistributed(volumeDelta);
        else
            Grid.RemoveWaterVolume(-volumeDelta);
    }

    public float GetWorldSurfaceY()
    {
        if (Grid == null)
        {
            float localSurfaceY = Mathf.Lerp(-roomSize.y * 0.5f, roomSize.y * 0.5f, FloodRatio);
            return transform.TransformPoint(new Vector3(0f, localSurfaceY, 0f)).y;
        }
        return Grid.GetAverageWorldSurfaceY();
    }

    // Retourne la hauteur d'eau exacte à la position worldPos depuis la grille visuelle
    public float GetWaterWorldY(Vector3 worldPos)
    {
        SubmarineWaterGrid grid = Grid;
        if (grid != null && grid.waterHeight != null && grid.waterHeight.Length > 0)
        {
            int i = grid.WorldToCellIndex(worldPos);
            float h = grid.waterHeight[i];
            if (h <= 0.005f) return float.MinValue;

            Vector3 localSurface = new Vector3(0f, grid.originLocal.y + h, 0f);
            return grid.transform.TransformPoint(localSurface).y;
        }

        // Fallback si pas de grille visuelle
        if (FloodRatio <= 0.001f)
            return float.MinValue;

        return GetWorldSurfaceY();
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
    
    // Appelé par la salle quand elle veut connaître le débit réel qui lui arrive des brèches
    public float GetOutflowRatePerGap()
    {
        if (oceanInflowRate <= 0.0001f) return 0f;

        return oceanInflowRate;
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
    
    public bool CheckOceanPressure()
    {
        var visited = new HashSet<SubmarineRoom>();
        var queue = new Queue<SubmarineRoom>();
        visited.Add(this);
        queue.Enqueue(this);

        while (queue.Count > 0)
        {
            SubmarineRoom current = queue.Dequeue();

            // 1. Vérification directe sur la coque (plus fiable que openRatio seul)
            if (current.hullSegments != null)
            {
                foreach (SubmarineHull hull in current.hullSegments)
                {
                    if (hull != null && hull.IsPassable)
                        return true;
                }
            }

            // 2. Parcours des portes / sas / brèches connectées
            foreach (WaterGap gap in current.connectedGaps)
            {
                if (gap == null) continue;

                bool isOpen = gap.openRatio > 0.001f || (gap.linkedHull != null && gap.linkedHull.IsPassable);
                if (!isOpen) continue;

                bool hasA = gap.roomA != null;
                bool hasB = gap.roomB != null;
                if (hasA != hasB)
                    return true;

                SubmarineRoom next = gap.roomA == current ? gap.roomB : gap.roomA;
                if (next != null && visited.Add(next))
                    queue.Enqueue(next);
            }
        }

        return false;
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