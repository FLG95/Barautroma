using UnityEngine;
using UnityEngine.InputSystem;

public class CameraController : MonoBehaviour
{
    [SerializeField] private float sensitivity = 0.15f;

    public Transform orientation;
    public Transform cameraPosition;
    [SerializeField] private Transform playerModel;
    
    private float _xRotation;
    private float _yRotation;
    private bool _isSeatedTilted;
    private Quaternion _seatedSubRotation = Quaternion.identity;
    private float _seatedLocalPitch;
    private float _seatedLocalYaw;

    private PlayerMovement _player;

    public float GetYawRotation() => _yRotation;

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        _player = GetComponent<PlayerMovement>();
    }

    public void OnLook(InputAction.CallbackContext context)
    {
        if (_player != null && _player.GetIsPiloting()) return;
        
        Vector2 input = context.ReadValue<Vector2>();

        _yRotation += input.x * sensitivity * 0.2f;
        _xRotation -= input.y * sensitivity * 0.2f;
        _xRotation = Mathf.Clamp(_xRotation, -90f, 90f);

        ApplyRotations();
    }

    public void AddExternalYaw(float yawDelta)
    {
        if (_isSeatedTilted) return;
        _yRotation += yawDelta;
        ApplyRotations();
    }

    /// Mode assis : incline TOUT le visuel du joueur + la caméra avec le sous-marin.
    public void SetSeatedInSubmarine(Quaternion subWorldRotation, float localPitch, float localYaw)
    {
        _isSeatedTilted = true;
        _seatedSubRotation = subWorldRotation;
        _seatedLocalPitch = Mathf.Clamp(localPitch, -90f, 90f);
        _seatedLocalYaw = localYaw;

        ApplyRotations();
    }

    /// Quitte le siège : redresse le joueur à la verticale du monde en gardant son cap horizontal.
    public void ExitSeatedMode()
    {
        // 1. Capture la direction horizontale monde EXACTE avant de redresser le corps
        Vector3 worldForward = cameraPosition.forward;
        Vector3 flatForward = Vector3.ProjectOnPlane(worldForward, Vector3.up);

        float targetWorldYaw = _yRotation;
        if (flatForward.sqrMagnitude > 0.0001f)
        {
            targetWorldYaw = Mathf.Atan2(flatForward.x, flatForward.z) * Mathf.Rad2Deg;
        }

        // 2. Utilise DeltaAngle pour garder une continuité propre (jamais de saut de 360°)
        _yRotation = targetWorldYaw;

        float horizDist = new Vector2(worldForward.x, worldForward.z).magnitude;
        float worldPitch = -Mathf.Atan2(worldForward.y, horizDist) * Mathf.Rad2Deg;
        _xRotation = Mathf.Clamp(worldPitch, -90f, 90f);

        _isSeatedTilted = false;
        _seatedSubRotation = Quaternion.identity;

        ApplyRotations();
    }

    private void ApplyRotations()
    {
        if (_isSeatedTilted)
        {
            // 1. Tout le corps du joueur s'incline exactement comme le sous-marin
            Quaternion seatedBodyRot = _seatedSubRotation * Quaternion.Euler(0f, _seatedLocalYaw, 0f);
            if (playerModel != null && playerModel != transform)
                playerModel.rotation = seatedBodyRot;

            if (orientation != null)
                orientation.rotation = seatedBodyRot;

            // 2. Comme cameraPosition est enfant de playerModel, elle suit automatiquement la tête inclinée :
            // il ne reste plus qu'à appliquer l'angle vertical vers l'écran en localRotation !
            cameraPosition.localRotation = Quaternion.Euler(_seatedLocalPitch, 0f, 0f);
            return;
        }

        // Mode debout : playerModel et orientation sont droits, cameraPosition tourne sur X (pitch) en local
        Quaternion yawRot = Quaternion.Euler(0f, _yRotation, 0f);
        Quaternion pitchRot = Quaternion.Euler(_xRotation, 0f, 0f);

        if (orientation != null)
            orientation.localRotation = yawRot;

        if (playerModel != null && playerModel != transform)
            playerModel.localRotation = yawRot;

        cameraPosition.localRotation = pitchRot;
    }
    
    
}