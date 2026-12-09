using UnityEngine;
using UnityEngine.InputSystem;

public class CameraController : MonoBehaviour
{
    [SerializeField]
    private float sensitivity;

    public Transform orientation;
    public Transform cameraPosition;

    private float _xRotation;
    private float _yRotation;
    private PlayerMovement player;
    
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        player = GetComponent<PlayerMovement>();
    }
    

    public void OnLook(InputAction.CallbackContext context)
    {
        if (player.GetIsPiloting()) return;
        
    
        Vector2 input = context.ReadValue<Vector2>();
    
        // Track mouse input locally
        _yRotation += input.x * sensitivity * Time.deltaTime;
        _xRotation -= input.y * sensitivity * Time.deltaTime;
    
        _xRotation = Mathf.Clamp(_xRotation, -90f, 90f);
    
        // If orientation is a child of the submarine, use localRotation or combine it with the parent's rotation.
        cameraPosition.transform.localRotation = Quaternion.Euler(_xRotation, _yRotation, 0);
        orientation.localRotation = Quaternion.Euler(0, _yRotation, 0);
    }
    
    
    public void SyncRotationWithCurrentTransform()
    {
        // Lire la rotation locale de cameraPosition (là où OnLook applique _xRotation et _yRotation)
        Vector3 currentEuler = cameraPosition.localEulerAngles;

        // Convertit l'angle X de [0, 360] vers [-180, 180]
        float pitch = currentEuler.x > 180f ? currentEuler.x - 360f : currentEuler.x;

        _xRotation = Mathf.Clamp(pitch, -90f, 90f);
        _yRotation = currentEuler.y;

        // Synchroniser aussi orientation immédiatement
        orientation.localRotation = Quaternion.Euler(0f, _yRotation, 0f);
    }
    
}
