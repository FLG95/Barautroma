using UnityEngine;

public class AppliedPhysicsMaterial : MonoBehaviour
{
    [SerializeField] private PhysicsMaterial _physicsMaterial;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private void Start()
    {
        foreach (Transform t in transform) t.GetComponent<BoxCollider>().material = _physicsMaterial;
    }
}