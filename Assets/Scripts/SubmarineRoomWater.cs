using System.Collections.Generic;
using UnityEngine;

public class SubmarineRoomWater : MonoBehaviour
{
    [Header("Dimensions locales de la salle")]
    public Vector3 roomSize = new Vector3(4f, 3f, 4f);

    [Header("État de l'eau (en m³)")]
    [SerializeField] private float waterVolume = 0f;

    //[Header("Pompe")]
    [HideInInspector] public bool pumpActive = false;
    [HideInInspector] public float pumpRateM3s = 2f;

    [Header("Visuel")]
    public SubmarineWaterGrid visualGrid;

    private static readonly Queue<SubmarineRoomWater> _bfsQueue = new Queue<SubmarineRoomWater>();
    private static readonly HashSet<SubmarineRoomWater> _bfsVisited = new HashSet<SubmarineRoomWater>();
    private static readonly List<SubmarineRoomWater> _receivers = new List<SubmarineRoomWater>();
    
    // Ouvertures connectées à cette salle (rempli automatiquement par WaterGap)
    [HideInInspector] public List<WaterGap> connectedGaps = new List<WaterGap>();

    public float MaxVolume => Mathf.Max(0.01f, roomSize.x * roomSize.y * roomSize.z);
    public float FloodRatio => Mathf.Clamp01(waterVolume / MaxVolume);
    public bool IsFull => waterVolume >= MaxVolume - 0.001f;

    /// Ajoute (ou retire si négatif) de l'eau en m³.
    /// Si la salle est pleine, un BFS trouve TOUTES les salles accessibles non pleines
    /// et y répartit 100% du surplus sans jamais rien perdre ni boucler.
    public void AddWater(float volumeDelta, SubmarineRoomWater ignoreSource = null)
    {
        if (volumeDelta < 0f)
        {
            waterVolume = Mathf.Max(0f, waterVolume + volumeDelta);
            return;
        }

        if (volumeDelta <= 0f) return;

        float space = MaxVolume - waterVolume;
        if (volumeDelta <= space)
        {
            waterVolume += volumeDelta;
            return;
        }

        // La salle devient pleine, on garde le surplus exact à redistribuer
        waterVolume = MaxVolume;
        float remaining = volumeDelta - space;

        DistributeExcessBFS(remaining);
    }

    private void DistributeExcessBFS(float remaining)
    {
        if (remaining <= 0.0001f) return;

        _bfsQueue.Clear();
        _bfsVisited.Clear();
        _receivers.Clear();

        _bfsQueue.Enqueue(this);
        _bfsVisited.Add(this);

        while (_bfsQueue.Count > 0)
        {
            SubmarineRoomWater curr = _bfsQueue.Dequeue();

            foreach (var gap in curr.connectedGaps)
            {
                if (gap == null || gap.openRatio <= 0.001f) continue;

                SubmarineRoomWater other = (gap.roomA == curr) ? gap.roomB : gap.roomA;
                if (other == null || _bfsVisited.Contains(other)) continue;

                _bfsVisited.Add(other);

                if (!other.IsFull)
                {
                    // Salle accessible et pas encore pleine : elle va recevoir de l'eau !
                    _receivers.Add(other);
                }
                else
                {
                    // Salle déjà pleine : on continue de traverser à travers elle pour trouver les salles suivantes
                    _bfsQueue.Enqueue(other);
                }
            }
        }

        if (_receivers.Count == 0) return; // Tout le compartiment connecté est réellement à 100%

        // Distribue en boucle jusqu'à épuisement de `remaining` (au cas où une petite salle se remplit en cours de route)
        int safety = 0;
        while (remaining > 0.0001f && _receivers.Count > 0 && safety++ < 8)
        {
            float share = remaining / _receivers.Count;
            float used = 0f;

            for (int i = _receivers.Count - 1; i >= 0; i--)
            {
                SubmarineRoomWater r = _receivers[i];
                float space = r.MaxVolume - r.waterVolume;
                float add = Mathf.Min(share, space);

                r.waterVolume += add;
                used += add;

                if (r.IsFull)
                    _receivers.RemoveAt(i);
            }

            remaining -= used;
            if (used <= 0.0001f) break;
        }
    }

    public float GetWorldSurfaceY()
    {
        float localSurfaceY = Mathf.Lerp(-roomSize.y * 0.5f, roomSize.y * 0.5f, FloodRatio);
        return transform.TransformPoint(new Vector3(0f, localSurfaceY, 0f)).y;
    }

    private void FixedUpdate()
    {
        if (pumpActive && waterVolume > 0f)
            AddWater(-pumpRateM3s * Time.fixedDeltaTime);

        if (visualGrid != null)
            visualGrid.SyncRoomHeight(transform.position, roomSize, FloodRatio);
    }
}