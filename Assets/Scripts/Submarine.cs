using UnityEngine;

public class Submarine : MonoBehaviour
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

    private void FixedUpdate()
    {
        if (playerRb == null || subNav == null)
        {
            lastAppliedSubVelocity = Vector3.zero;
            return;
        }

       

        // Le joueur marche librement à bord
        // 1. Isole la vitesse propre du joueur (marche + gravité/saut) en retirant la vitesse du sous-marin appliquée au tick précédent
        Vector3 playerOwnVelocity = playerRb.linearVelocity - lastAppliedSubVelocity;

        // 2. Calcule la vitesse exacte du sous-marin sous les pieds du joueur (translation + rotation)
        Vector3 r = playerRb.position - subRoot.position;
        Vector3 angularVel = Vector3.up * (subNav.GetCurrentTurnVelocity() * Mathf.Deg2Rad);
        Vector3 tangentialVel = Vector3.Cross(angularVel, r);
        Vector3 currentSubVel = subNav.GetCurrentVelocity() + tangentialVel;

        // 3. Applique la vitesse combinée
        playerRb.linearVelocity = playerOwnVelocity + currentSubVel;
        lastAppliedSubVelocity = currentSubVel;

        // 4. Tourne le joueur avec le sous-marin
        float turnStep = subNav.GetCurrentTurnVelocity() * Time.fixedDeltaTime;
        playerRb.MoveRotation(Quaternion.Euler(0f, turnStep, 0f) * playerRb.rotation);
    }

    private void OnTriggerEnter(Collider other)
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
        else if (other.transform != transform && !other.transform.IsChildOf(subRoot))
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
        else if (other.transform.parent == subRoot)
        {
            other.transform.SetParent(null);
        }
    }
}