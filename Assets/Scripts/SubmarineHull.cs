using UnityEngine;

public class SubmarineHull : MonoBehaviour
{
    [Header("Références")]
    public SubmarineRoom room;        // La salle associée à ce mur de coque
    public GameObject breachPrefab;   // Prefab contenant HullBreach.cs

    [Header("Résistance")]
    public float damageThreshold = 8f; // Vitesse d'impact minimale pour percer
    public float breachCooldown = 1f;  // Évite de spawn plusieurs brèches sur un seul choc
    public float minDistanceBetweenBreaches = 0.8f;

    [Header("Placement")]
    public float inwardOffset = 0.27f;
    
    private float lastBreachTime = -10f;
    
    public void HandleImpact(float impactForce, Vector3 point, Vector3 normal)
    {
        if (Time.time - lastBreachTime < breachCooldown) return;
        
        if (impactForce >= damageThreshold)
        {
            CreateBreach(point, normal);
        }
    }

    public void CreateBreach(Vector3 position, Vector3 normal)
    {
        if (room == null || breachPrefab == null) return;

        // Empêche deux brèches de se superposer
        foreach (var existing in room.activeBreaches)
        {
            if (existing == null) continue;
            if (Vector3.Distance(existing.transform.position, position) < minDistanceBetweenBreaches)
                return;
        }

        // Normale pointant vers l'intérieur du sous-marin
        Vector3 inwardNormal = normal.normalized;

        // Petit décalage pour éviter le Z-fighting (augmente si tu veux la pousser à travers l'épaisseur du mur)
        Vector3 spawnPos = position + inwardNormal * inwardOffset;
        
        // Oriente l'axe Z (bleu) du prefab vers l'intérieur de la salle
        Quaternion rotation = Quaternion.LookRotation(inwardNormal);

        // Parenté au mur pour suivre les mouvements du sous-marin
        GameObject breachObj = Instantiate(breachPrefab, spawnPos, rotation, transform);
        HullBreach breach = breachObj.GetComponent<HullBreach>();

        if (breach != null)
        {
            breach.Initialize(room);
        }

        lastBreachTime = Time.time;
    }
}