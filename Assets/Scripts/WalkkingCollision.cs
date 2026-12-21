using UnityEngine;

public class WalkkingCollision : MonoBehaviour
{
    private BoxCollider boxCollider;
    [SerializeField] private SubmarineNavigation subNav;


    void Awake()
    {
        boxCollider = GetComponent<BoxCollider>();
    }

    void OnDrawGizmos()
    {
        if (boxCollider == null)
            boxCollider = GetComponent<BoxCollider>();

        if (boxCollider != null)
        {
            // Set the color of the wireframe
            Gizmos.color = Color.red;
            
            // Draw the cube matching the box collider's size and center
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(boxCollider.center, boxCollider.size);
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.CompareTag("Player"))
        {
            PlayerMovement player = other.gameObject.GetComponent<PlayerMovement>();
            if (player != null)
            {
                player.SetIsSwimming(false);
                player.GetComponent<PlayerMovement>().SetBoardedSubmarine(subNav);
            }
        }
    }
}
