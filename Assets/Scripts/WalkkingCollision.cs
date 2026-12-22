using UnityEngine;

public class WalkkingCollision : MonoBehaviour
{
    [SerializeField] private SubmarineNavigation subNav;
    

    private void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.CompareTag("Player"))
        {
            var player = other.gameObject.GetComponent<PlayerMovement>();
            if (player != null)
            {
                player.SetIsSwimming(false);
                player.GetComponent<PlayerMovement>().SetBoardedSubmarine(subNav);
            }
        }
    }
}