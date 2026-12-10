using UnityEngine;

public class MoveCamera : MonoBehaviour
{

    [SerializeField] public Transform cameraPosition;
    [SerializeField] public Transform orientation;

    void LateUpdate()
    {
        transform.position = cameraPosition.position;

        float yaw = orientation.eulerAngles.y;
        float pitch = cameraPosition.localEulerAngles.x;
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f); 
        
    }
}
