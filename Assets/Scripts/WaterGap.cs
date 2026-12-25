using UnityEngine;

public class WaterGap : MonoBehaviour
{
    public enum GapType
    {
        HorizontalDoor,
        VerticalHatch
    }

    [Header("Type et salles reliées")] public GapType gapType = GapType.HorizontalDoor;
    public SubmarineRoomWater roomA; // Pour VerticalHatch : la salle du HAUT
    public SubmarineRoomWater roomB; // Pour VerticalHatch : la salle du BAS

    [Header("Ouverture")] [Range(0f, 1f)] public float openRatio = 0f; // 0 = fermé, 1 = ouvert
    public float flowSpeed = 8f; // Vitesse de transfert (m³/s par mètre de différence)

    [Header("Visuel de vagues")] public SubmarineWaterGrid visualGridA;
    public SubmarineWaterGrid visualGridB;

    [Header("Océan (si un côté est extérieur / null)")]
    public float oceanFloodRateM3s = 15f; // Débit de l'océan en m³/s quand le sas/porte est grand ouvert

    
    private void Start()
    {
        if (roomA != null && !roomA.connectedGaps.Contains(this))
            roomA.connectedGaps.Add(this);
        if (roomB != null && !roomB.connectedGaps.Contains(this))
            roomB.connectedGaps.Add(this);
    }

    private void FixedUpdate()
    {
        if (openRatio <= 0.001f) return;

        float dt = Time.fixedDeltaTime;

        // Cas 1 : Porte ou sas donnant vers l'EXTÉRIEUR (un des deux côtés est null)
        if (roomA == null && roomB != null)
        {
            float inflow = oceanFloodRateM3s * openRatio * dt;
            roomB.AddWater(inflow);
            if (visualGridB != null)
                visualGridB.AddWaterAtWorldPos(transform.position, inflow);
            return;
        }
        if (roomB == null && roomA != null)
        {
            float inflow = oceanFloodRateM3s * openRatio * dt;
            roomA.AddWater(inflow);
            if (visualGridA != null)
                visualGridA.AddWaterAtWorldPos(transform.position, inflow);
            return;
        }
        if (roomA == null && roomB == null)
        {
            return;
        }

        if (gapType == GapType.HorizontalDoor)
        {
            float surfaceA = roomA.GetWorldSurfaceY();
            float surfaceB = roomB.GetWorldSurfaceY();
            float diff = surfaceA - surfaceB;
            if (Mathf.Abs(diff) < 0.002f) return;

            float flow = Mathf.Sign(diff) * Mathf.Sqrt(Mathf.Abs(diff)) * flowSpeed * openRatio * dt;
            if (flow > 0f)
            {
                float transfer = Mathf.Min(flow, roomA.FloodRatio * roomA.MaxVolume);
                roomA.AddWater(-transfer, roomB);
                roomB.AddWater(transfer, roomA);
                if (visualGridB != null) visualGridB.AddWaterAtWorldPos(transform.position, transfer);
            }
            else
            {
                float transfer = Mathf.Min(-flow, roomB.FloodRatio * roomB.MaxVolume);
                roomB.AddWater(-transfer, roomA);
                roomA.AddWater(transfer, roomB);
                if (visualGridA != null) visualGridA.AddWaterAtWorldPos(transform.position, transfer);
            }
        }
        else // VerticalHatch (roomA = haut, roomB = bas)
        {
            // Gravité uniquement : la montée est déjà gérée instantanément par PushExcessToNeighbors !
            if (!roomB.IsFull)
            {
                float upperWater = roomA.FloodRatio * roomA.MaxVolume;
                if (upperWater > 0.0001f)
                {
                    float spaceBelow = (1f - roomB.FloodRatio) * roomB.MaxVolume;
                    float transfer = Mathf.Min(upperWater, spaceBelow, flowSpeed * openRatio * dt);
                    roomA.AddWater(-transfer, roomB);
                    roomB.AddWater(transfer, roomA);
                    if (visualGridB != null) visualGridB.AddWaterAtWorldPos(transform.position, transfer);
                }
            }
        }
    }
}