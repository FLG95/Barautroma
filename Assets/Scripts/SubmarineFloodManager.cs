using UnityEngine;

public class SubmarineFloodManager : MonoBehaviour
{
    private void FixedUpdate()
    {
        if (!Application.isPlaying) return;

        float dt = Time.fixedDeltaTime;
        SubmarineRoom[] allRooms = GetComponentsInChildren<SubmarineRoom>();

        foreach (var room in allRooms)
        {
            if (room.Grid == null) continue;

            float totalRoomLeak = 0f;

            foreach (var hull in room.hullSegments)
            {
                if (hull == null || !hull.IsLeaking) continue;

                float depth = Mathf.Max(0f, -hull.transform.position.y);
                float leakRate = hull.GetEffectiveLeakRate(depth);
                totalRoomLeak += leakRate;

                float addedVol = leakRate * dt;
                room.Grid.AddWaterVolumeAtWorldPos(hull.transform.position, addedVol);
            }

            // Met à jour la pression : repasse automatiquement à 0 quand toutes les brèches sont colmatées
            room.directOceanInflow = totalRoomLeak;
        }
    }
}