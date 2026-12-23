using UnityEngine;

public class WaterDoor : MonoBehaviour
{
    public enum DoorType { Sliding, Rotating }

    [Header("Référence simulation")]
    public SubmarineWaterGrid waterGrid;
    public Vector2 openingSize = new Vector2(1.4f, 2.2f);
    public float doorThickness = 0.35f;

    [Header("État")]
    public bool isOpen = false;

    [Header("Animation physique")]
    public DoorType doorType = DoorType.Sliding;
    public Transform doorLeaf;
    public float openSpeed = 3f;
    public Vector3 slideOffset = new Vector3(0f, 2.2f, 0f);
    public Vector3 openRotationEuler = new Vector3(0f, 90f, 0f);
    
    [Header("Tolérance fermeture")]
    public float closePositionEpsilon = 0.1f; // En mètres (pour Sliding)
    public float closeAngleEpsilon = 1.5f;     // En degrés (pour Rotating)

    [Header("Animation")]
    public float animationDuration = 0.6f; // Durée EXACTE en secondes pour ouvrir/fermer
    private float _animProgress = 0f;      // 0 = fermé, 1 = ouvert
    
    private bool _lastGridOpenState;
    private Vector3 _closedLocalPos;
    private Quaternion _closedLocalRot;
    private bool _lastOpenState;

    private PlayerMovement _currentPlayer;
    private bool _wasInteracting;

    
    
    private void Awake()
    {
        if (doorLeaf == null) doorLeaf = transform;
        _closedLocalPos = doorLeaf.localPosition;
        _closedLocalRot = doorLeaf.localRotation;

        var manager = GetComponentInParent<SubmarineBuilderManager>();
        if (manager != null)
            waterGrid = manager.GetWaterGridAtWorldPos(transform.position);
    }

    private void Start()
    {
        _lastGridOpenState = IsPhysicallyOpen();
        SyncDoorWithGrid(_lastGridOpenState);
        
        _animProgress = isOpen ? 1f : 0f;
    }

    private void Update()
    {
        UpdateDoorMovement();
        HandlePlayerInteraction();

        bool physicallyOpen = IsPhysicallyOpen();
        if (physicallyOpen != _lastGridOpenState)
        {
            _lastGridOpenState = physicallyOpen;
            SyncDoorWithGrid(physicallyOpen);
        }
        if (!isOpen && IsPhysicallyOpen())
        {
            float dist = doorType == DoorType.Sliding
                ? Vector3.Distance(doorLeaf.localPosition, _closedLocalPos)
                : Quaternion.Angle(doorLeaf.localRotation, _closedLocalRot);
            Debug.Log($"[WaterDoor] Fermeture en cours, reste: {dist:F3}");
        }
    }

    private bool IsPhysicallyOpen()
    {
        return _animProgress > 0f; // 0f pile = fermée à 100%, les carrés rouges apparaissent à la frame exacte !
    }
    
    private void SyncDoorWithGrid(bool gridIsOpen)
    {
        if (waterGrid != null)
            waterGrid.SetDoorState(transform, openingSize, doorThickness, gridIsOpen);
    }

    private void UpdateDoorMovement()
    {
        float target = isOpen ? 1f : 0f;
        float step = Time.deltaTime / Mathf.Max(0.05f, animationDuration);
        _animProgress = Mathf.MoveTowards(_animProgress, target, step);

        // Courbe douce en S (accélère au départ, freine proprement à l'arrivée, SANS jamais traîner)
        float smoothT = Mathf.SmoothStep(0f, 1f, _animProgress);

        if (doorType == DoorType.Sliding)
        {
            doorLeaf.localPosition = Vector3.Lerp(_closedLocalPos, _closedLocalPos + slideOffset, smoothT);
        }
        else
        {
            Quaternion openRot = _closedLocalRot * Quaternion.Euler(openRotationEuler);
            doorLeaf.localRotation = Quaternion.Slerp(_closedLocalRot, openRot, smoothT);
        }
    }
    
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
            _currentPlayer = other.GetComponent<PlayerMovement>();
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            _currentPlayer = null;
            _wasInteracting = false;
        }
    }

    private void HandlePlayerInteraction()
    {
        if (_currentPlayer == null) return;
        bool isInteracting = _currentPlayer.GetIsInteracting();
        if (isInteracting && !_wasInteracting)
            ToggleDoor();
        _wasInteracting = isInteracting;
    }

    [ContextMenu("Ouvrir / Fermer la porte")]
    public void ToggleDoor() => isOpen = !isOpen;
    public void SetOpen(bool open) => isOpen = open;
}