using UnityEngine;

public class MoveCamera : MonoBehaviour
{

    [SerializeField]
    public Transform cameraPosition;

    void LateUpdate()
    {
        transform.position = cameraPosition.position;
        transform.rotation = cameraPosition.rotation;
    }
}
