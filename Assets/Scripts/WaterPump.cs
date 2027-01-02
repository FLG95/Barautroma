using UnityEngine;

public class WaterPump : MonoBehaviour, IInteractable
{
    [Header("Liens")] public SubmarineRoom room;

    [Header("Paramètres de pompage")] public bool isActive;
    public float pumpPower = 2f; // m³/s

    private InventoryUIManager _uiManager;

    private void Awake()
    {
        if (room == null)
            room = GetComponentInParent<SubmarineRoom>();
        
    }

    private void FixedUpdate()
    {
        if (!isActive || room == null || room.Grid == null) return;

        if (room.WaterVolume > 0f)
        {
            float dt = Time.fixedDeltaTime;
            float targetVol = pumpPower * dt;
            float halfCell = room.Grid.cellSize * 0.5f;

            Vector3[] pumpOffsets = new[]
            {
                new Vector3(-halfCell, 0f, -halfCell),
                new Vector3(halfCell, 0f, -halfCell),
                new Vector3(-halfCell, 0f, halfCell),
                new Vector3(halfCell, 0f, halfCell)
            };

            float volPerCell = targetVol / pumpOffsets.Length;
            float totalRemoved = 0f;

            foreach (Vector3 offset in pumpOffsets)
            {
                totalRemoved += room.Grid.RemoveWaterVolumeAtWorldPos(
                    transform.position + transform.TransformDirection(offset),
                    volPerCell
                );
            }

            // Passe bonus : si une cellule était vide, récupère le reste sur les autres
            float remaining = targetVol - totalRemoved;
            if (remaining > 0.0001f)
            {
                foreach (Vector3 offset in pumpOffsets)
                {
                    if (remaining <= 0.0001f) break;
                    remaining -= room.Grid.RemoveWaterVolumeAtWorldPos(
                        transform.position + transform.TransformDirection(offset),
                        remaining
                    );
                }
            }
        }
    }

    public void SetActive(bool active)
    {
        isActive = active;
    }
    
    public void Interact(PlayerMovement player)
    {
        SetActive(!isActive);
    }

    public string GetInteractText()
    {
        return isActive ? "Eteindre" : "Allumer";
    }
    
}