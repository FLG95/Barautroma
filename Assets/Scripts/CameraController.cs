using UnityEngine;
using UnityEngine.InputSystem;

public class CameraController : MonoBehaviour
{
    [SerializeField] private float sensitivity = 0.15f;

    public Transform orientation;
    public Transform cameraPosition;
    [SerializeField] private Transform playerModel; // Glisse PlayerObject (ou un parent visuel) ici

    private float _xRotation;
    private float _yRotation;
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
        _yRotation += yawDelta;
        ApplyRotations();
    }

    public void SetLookAngles(float pitchX, float yawY)
    {
        _xRotation = Mathf.Clamp(pitchX, -90f, 90f);
        _yRotation = yawY;
        ApplyRotations();
    }

    private void ApplyRotations()
    {
        // CameraPos ne tourne que sur X (haut/bas)
        cameraPosition.localRotation = Quaternion.Euler(_xRotation, 0f, 0f);

        // Orientation et le modèle 3D du joueur tournent sur Y (sans toucher au Rigidbody !)
        Quaternion yawRot = Quaternion.Euler(0f, _yRotation, 0f);
       
        orientation.localRotation = yawRot;
        playerModel.localRotation = yawRot;
    }

    public void SyncRotationWithCurrentTransform()
    {
        float pitch = cameraPosition.localEulerAngles.x;
        if (pitch > 180f) pitch -= 360f;
        _xRotation = Mathf.Clamp(pitch, -90f, 90f);
        ApplyRotations();
    }
}