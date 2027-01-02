using System;
using UnityEngine;

public class DamageToolsBehaviour : MonoBehaviour, IUsable
{
    [Header("Dégats")] [SerializeField]
    private float damagePerSecond = 20f;
    [SerializeField] private float enemyDamagePerSecond = 15f;
    [SerializeField] private float interactDistance = 1f;
    [SerializeField] private LayerMask interactLayerMask;
    [SerializeField] private LayerMask obstacleLayerMask = ~0; // Murs, caisses, coques mais pas player

    [Header("Effet visuel")] [SerializeField]
    private ParticleSystem damageParticles; // Étincelles / chalumeau

    [SerializeField] private Light repairLight; // Lueur optionnelle
    [SerializeField] private GameObject beam; // Étincelles / chalumeau
    [SerializeField] private Transform muzzleLocation;

    private bool _isHolding;
    private PlayerMovement _currentPlayer;

    public void Awake()
    {
        if (beam != null)
        {
            beam.SetActive(false);
            beam.transform.localScale =
                new Vector3(beam.transform.localScale.x, beam.transform.localScale.y, interactDistance);
        }
    }

    public bool Use(PlayerMovement player)
    {
        _currentPlayer = player;
        _isHolding = true;
        return false; // Retourne false pour ne pas consommer l'outil
    }

    public void OnUseHold(PlayerMovement player)
    {
        _currentPlayer = player;
        _isHolding = true;
    }

    public void OnUseRelease(PlayerMovement player)
    {
        _isHolding = false;
        SetVisualEffect(false);
    }

    private void Update()
    {
        if (!_isHolding || _currentPlayer == null)
        {
            SetVisualEffect(false);
            return;
        }

        Camera mainCamera = _currentPlayer.GetMainCamera();
        if (mainCamera == null || muzzleLocation == null)
        {
            SetVisualEffect(false);
            return;
        }

        // 1. Raycast depuis la caméra pour trouver la cible au centre de l'écran
        Ray camRay = new Ray(mainCamera.transform.position, mainCamera.transform.forward);
        Vector3 targetPoint = camRay.GetPoint(interactDistance);
        SubmarineHull targetHull = null;
        IDamageable targetDamageable = null; // <--- 1. Ajoute la variable pour l'ennemi

        if (Physics.Raycast(camRay, out RaycastHit camHit, interactDistance, obstacleLayerMask,
                QueryTriggerInteraction.Ignore))
        {
            targetPoint = camHit.point;

            // Vérifie si l'objet touché est dans le layer réparable et possède un SubmarineHull
            if ((interactLayerMask.value & (1 << camHit.collider.gameObject.layer)) != 0)
            {
                targetHull = camHit.collider.GetComponentInParent<SubmarineHull>();
            }

            // <--- 2. Récupère l'interface IDamageable si c'est un ennemi
            // (Pense à t'assurer que le layer de l'ennemi est coché dans obstacleLayerMask)
            targetDamageable = camHit.collider.GetComponentInParent<IDamageable>();
        }

        // 2. Raycast depuis le muzzle vers la cible pour empêcher le beam de traverser un mur/caisse
        Vector3 muzzleDir = targetPoint - muzzleLocation.position;
        float maxBeamDist = muzzleDir.magnitude;
        float finalBeamLength = maxBeamDist;

        if (maxBeamDist > 0.001f)
        {
            Ray muzzleRay = new Ray(muzzleLocation.position, muzzleDir.normalized);
            if (Physics.Raycast(muzzleRay, out RaycastHit muzzleHit, maxBeamDist, obstacleLayerMask,
                    QueryTriggerInteraction.Ignore))
            {
                finalBeamLength = muzzleHit.distance;

                // Si le beam a été bloqué par un obstacle avant la cible, on ne répare pas
                if (targetHull != null && muzzleHit.collider.GetComponentInParent<SubmarineHull>() != targetHull)
                {
                    targetHull = null;
                }

                // <--- 3. Même sécurité pour l'ennemi : bloqué par un obstacle = pas de dégâts
                if (targetDamageable != null && muzzleHit.collider.GetComponentInParent<IDamageable>() != targetDamageable)
                {
                    targetDamageable = null;
                }
            }
        }

        // 3. Dégât / Réparation uniquement si aucune caisse/mur ne bloque le rayon
        if (targetHull != null)
        {
            targetHull.ApplyDamage(damagePerSecond * Time.deltaTime);
        }
        else if (targetDamageable != null) // 4. Applique les dégâts à l'ennemi
        {
            targetDamageable.TakeDamage(enemyDamagePerSecond * Time.deltaTime, targetPoint);
        }

        SetVisualEffect(true);
        UpdateBeam(finalBeamLength);
    }

    private void SetVisualEffect(bool active, Vector3 hitPoint = default, Vector3 hitNormal = default)
    {
        beam.SetActive(active);

        if (damageParticles != null)
        {
            if (active)
            {
                if (!damageParticles.isPlaying)
                    damageParticles.Play();
            }
            else if (damageParticles.isPlaying)
            {
                damageParticles.Stop();
            }
        }

        if (repairLight != null)
            repairLight.enabled = active;
    }

    private void OnDisable()
    {
        // Sécurité si on change d'objet en main pendant qu'on répare
        _isHolding = false;
        SetVisualEffect(false);
    }

    private void UpdateBeam(float length)
    {
        if (beam == null || muzzleLocation == null) return;

        // 1. Place le beam droit devant le muzzle à mi-longueur
        beam.transform.position = muzzleLocation.position + muzzleLocation.forward * (length * 0.5f);
        beam.transform.rotation = muzzleLocation.rotation;

        // 2. Ajuste uniquement sa longueur sur Z
        Vector3 scale = beam.transform.localScale;
        scale.z = length;
        beam.transform.localScale = scale;
    }
}