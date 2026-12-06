using UnityEngine;

public class MoveCamera : MonoBehaviour
{

    [SerializeField]
    public Transform cameraPosition;

    // Update is called once per frame
    void Update()
    {
        transform.position = cameraPosition.position;
        transform.rotation = cameraPosition.rotation;
    }
}
