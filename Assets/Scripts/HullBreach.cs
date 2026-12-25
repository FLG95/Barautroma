using UnityEngine;

public class HullBreach : MonoBehaviour
{
    public SubmarineWaterGrid waterGrid;
    
    private SubmarineRoom targetRoom;
    private bool isClosed = false;
    private float initialEmissionRate;
    private float initialStartSpeed;
    private float initialVolume;

    
    private void Start()
    {
        if (waterGrid == null)
        {
            var manager = GetComponentInParent<SubmarineBuilderManager>();
            if (manager != null)
                waterGrid = manager.GetComponentInChildren<SubmarineWaterGrid>();
        }
    }

    private void OnDestroy()
    {
        if (targetRoom != null)
            targetRoom.activeBreaches.Remove(this);
    }
}