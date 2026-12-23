using UnityEngine;

public class WaterDoor : MonoBehaviour
{
    public enum DoorType { Sliding, Rotating }
    
    [SerializeField]
    private Transform submarineRoot;
    
    [Header("Salles reliées")]
    public SubmarineRoom roomA;
    public SubmarineRoom roomB;

    [Header("État de la porte")]
    public bool isOpen = false;
    public float flowRate = 10f; // m³/s par mètre d'écart de hauteur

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

    private void LateUpdate()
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

        // Utilise la racine du sous-marin comme repère commun (indépendant du tangage)
        Transform refSpace = submarineRoot != null ? submarineRoot : transform.root;

        float minA = roomA.GetEmptyLocalYIn(refSpace);
        float maxA = roomA.GetMaxLocalYIn(refSpace);
        float heightA = Mathf.Max(0.001f, maxA - minA);
        float areaA = roomA.volume / heightA;

        float minB = roomB.GetEmptyLocalYIn(refSpace);
        float maxB = roomB.GetMaxLocalYIn(refSpace);
        float heightB = Mathf.Max(0.001f, maxB - minB);
        float areaB = roomB.volume / heightB;

        float thresholdY = doorBottomThreshold != null
            ? refSpace.InverseTransformPoint(doorBottomThreshold.position).y
            : float.MinValue;

        float waterYA = roomA.currentWater > 0.001f ? roomA.GetWaterLocalYIn(refSpace) : minA;
        float waterYB = roomB.currentWater > 0.001f ? roomB.GetWaterLocalYIn(refSpace) : minB;

        if (waterYA <= thresholdY && waterYB <= thresholdY) return;

        float totalVolume = roomA.currentWater + roomB.currentWater;
        float low = Mathf.Min(minA, minB);
        float high = Mathf.Max(maxA, maxB);

        for (int i = 0; i < 16; i++)
        {
            float mid = (low + high) * 0.5f;
            float volAtMid =
                Mathf.Clamp(mid - minA, 0f, heightA) * areaA +
                Mathf.Clamp(mid - minB, 0f, heightB) * areaB;

            if (volAtMid < totalVolume)
                low = mid;
            else
                high = mid;
        }

        float targetY = (low + high) * 0.5f;
        float targetWaterA = Mathf.Clamp(targetY - minA, 0f, heightA) * areaA;
        float targetWaterB = Mathf.Clamp(targetY - minB, 0f, heightB) * areaB;

        float maxStep = flowRate * Time.deltaTime;
        roomA.currentWater = Mathf.MoveTowards(roomA.currentWater, targetWaterA, maxStep);
        roomB.currentWater = Mathf.MoveTowards(roomB.currentWater, targetWaterB, maxStep);
        
        roomA.ApplyWaterVisual();
        roomB.ApplyWaterVisual();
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