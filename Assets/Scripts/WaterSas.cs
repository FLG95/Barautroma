using UnityEngine;

public class WaterSas : MonoBehaviour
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
    
    [Header("Physique de l'écoulement (Torricelli)")]
    [SerializeField, Range(0.3f, 0.9f)] private float dischargeCoefficient = 0.62f; // Coefficient d'orifice rectangulaire
    [SerializeField] private float oceanWaterHeight = 5f; // Profondeur / pression de l'océan au-dessus du sas si extérieur

    private SubmarineWaterGrid _upperGrid;
    private SubmarineWaterGrid _lowerGrid;
    
    private float _animProgress; // 0 = fermé, 1 = ouvert
    
    private Vector3 _closedLocalPos;
    private Quaternion _closedLocalRot;
    private Vector3 _closedLocalScale;
    private bool _lastOpenState;

    private PlayerMovement _currentPlayer;
    private bool _wasInteracting;
    private Vector2 _openingSize;
    private bool _isOpen;
    private enum DoorType { Sliding, Rotating }
    
    public Vector2 GetOpeningSize()
    {
        Transform target = visual != null ? visual : transform.parent.Find("Visual");
        return new Vector2(target.localScale.x, target.localScale.z);
    }
    
    private void Awake()
    {
        _closedLocalPos = visual.localPosition;
        _closedLocalRot = visual.localRotation;
        _closedLocalScale = visual.localScale;

        var manager = GetComponentInParent<SubmarineBuilderManager>();
        if (manager != null)
        {
            _upperGrid = manager.GetWaterGridAtWorldPos(transform.position + Vector3.up * 0.5f);
            _lowerGrid = manager.GetWaterGridAtWorldPos(transform.position + Vector3.down * 0.5f);

            // Évite de lier deux fois la même grille si le sas donne sur l'extérieur
            if (_upperGrid == _lowerGrid)
                _upperGrid = null;
        }
    }

    private void Start()
    {
        Transform Visual = transform.parent.Find("Visual");
        _openingSize.x = Visual.localScale.x;
        _openingSize.y = Visual.localScale.z;

        _animProgress = _isOpen ? 1f : 0f;
    }

    private void Update()
    {
        UpdateDoorMovement();
        HandlePlayerInteraction();
        
        if (!_isOpen && IsPhysicallyOpen())
        {
            float dist = doorType == DoorType.Sliding
                ? Vector3.Distance(visual.localPosition, _closedLocalPos)
                : Quaternion.Angle(visual.localRotation, _closedLocalRot);
        }
    }
    
    private void FixedUpdate()
    {
        if (!IsPhysicallyOpen()) return;

        float dt = Time.fixedDeltaTime;
        float openFactor = Mathf.SmoothStep(0f, 1f, _animProgress);

        // Aire réelle de l'ouverture (largeur X * longueur Z ouverte)
        float openArea = _openingSize.x * _openingSize.y * openFactor;
        if (openArea <= 0.0001f) return;

        const float g = 9.81f;

        // Cas 1 : Sas entre deux étages du sous-marin
        if (_upperGrid != null && _lowerGrid != null)
        {
            float hUpper = _upperGrid.GetWaterHeightAtWorldPos(transform.position);
            if (hUpper <= 0.001f) return;

            // Débit volumique (m³/s) selon Torricelli : Q = Cd * A * sqrt(2 * g * h)
            float flowRateM3s = dischargeCoefficient * openArea * Mathf.Sqrt(2f * g * hUpper);
            float volumeToTransfer = flowRateM3s * dt;

            // Conversion volume (m³) -> hauteur de cellule (m)
            float upperCellArea = _upperGrid.cellSize * _upperGrid.cellSize;
            float lowerCellArea = _lowerGrid.cellSize * _lowerGrid.cellSize;

            // Empêche de retirer plus d'eau qu'il n'y en a dans la cellule du dessus
            float deltaHeightUpper = Mathf.Min(hUpper, volumeToTransfer / upperCellArea);
            float actualVolume = deltaHeightUpper * upperCellArea;
            float deltaHeightLower = actualVolume / lowerCellArea;

            _upperGrid.AddWaterAtWorldPos(transform.position, -deltaHeightUpper);
            _lowerGrid.AddWaterAtWorldPos(transform.position, deltaHeightLower);
        }
        // Cas 2 : Sas extérieur ouvert vers l'océan
        else if (_lowerGrid != null && _upperGrid == null)
        {
            float flowRateM3s = dischargeCoefficient * openArea * Mathf.Sqrt(2f * g * oceanWaterHeight);
            float volumeToTransfer = flowRateM3s * dt;

            float lowerCellArea = _lowerGrid.cellSize * _lowerGrid.cellSize;
            float deltaHeightLower = volumeToTransfer / lowerCellArea;

            _lowerGrid.AddWaterAtWorldPos(transform.position, deltaHeightLower);
        }
    }

    private bool IsPhysicallyOpen()
    {
        return _animProgress > 0f; // 0f pile = fermée à 100%, les carrés rouges apparaissent à la frame exacte !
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
            float minScaleZ = _closedLocalScale.z * openHeightRatio;
            float scaleZ = Mathf.Lerp(_closedLocalScale.z, minScaleZ, smoothT);
            visual.localScale = new Vector3(_closedLocalScale.x, _closedLocalScale.y, scaleZ);

            // Décale le centre de la moitié de la longueur perdue pour garder un bord fixe
            float zOffset = (_closedLocalScale.z - scaleZ) * 0.5f;
            visual.localPosition = _closedLocalPos + new Vector3(0f, 0f, zOffset);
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