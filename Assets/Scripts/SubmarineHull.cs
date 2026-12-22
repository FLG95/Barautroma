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

    private float lastBreachTime = -10f;

    void OnCollisionEnter(Collision collision)
    {
        if (Time.time - lastBreachTime < breachCooldown) return;

        float impactForce = collision.relativeVelocity.magnitude;

        if (impactForce >= damageThreshold)
        {
            ContactPoint contact = collision.GetContact(0);
            CreateBreach(contact.point, contact.normal);
        }
    }

    // Peut aussi être appelé manuellement (ex: par une torpille ou un test au clavier)
    public void CreateBreach(Vector3 position, Vector3 normal)
    {
        if (room == null || breachPrefab == null) return;

        // Empêche deux brèches de se superposer exactement au même endroit
        foreach (var existing in room.activeBreaches)
        {
            if (Vector3.Distance(existing.transform.position, position) < minDistanceBetweenBreaches)
                return;
        }

        // Oriente la brèche vers l'intérieur du sous-marin (-normal)
        Quaternion rotation = Quaternion.LookRotation(-normal);

        // Parenté au mur pour que la brèche suive le sous-marin quand il bouge
        GameObject breachObj = Instantiate(breachPrefab, position, rotation, transform);
        HullBreach breach = breachObj.GetComponent<HullBreach>();

        if (breach != null)
        {
            breach.Initialize(room);
        }

        lastBreachTime = Time.time;
    }
}