using System;
using UnityEngine;

public class Submarine : MonoBehaviour
{
    private Transform subRoot; // Référence vers le parent (la racine du sous-marin)
    private bool shouldMove;
    private Transform playerTransform;
    
    private Vector3 lastSubPosition;
    private Quaternion lastSubRotation;

    [SerializeField] private float moveSpeed = 10f;
    [SerializeField] private float rotationSpeed = 10f;

    private void Start()
    {
        // Si le script est sur un enfant, on cible le parent. Sinon, on se cible soi-même.
        subRoot = transform.parent != null ? transform.parent : transform;
    }
    
    public void FixedUpdate()
    {
        // 1. Move and rotate the submarine root first
        if (shouldMove)
        {
            subRoot.position += new Vector3(1f, 0f, 0f) * (moveSpeed * Time.fixedDeltaTime);
            subRoot.Rotate(new Vector3(0f, 1f, 0f) * (rotationSpeed * Time.fixedDeltaTime));

            shouldMove = false;
        }

        // 2. Update the player to match the sub's new position and rotation
        if (playerTransform != null)
        {
            // Calculate how much the sub rotated since the last frame
            Quaternion deltaRotation = subRoot.rotation * Quaternion.Inverse(lastSubRotation);

            // Move the player along with the sub's translation and orbit rotation
            Vector3 relativePosition = playerTransform.position - lastSubPosition;
            playerTransform.position = subRoot.position + (deltaRotation * relativePosition);

            // Rotate the player's heading to match the sub's turn
            playerTransform.rotation = deltaRotation * playerTransform.rotation;
        }
        
        // 3. Save current position and rotation for the next frame
        lastSubPosition = subRoot.position;
        lastSubRotation = subRoot.rotation;
    }

    public void Move()
    {
        shouldMove = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        // Ignore si c'est l'échelle ou un autre élément enfant du sous-marin
        if (other.transform == transform || other.transform.IsChildOf(subRoot))
        {
            return;
        }

        if (other.CompareTag("Player"))
        {
            playerTransform = other.transform;
            lastSubPosition = subRoot.position; // Utilise bien la position du parent racine
            lastSubRotation = subRoot.rotation; // Utilise bien la rotation du parent racine
            Debug.Log("Submarine hit by Player");
        }
        else
        {
            // Attache les objets au parent racine pour qu'ils bougent avec tout le sous-marin
            other.transform.SetParent(subRoot);
        }
    }
    
    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerTransform = null;
        }
        else
        {
            // Détache l'objet s'il était attaché au sous-marin
            if (other.transform.parent == subRoot)
            {
                other.transform.SetParent(null);
            }
        }
    }
}