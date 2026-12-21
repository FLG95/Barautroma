using UnityEngine;

public class AppliedPhysicsMaterial : MonoBehaviour
{
    
    [SerializeField] PhysicsMaterial _physicsMaterial;
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        foreach (Transform t in transform)
        {
            t.GetComponent<BoxCollider>().material = _physicsMaterial;
        }
    }

}
