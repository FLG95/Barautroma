using UnityEngine;

public class DamageDealer : MonoBehaviour
{
    [SerializeField] private float damageAmount = 20f;
    [SerializeField] private float damageInterval = 1f; // Pour les dégâts continus (feu, acide)
    [SerializeField] private LayerMask targetLayers;      // Pour éviter le tir allié

    private float nextDamageTime;

    // 1. DÉGÂTS PAR COLLISION PHYSIQUE (ex: projectile, flèche)
    private void OnCollisionEnter(Collision collision)
    {
        if (IsInTargetLayer(collision.gameObject))
        {
            ApplyDamage(collision.gameObject, damageAmount, collision.contacts[0].point);
        }
    }

    // 2. DÉGÂTS CONTINUS DANS UNE ZONE TRIGGER (ex: lave, poison, épines)
    private void OnTriggerStay(Collider other)
    {
        if (Time.time >= nextDamageTime && IsInTargetLayer(other.gameObject))
        {
            ApplyDamage(other.gameObject, damageAmount, other.ClosestPoint(transform.position));
            nextDamageTime = Time.time + damageInterval;
        }
    }

    // 3. DÉGÂTS DE ZONE / EXPLOSION / MÊLÉE (Sphère autour d'un point)
    public void DealAreaDamage(Vector3 center, float radius, float damage)
    {
        Collider[] hits = Physics.OverlapSphere(center, radius, targetLayers);
        foreach (Collider hit in hits)
        {
            ApplyDamage(hit.gameObject, damage, hit.ClosestPoint(center));
        }
    }

    // 4. DÉGÂTS PAR RAYCAST (ex: fusil instantané / hitscan)
    public void DealRaycastDamage(Vector3 origin, Vector3 direction, float range, float damage)
    {
        if (Physics.Raycast(origin, direction, out RaycastHit hit, range, targetLayers))
        {
            ApplyDamage(hit.collider.gameObject, damage, hit.point);
        }
    }

    // Méthode utilitaire centrale
    private void ApplyDamage(GameObject target, float damage, Vector3 hitPoint)
    {
        // On cherche l'interface sur l'objet ou son parent (utile pour les hitboxes)
        IDamageable damageable = target.GetComponentInParent<IDamageable>();
        if (damageable != null)
        {
            damageable.TakeDamage(damage, hitPoint);
        }
    }

    private bool IsInTargetLayer(GameObject obj)
    {
        return ((1 << obj.layer) & targetLayers) != 0;
    }
}