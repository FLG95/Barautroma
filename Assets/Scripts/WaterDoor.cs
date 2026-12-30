using UnityEngine;

public class WaterDoor : MonoBehaviour, IInteractable
{
    public enum DoorType { Sliding, Rotating }

    [Header("Animation physique")]
    [SerializeField] private DoorType doorType = DoorType.Sliding;
    [SerializeField] private Transform visual;
    [SerializeField] private Vector3 openRotationEuler = new(0f, 90f, 0f);
    [SerializeField] private float animationDuration = 0.6f;
    [SerializeField, Range(0f, 0.3f)] private float openHeightRatio = 0.05f;

    // Détecté automatiquement : true = Sas horizontal, false = Porte verticale
    public bool IsSas { get; private set; }

    private SubmarineWaterGrid _waterGrid;
    private WaterGap _gap;

    private float _animProgress;
    private bool _isOpen;
    private bool _lastGridOpenState;

    private Vector3 _closedLocalPos;
    private Quaternion _closedLocalRot;
    private Vector3 _closedLocalScale;
    private Vector2 _openingSize;
    private float _thickness;

    private Transform VisualTransform => visual != null ? visual : transform.Find("Visual");

    private void Awake()
    {
        Transform v = VisualTransform;
        if (v != null)
        {
            _closedLocalPos = v.localPosition;
            _closedLocalRot = v.localRotation;
            _closedLocalScale = v.localScale;
            DetectOrientationAndSize(v);
        }

        var manager = GetComponentInParent<SubmarineBuilderManager>();
        if (manager != null)
        {
            // Un sas cible la grille de l'étage INFÉRIEUR, une porte cible sa propre grille
            Vector3 probePos = IsSas ? transform.position + Vector3.down * 0.5f : transform.position;
            _waterGrid = manager.GetWaterGridAtWorldPos(probePos);
        }

        _gap = GetComponent<WaterGap>();
        if (_gap != null)
            _gap.openRatio = _isOpen ? 1f : 0f;
    }

    private void Start()
    {
        _animProgress = _isOpen ? 1f : 0f;
        _lastGridOpenState = IsPhysicallyOpen();
        SyncWithGrid(_lastGridOpenState);
    }

    private void Update()
    {
        UpdateDoorMovement();

        bool physicallyOpen = IsPhysicallyOpen();
        if (physicallyOpen != _lastGridOpenState)
        {
            _lastGridOpenState = physicallyOpen;
            SyncWithGrid(physicallyOpen);
        }

        if (_gap != null)
            _gap.openRatio = Mathf.SmoothStep(0f, 1f, _animProgress);
    }

    private void DetectOrientationAndSize(Transform v)
    {
        Vector3 s = v.localScale;
        // Si l'axe le plus fin est Y, c'est un sas horizontal (sol/plafond)
        IsSas = (s.y < s.x && s.y < s.z);

        if (IsSas)
        {
            _openingSize = new Vector2(s.x, s.z);
            _thickness = s.y;
        }
        else
        {
            _openingSize = new Vector2(s.x, s.y);
            _thickness = s.z;
        }
    }

    private bool IsPhysicallyOpen() => _animProgress > 0f;

    private void SyncWithGrid(bool isOpen)
    {
        if (_waterGrid == null) return;

        if (IsSas)
            _waterGrid.SetSasState(transform, _openingSize, isOpen);
        else
            _waterGrid.SetDoorState(transform, _openingSize, _thickness, isOpen);
    }

    private void UpdateDoorMovement()
    {
        Transform v = VisualTransform;
        if (v == null) return;

        float target = _isOpen ? 1f : 0f;
        float step = Time.deltaTime / Mathf.Max(0.05f, animationDuration);
        _animProgress = Mathf.MoveTowards(_animProgress, target, step);
        float smoothT = Mathf.SmoothStep(0f, 1f, _animProgress);

        if (doorType == DoorType.Sliding)
        {
            if (IsSas)
            {
                float minScaleZ = _closedLocalScale.z * openHeightRatio;
                float scaleZ = Mathf.Lerp(_closedLocalScale.z, minScaleZ, smoothT);
                v.localScale = new Vector3(_closedLocalScale.x, _closedLocalScale.y, scaleZ);
                float zOffset = (_closedLocalScale.z - scaleZ) * 0.5f;
                v.localPosition = _closedLocalPos + new Vector3(0f, 0f, zOffset);
            }
            else
            {
                float minScaleY = _closedLocalScale.y * openHeightRatio;
                float scaleY = Mathf.Lerp(_closedLocalScale.y, minScaleY, smoothT);
                v.localScale = new Vector3(_closedLocalScale.x, scaleY, _closedLocalScale.z);
                float yOffset = (_closedLocalScale.y - scaleY) * 0.5f;
                v.localPosition = _closedLocalPos + new Vector3(0f, yOffset, 0f);
            }
        }
        else
        {
            Quaternion openRot = _closedLocalRot * Quaternion.Euler(openRotationEuler);
            v.localRotation = Quaternion.Slerp(_closedLocalRot, openRot, smoothT);
        }
    }

    // --- API pour SubmarineRoomBuilder ---

    public Vector2 GetOpeningSize()
    {
        Transform v = VisualTransform;
        if (v != null) DetectOrientationAndSize(v);
        return _openingSize;
    }

    public void SetOpeningSize(Vector2 size, float thickness, bool isSas = false)
    {
        Transform v = VisualTransform;
        if (v == null) return;

        IsSas = isSas;
        _openingSize = size;
        _thickness = thickness;

        // Force la taille exacte sur le visuel
        v.localScale = isSas
            ? new Vector3(size.x, thickness, size.y)
            : new Vector3(size.x, size.y, thickness);

        v.localPosition = Vector3.zero;
        _closedLocalScale = v.localScale;
        _closedLocalPos = v.localPosition;

        // Si le BoxCollider est sur la racine au lieu d'être sur Visual, on le met à jour aussi
        if (TryGetComponent<BoxCollider>(out var rootCol))
        {
            rootCol.center = Vector3.zero;
            rootCol.size = v.localScale;
        }
    }

    public void ToggleDoor() => _isOpen = !_isOpen;
    public void SetOpen(bool open) => _isOpen = open;
    public void Interact(PlayerMovement player) => ToggleDoor();
    public string GetInteractText() => IsSas
        ? (_isOpen ? "Fermer le sas" : "Ouvrir le sas")
        : (_isOpen ? "Fermer la porte" : "Ouvrir la porte");
}