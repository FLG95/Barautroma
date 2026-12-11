using UnityEngine;

public class MoveCamera : MonoBehaviour
{
    [SerializeField] public Transform cameraPosition;

    private void LateUpdate()
    {
        transform.SetPositionAndRotation(cameraPosition.position, cameraPosition.rotation);
    }
}
