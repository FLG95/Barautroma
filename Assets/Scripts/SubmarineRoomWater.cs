using System.Collections.Generic;
using UnityEngine;

public class SubmarineRoomWater : MonoBehaviour
{
    [Header("Dimensions locales de la salle")]
    public Vector3 roomSize = new Vector3(4f, 3f, 4f);

    [Header("Pompe")]
    [HideInInspector] public bool pumpActive = false;
    [HideInInspector] public float pumpRateM3s = 2f;

    [Header("Référence de la grille (source de vérité unique)")]
    public SubmarineWaterGrid visualGrid;

    [HideInInspector] public List<WaterGap> connectedGaps = new List<WaterGap>();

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

    public void AddWater(float volumeDelta, SubmarineRoomWater ignoreSource = null)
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

    private void FixedUpdate()
    {
        if (pumpActive && Grid != null && WaterVolume > 0f)
        {
            Grid.RemoveWaterVolume(pumpRateM3s * Time.fixedDeltaTime);
        }
    }
}