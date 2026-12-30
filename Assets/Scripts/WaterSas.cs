using UnityEngine;

public class WaterSas : MonoBehaviour, IInteractable
{
    [Header("Animation physique")]
    [SerializeField] private DoorType doorType = DoorType.Sliding;
    [SerializeField] private Transform visual;
    [SerializeField] private Vector3 openRotationEuler = new (0f, 90f, 0f);
    [SerializeField] private float animationDuration = 0.6f;
    [SerializeField, Range(0f, 0.3f)] private float openHeightRatio = 0.05f;

    private SubmarineWaterGrid _lowerGrid;
    private float _animProgress;
    private Vector3 _closedLocalPos;
    private Quaternion _closedLocalRot;
    private Vector3 _closedLocalScale;
    private Vector2 _openingSize;
    private bool _isOpen;
    private bool _lastPhysicallyOpen;
    private WaterGap _gap;
    
    private PlayerMovement _currentPlayer;
    private bool _wasInteracting;
    private enum DoorType { Sliding, Rotating }

    private void Awake()
    {
        _closedLocalPos = visual.localPosition;
        _closedLocalRot = visual.localRotation;
        _closedLocalScale = visual.localScale;

        var manager = GetComponentInParent<SubmarineBuilderManager>();
        if (manager != null)
            _lowerGrid = manager.GetWaterGridAtWorldPos(transform.position + Vector3.down * 0.5f);
        
        _gap = GetComponent<WaterGap>();
    }

    private void Start()
    {
        Transform v = visual != null ? visual : transform.parent.Find("Visual");
        _openingSize = new Vector2(v.localScale.x, v.localScale.z);
        _animProgress = _isOpen ? 1f : 0f;

        _lastPhysicallyOpen = IsPhysicallyOpen();
        if (_lowerGrid != null)
            _lowerGrid.SetSasState(transform, _openingSize, _lastPhysicallyOpen);
    }

    private void Update()
    {
        UpdateDoorMovement();

        bool physicallyOpen = IsPhysicallyOpen();
        if (physicallyOpen != _lastPhysicallyOpen)
        {
            _lastPhysicallyOpen = physicallyOpen;
            if (_lowerGrid != null)
                _lowerGrid.SetSasState(transform, _openingSize, physicallyOpen);
        }
        
        if (_gap != null)
            _gap.openRatio = Mathf.SmoothStep(0f, 1f, _animProgress);
    }

    private bool IsPhysicallyOpen() => _animProgress > 0f;

    private void UpdateDoorMovement()
    {
        float target = _isOpen ? 1f : 0f;
        float step = Time.deltaTime / Mathf.Max(0.05f, animationDuration);
        _animProgress = Mathf.MoveTowards(_animProgress, target, step);
        float smoothT = Mathf.SmoothStep(0f, 1f, _animProgress);

        if (doorType == DoorType.Sliding)
        {
            float minScaleZ = _closedLocalScale.z * openHeightRatio;
            float scaleZ = Mathf.Lerp(_closedLocalScale.z, minScaleZ, smoothT);
            visual.localScale = new Vector3(_closedLocalScale.x, _closedLocalScale.y, scaleZ);
            float zOffset = (_closedLocalScale.z - scaleZ) * 0.5f;
            visual.localPosition = _closedLocalPos + new Vector3(0f, 0f, zOffset);
        }
        else
        {
            Quaternion openRot = _closedLocalRot * Quaternion.Euler(openRotationEuler);
            visual.localRotation = Quaternion.Slerp(_closedLocalRot, openRot, smoothT);
        }
    }
    
    
    public Vector2 GetOpeningSize()
    {
        Transform target = visual != null ? visual : transform.parent.Find("Visual");
        return new Vector2(target.localScale.x, target.localScale.z);
    }
    
    public void SetOpeningSize(Vector2 size, float thickness)
    {
        Transform target = visual != null ? visual : transform.Find("Visual");
        if (target == null) return;

        target.localScale = new Vector3(size.x, thickness, size.y);
        target.localPosition = Vector3.zero;
        _closedLocalScale = target.localScale;
        _closedLocalPos = target.localPosition;
        _openingSize = size;
    }

    [ContextMenu("Ouvrir / Fermer la porte")]
    public void ToggleDoor() => _isOpen = !_isOpen;
    public void SetOpen(bool open) => _isOpen = open;
    
    public void Interact(PlayerMovement player)
    {
        ToggleDoor();
        
    }

    public string GetInteractText()
    {
        return _isOpen ? "Fermer la porte" : "Ouvrir la porte";
        
    }
}