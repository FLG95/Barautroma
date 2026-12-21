using UnityEngine;

public class SubmarineTrigger : MonoBehaviour
{
    private Vector3 lastAppliedSubVelocity;
    private PlayerMovement playerMovement;
    private Rigidbody playerRb;
    private SubmarineNavigation subNav;
    private Transform subRoot;


    private void Start()
    {
        subRoot = transform.parent != null ? transform.parent : transform;
        subNav = subRoot.GetComponentInChildren<SubmarineNavigation>();
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            if (playerMovement != null && playerMovement.GetIsPiloting())
                return;

            // Retire la vitesse du sous-marin quand le joueur sort dans l'eau
            if (playerRb != null)
                playerRb.linearVelocity -= lastAppliedSubVelocity;

            if (playerMovement != null)
                playerMovement.SetBoardedSubmarine(null);

            playerRb = null;
            playerMovement = null;
            lastAppliedSubVelocity = Vector3.zero;
        }
    }

    private void OnTriggerStay(Collider other)
    {
        if (other.CompareTag("Player"))
            if (playerRb == null)
            {
                playerRb = other.GetComponent<Rigidbody>();
                playerMovement = other.GetComponent<PlayerMovement>();
                lastAppliedSubVelocity = Vector3.zero;

                if (playerMovement != null)
                    playerMovement.SetBoardedSubmarine(subNav);
            }
    }
}