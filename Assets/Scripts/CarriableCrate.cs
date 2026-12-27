using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class CarriableCrate : MonoBehaviour, IInteractable
{
    [Header("Portage")] 
    [SerializeField] private Transform carryTransform;
    [SerializeField] private float pullStrength = 12f;      // Force d'attraction vers la main
    [SerializeField] private float maxFollowSpeed = 10f;    // Vitesse max pour éviter d'écraser les objets
    [SerializeField] private float rotateSpeed = 12f;
    [SerializeField] private float maxDropDistance = 2.5f;  // Si la caisse reste bloquée trop loin, elle tombe

    [Header("Physique pendant le portage")]
    [SerializeField] private float carriedDrag = 10f;
    [SerializeField] private float carriedAngularDrag = 10f;
    
    private Rigidbody _rb;
    private Collider[] _crateColliders;
    private Collider[] _playerColliders;
    private PlayerMovement _carrier;
    private Transform _holdCameraTransform;
    private bool _isCarried;

    private float _defaultDrag;
    private float _defaultAngularDrag;
    private bool _defaultUseGravity;
    private Rigidbody _carrierRb;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _crateColliders = GetComponentsInChildren<Collider>();
        _defaultDrag = _rb.linearDamping;
        _defaultAngularDrag = _rb.angularDamping;
        _defaultUseGravity = _rb.useGravity;
    }

    public string GetInteractText()
    {
        return _isCarried ? "[E] Poser la caisse" : "[E] Porter la caisse";
    }

    public void Interact(PlayerMovement player)
    {
        if (_isCarried)
            Drop();
        else
            PickUp(player);
    }

    private void PickUp(PlayerMovement player)
    {
        Camera mainCam = player.GetMainCamera();
        _carrierRb = player.GetComponent<Rigidbody>();
        if (mainCam == null) return;

        _carrier = player;
        _holdCameraTransform = mainCam.transform;
        _playerColliders = player.GetComponentsInChildren<Collider>();
        _isCarried = true;

        // Reste en physique dynamique : ne poussera jamais le sous-marin comme un objet cinématique
        _rb.isKinematic = false;
        _rb.useGravity = false;
        _rb.linearDamping = carriedDrag;
        _rb.angularDamping = carriedAngularDrag;

        SetIgnorePlayerCollision(true);
    }

    public void Drop()
    {
        if (!_isCarried) return;

        SetIgnorePlayerCollision(false);
        _carrierRb = null;
        _isCarried = false;
        _carrier = null;
        _holdCameraTransform = null;
        _playerColliders = null;

        _rb.useGravity = _defaultUseGravity;
        _rb.linearDamping = _defaultDrag;
        _rb.angularDamping = _defaultAngularDrag;
    }

    private void SetIgnorePlayerCollision(bool ignore)
    {
        if (_playerColliders == null) return;

        foreach (var crateCol in _crateColliders)
        {
            if (crateCol == null) continue;
            foreach (var playerCol in _playerColliders)
            {
                if (playerCol == null) continue;
                Physics.IgnoreCollision(crateCol, playerCol, ignore);
            }
        }
    }

    private void FixedUpdate()
    {
        if (!_isCarried || _holdCameraTransform == null) return;

        if (_carrier != null && (_carrier.GetIsPiloting() || _carrier.GetIsInventoryOpen()))
        {
            Drop();
            return;
        }
        Vector3 targetPos = carryTransform.position;
        Vector3 toTarget = targetPos - _rb.position;

        if (toTarget.magnitude > maxDropDistance)
        {
            Drop();
            return;
        }

        Vector3 carrierVelocity = _carrierRb != null ? _carrierRb.linearVelocity : Vector3.zero;
        Vector3 pullVelocity = Vector3.ClampMagnitude(toTarget * pullStrength, maxFollowSpeed);

        _rb.linearVelocity = carrierVelocity + pullVelocity;

        Quaternion targetRot = Quaternion.Slerp(_rb.rotation, carryTransform.rotation, Time.fixedDeltaTime * rotateSpeed);
        _rb.MoveRotation(targetRot);
    }

    private void OnDisable()
    {
        if (_isCarried)
            Drop();
    }
    
}