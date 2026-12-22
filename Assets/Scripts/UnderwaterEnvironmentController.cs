using UnityEngine;
using UnityEngine.Rendering;

public class UnderwaterEnvironmentController : MonoBehaviour
{
    [Header("Références visuelles")]
    [SerializeField] private GameObject fogOverlay;
    [SerializeField] private Volume underwaterVolume;
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private SubmarineFlooding submarineFlooding;

    [Header("État")]
    public bool isInsideSubmarine = true;

    // Optionnel : si tu as un niveau d'eau extérieur (surface de l'océan)
    [SerializeField] private bool useOceanSurfaceY = false;
    [SerializeField] private float oceanSurfaceY = 0f;

    private void Update()
    {
        bool isSubmerged = !isInsideSubmarine;
        
        // Si le joueur est DANS le sous-marin, il passe quand même sous l'eau
        // dès que la caméra descend sous le niveau de la brèche
        if (isInsideSubmarine && submarineFlooding != null && cameraTransform != null)
        {
            if (submarineFlooding.floodLevel > 0.001f)
            {
                isSubmerged = cameraTransform.position.y < submarineFlooding.GetWaterWorldY();
            }
        }

        // Si le joueur est dehors mais au-dessus de la surface, il n'est pas sous l'eau
        if (isSubmerged && useOceanSurfaceY && cameraTransform != null)
        {
            isSubmerged = cameraTransform.position.y < oceanSurfaceY;
        }

        if (fogOverlay != null && fogOverlay.activeSelf != isSubmerged)
        {
            fogOverlay.SetActive(isSubmerged);
        }

        if (underwaterVolume != null)
        {
            float targetWeight = isSubmerged ? 1f : 0f;
            underwaterVolume.weight = Mathf.MoveTowards(underwaterVolume.weight, targetWeight, Time.deltaTime * 6f);
        }
    }

    public void SetIsInsideSubmarine(bool value)
    {
        isInsideSubmarine = value;
    }
}