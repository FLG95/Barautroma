using UnityEngine;

public class SwimmingCollision : MonoBehaviour
{
    

    private void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.CompareTag("Player"))
        {
            var player = other.gameObject.GetComponent<PlayerMovement>();
            if (player != null)
            {
                player.SetIsSwimming(true);
                player.GetComponent<PlayerMovement>().SetBoardedSubmarine(null);
                player.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
            }
        }
    }
}