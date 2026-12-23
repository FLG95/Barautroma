using UnityEngine;

public class SubmarineHull : MonoBehaviour
{
    [Header("Références")]
    public SubmarineRoom room;            // Optionnel : retrouvé automatiquement si null
    public SubmarineWaterGrid waterGrid;  // Optionnel : retrouvé automatiquement si null
    public GameObject breachPrefab;       // Prefab contenant HullBreach.cs

    [Header("Résistance")]
    public float damageThreshold = 8f;
    public float breachCooldown = 1f;
    public float minDistanceBetweenBreaches = 0.8f;

    [Header("Placement")]
    public float inwardOffset = 0.27f;

    private float lastBreachTime = -10f;

    private void Awake()
    {
        AutoFindReferences();
    }

    private void AutoFindReferences()
    {
        if (waterGrid == null)
        {
            var manager = GetComponentInParent<SubmarineBuilderManager>();
            if (manager != null)
                waterGrid = manager.GetComponentInChildren<SubmarineWaterGrid>();
        }

        if (room == null)
        {
            var manager = GetComponentInParent<SubmarineBuilderManager>();
            if (manager != null)
            {
                SubmarineRoom[] rooms = manager.GetComponentsInChildren<SubmarineRoom>();
                float bestDist = float.MaxValue;
                foreach (var r in rooms)
                {
                    float d = Vector3.SqrMagnitude(r.transform.position - transform.position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        room = r;
                    }
                }
            }
        }
    }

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
        if (breachPrefab == null) return;

        // Sécurité si le mur a été généré dynamiquement sans Awake exécuté
        if (room == null || waterGrid == null)
            AutoFindReferences();

        // Empêche deux brèches de se superposer dans la même salle
        if (room != null)
        {
            foreach (var existing in room.activeBreaches)
            {
                if (existing == null) continue;
                if (Vector3.Distance(existing.transform.position, position) < minDistanceBetweenBreaches)
                    return;
            }
        }

        Vector3 inwardNormal = normal.normalized;
        Vector3 spawnPos = position + inwardNormal * inwardOffset;
        Quaternion rotation = Quaternion.LookRotation(inwardNormal);

        GameObject breachObj = Instantiate(breachPrefab, spawnPos, rotation, transform);
        HullBreach breach = breachObj.GetComponent<HullBreach>();

        if (breach != null)
        {
            breach.waterGrid = waterGrid;
            if (room != null)
                breach.Initialize(room);
        }

        lastBreachTime = Time.time;
    }
}