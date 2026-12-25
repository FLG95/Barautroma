using UnityEngine;

public class WaterDoor : MonoBehaviour
{
    private SubmarineWaterGrid waterGrid;
    
    [Header("Animation physique")]
    [SerializeField] private DoorType doorType = DoorType.Sliding;
    [SerializeField] private Transform visual;
    [SerializeField] private float openSpeed = 3f;
    [SerializeField] private Vector3 openRotationEuler = new (0f, 90f, 0f);
    
    [Header("Tolérance fermeture")]
    [SerializeField] private float closePositionEpsilon = 0.1f; // En mètres (pour Sliding)
    [SerializeField] private float closeAngleEpsilon = 1.5f;     // En degrés (pour Rotating)

    [Header("Animation")]
    [SerializeField] private float animationDuration = 0.6f; // Durée EXACTE en secondes pour ouvrir/fermer
    [SerializeField, Range(0f, 0.3f)] private float openHeightRatio = 0.05f; // 5% de la hauteur reste visible
    
    private float _animProgress; // 0 = fermé, 1 = ouvert
    
    private bool _lastGridOpenState;
    private Vector3 _closedLocalPos;
    private Quaternion _closedLocalRot;
    private Vector3 _closedLocalScale;
    private bool _lastOpenState;

    private PlayerMovement _currentPlayer;
    private bool _wasInteracting;
    private Vector2 _openingSize;
    private float _doorThickness;
    private bool _isOpen;
    private WaterGap _gap;
    private enum DoorType { Sliding, Rotating }
    
    public Vector2 GetOpeningSize()
    {
        Transform Visual = transform.parent.Find("Visual").GetComponent<Transform>();
        return new Vector2(Visual.localScale.x, Visual.localScale.y);
    }
    
    private void Awake()
    {
        _closedLocalPos = visual.localPosition;
        _closedLocalRot = visual.localRotation;
        _closedLocalScale = visual.localScale;

        var manager = GetComponentInParent<SubmarineBuilderManager>();
        if (manager != null)
            waterGrid = manager.GetWaterGridAtWorldPos(transform.position);
        
        _gap = GetComponent<WaterGap>();
    }

    private void Start()
    {
        Transform Visual = transform.parent.Find("Visual").GetComponent<Transform>();
        _openingSize.x = Visual.localScale.x;
        _openingSize.y = Visual.localScale.y;
        _doorThickness = Visual.localScale.z;
        
        _animProgress = _isOpen ? 1f : 0f;
        _lastGridOpenState = IsPhysicallyOpen();
        SyncDoorWithGrid(_lastGridOpenState);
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
        if (!_isOpen && IsPhysicallyOpen())
        {
            float dist = doorType == DoorType.Sliding
                ? Vector3.Distance(visual.localPosition, _closedLocalPos)
                : Quaternion.Angle(visual.localRotation, _closedLocalRot);
        }
        
        if (_gap != null)
            _gap.openRatio = Mathf.SmoothStep(0f, 1f, _animProgress);
    }

    private bool IsPhysicallyOpen()
    {
        return _animProgress > 0f; // 0f pile = fermée à 100%, les carrés rouges apparaissent à la frame exacte !
    }
    
    private void SyncDoorWithGrid(bool gridIsOpen)
    {
        if (waterGrid != null)
            waterGrid.SetDoorState(transform, _openingSize, _doorThickness, gridIsOpen);
    }

    private void UpdateDoorMovement()
    {
        float target = _isOpen ? 1f : 0f;
        float step = Time.deltaTime / Mathf.Max(0.05f, animationDuration);
        _animProgress = Mathf.MoveTowards(_animProgress, target, step);

        // Courbe douce en S (accélère au départ, freine proprement à l'arrivée, SANS jamais traîner)
        float smoothT = Mathf.SmoothStep(0f, 1f, _animProgress);

        if (doorType == DoorType.Sliding)
        {
            float minScaleY = _closedLocalScale.y * openHeightRatio;
            float scaleY = Mathf.Lerp(_closedLocalScale.y, minScaleY, smoothT);
            visual.localScale = new Vector3(_closedLocalScale.x, scaleY, _closedLocalScale.z);

            // Remonte le centre de la moitié de la hauteur perdue pour garder le haut collé au plafond
            float yOffset = (_closedLocalScale.y - scaleY) * 0.5f;
            visual.localPosition = _closedLocalPos + new Vector3(0f, yOffset, 0f);    
        }
        else
        {
            Quaternion openRot = _closedLocalRot * Quaternion.Euler(openRotationEuler);
            visual.localRotation = Quaternion.Slerp(_closedLocalRot, openRot, smoothT);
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
    public void ToggleDoor() => _isOpen = !_isOpen;
    public void SetOpen(bool open) => _isOpen = open;
}