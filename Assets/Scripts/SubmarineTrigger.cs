using UnityEngine;

public class SubmarineTrigger : MonoBehaviour
{
    private Transform subRoot;
    private SubmarineNavigation subNav;
    private Rigidbody playerRb;
    private PlayerMovement playerMovement;

    private Vector3 lastAppliedSubVelocity;

    
    private void Start()
    {
        subRoot = transform.parent != null ? transform.parent : transform;
        subNav = subRoot.GetComponentInChildren<SubmarineNavigation>();
    }

    private void OnTriggerStay(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            if (playerRb == null)
            {
                playerRb = other.GetComponent<Rigidbody>();
                playerMovement = other.GetComponent<PlayerMovement>();
                lastAppliedSubVelocity = Vector3.zero;

                if (playerMovement != null)
                    playerMovement.SetBoardedSubmarine(subNav);
            }
        }
        else if (other.transform != transform && !other.transform.IsChildOf(subRoot) && (other.attachedRigidbody == null || other.attachedRigidbody.isKinematic))
        {
            other.transform.SetParent(subRoot);
        }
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
        else if (other.transform.parent == subRoot && !other.attachedRigidbody.isKinematic)
        {
            other.transform.SetParent(null);
        }
    }
}