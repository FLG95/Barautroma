using UnityEngine;

public class SubmarineFlooding : MonoBehaviour
{
    [Header("Surface de l'eau")]
    [SerializeField] private Transform waterPlane;
    [SerializeField] private Transform fullLocalY;      // Repère du niveau max
    [SerializeField] private float floodSpeed = 0.25f;  // Vitesse réelle en m/s

    [Header("État")]
    private bool isFlooding = false;
    [Range(0f, 1f)] public float floodLevel = 0f; // 0 = vide, 1 = plein

    private float emptyLocalY; // Mémorisé automatiquement depuis la position de départ de waterPlane

    private void Awake()
    {
        if (waterPlane != null)
        {
            emptyLocalY = waterPlane.localPosition.y;
            waterPlane.gameObject.SetActive(false);
        }
    }

    private void Update()
    {
        if (waterPlane == null || fullLocalY == null) return;

        
        float maxHeight = waterPlane.parent != null
            ? waterPlane.parent.InverseTransformPoint(fullLocalY.position).y
            : fullLocalY.position.y;

        // Cible : en haut si on inonde, position de départ si on vide
        float targetY = isFlooding ? maxHeight : emptyLocalY;

        // Tout en localPosition pour rester cohérent avec emptyLocalY et maxHeight
        Vector3 pos = waterPlane.localPosition;
        pos.y = Mathf.MoveTowards(pos.y, targetY, floodSpeed * Time.deltaTime);
        waterPlane.localPosition = pos;

        // Ratio 0..1
        floodLevel = Mathf.InverseLerp(emptyLocalY, maxHeight, pos.y);
        
        // Désactive le Plane quand le sous-marin est complètement sec
        waterPlane.gameObject.SetActive(floodLevel > 0.001f);
        
    }

    public float GetWaterWorldY()
    {
        return waterPlane != null ? waterPlane.position.y : float.MinValue;
    }

    public void SetIsFlooding(bool value)
    {
        isFlooding = value;
    }

    public bool GetIsFlooding()
    {
        return isFlooding;
    }
}