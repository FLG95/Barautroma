using UnityEngine;

public class WaterDoor : MonoBehaviour
{
    public enum DoorType { Sliding, Rotating }

    [Header("Salles reliées")]
    public SubmarineRoom roomA;
    public SubmarineRoom roomB;

    [Header("État de la porte")]
    public bool isOpen = false;
    public float flowRate = 8f; // m³/s par mètre d'écart de hauteur

    [Header("Seuil de la porte (optionnel)")]
    [Tooltip("Hauteur Y du bas de la porte : l'eau ne passe que si elle dépasse ce niveau")]
    public Transform doorBottomThreshold;

    [Header("Ouverture physique")]
    public DoorType doorType = DoorType.Sliding;
    [Tooltip("L'objet enfant qui bouge (laisser vide pour bouger ce GameObject)")]
    public Transform doorLeaf;
    public float openSpeed = 3f;

    [Tooltip("Déplacement local en mode Sliding (ex: Y = 2.2 pour monter, X = 1.2 pour coulisser sur le côté)")]
    public Vector3 slideOffset = new Vector3(0f, 2.2f, 0f);

    [Tooltip("Rotation locale en mode Rotating (ex: Y = 90 pour une porte battante)")]
    public Vector3 openRotationEuler = new Vector3(0f, 90f, 0f);

    [Header("Ouverture dans le mur")]
    public Vector2 openingSize = new Vector2(1.4f, 2.2f);
    
    private Vector3 closedLocalPos;
    private Quaternion closedLocalRot;
    
    private PlayerMovement currentPlayer;
    private bool wasInteracting = false;
    private void Awake()
    {
        if (doorLeaf == null)
            doorLeaf = transform;

        closedLocalPos = doorLeaf.localPosition;
        closedLocalRot = doorLeaf.localRotation;
    }

    private void Update()
    {
        UpdateDoorMovement();
        UpdateWaterTransfer();
        HandlePlayerInteraction();
    }

    private void UpdateDoorMovement()
    {
        if (doorType == DoorType.Sliding)
        {
            Vector3 targetPos = isOpen ? closedLocalPos + slideOffset : closedLocalPos;
            doorLeaf.localPosition = Vector3.Lerp(doorLeaf.localPosition, targetPos, openSpeed * Time.deltaTime);
        }
        else
        {
            Quaternion targetRot = isOpen
                ? closedLocalRot * Quaternion.Euler(openRotationEuler)
                : closedLocalRot;
            doorLeaf.localRotation = Quaternion.Slerp(doorLeaf.localRotation, targetRot, openSpeed * Time.deltaTime);
        }
    }

    private void UpdateWaterTransfer()
    {
        if (!isOpen || roomA == null || roomB == null) return;

        float waterYA = roomA.currentWater > 0.001f ? roomA.GetWaterWorldY() : roomA.GetEmptyWorldY();
        float waterYB = roomB.currentWater > 0.001f ? roomB.GetWaterWorldY() : roomB.GetEmptyWorldY();

        float thresholdY = doorBottomThreshold != null ? doorBottomThreshold.position.y : float.MinValue;

        if (waterYA <= thresholdY && waterYB <= thresholdY) return;

        float heightDiff = waterYA - waterYB;
        if (Mathf.Abs(heightDiff) < 0.01f) return;

        SubmarineRoom source = heightDiff > 0 ? roomA : roomB;
        SubmarineRoom target = heightDiff > 0 ? roomB : roomA;

        if (source.GetWaterWorldY() <= thresholdY) return;
        if (target.currentWater >= target.volume) return;

        float transfer = Mathf.Abs(heightDiff) * flowRate * Time.deltaTime;
        transfer = Mathf.Min(transfer, source.currentWater, target.volume - target.currentWater);

        source.AddWater(-transfer);
        target.AddWater(transfer);
    }

    [ContextMenu("Ouvrir / Fermer la porte")]
    public void ToggleDoor()
    {
        isOpen = !isOpen;
    }

    public void SetOpen(bool open)
    {
        isOpen = open;
    }
    
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            currentPlayer = other.GetComponent<PlayerMovement>();
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            currentPlayer = null;
            wasInteracting = false;
        }
    }
    
    private void HandlePlayerInteraction()
    {
        if (currentPlayer == null) return;

        bool isInteracting = currentPlayer.GetIsInteracting();

        // Déclenche UNE SEULE fois au moment où l'input passe de false à true
        if (isInteracting && !wasInteracting)
        {
            ToggleDoor();
        }

        wasInteracting = isInteracting;
    }
}