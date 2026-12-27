using UnityEngine;

public class SubmarineHull : MonoBehaviour
{
    [Header("Liens")]
    public SubmarineRoom room;

    [Header("Intégrité de la coque")]
    [Range(0f, 1f)] public float integrity = 1f; // 1 = intacte, 0 = détruite
    [Range(0f, 1f)] public float leakThreshold = 0.75f; // En dessous de 85%, l'eau commence à s'infiltrer
    public float minImpactSpeed = 15f;
    public float maxLeakRate = 6f; // m³/s quand integrity == 0

    [Header("Visuel d'intégrité")]
    public MeshRenderer hullRenderer;
    public Color intactColor = Color.gray7;
    public Color damagedColor = new Color(0.55f, 0.35f, 0.25f); // Teinte rouillée / brûlée
    public Color breachedColor = new Color(0.2f, 0.1f, 0.1f);  // Presque noir / percé

    [Header("Effets de fuite (optionnel, enfant du mur)")]
    public ParticleSystem waterJetEffect;
    
    [Header("Type de cloison")]
    public bool isExterior = true; // false = cloison interne (ne fuit pas depuis l'océan)
    [HideInInspector] public WaterGap internalGap; // Rempli automatiquement par SubmarineBuilderManager pour les SharedWall/SharedFloor

    public bool IsLeaking => isExterior && integrity < leakThreshold;
    public float BreachRatio => integrity < leakThreshold ? Mathf.InverseLerp(leakThreshold, 0f, integrity) : 0f;
    
    private MaterialPropertyBlock _mpb;
    private float _baseEmissionRate;
    private float _baseStartSpeed;
    
    private void Awake()
    {
        if (hullRenderer == null)
            hullRenderer = GetComponentInChildren<MeshRenderer>();

        _mpb = new MaterialPropertyBlock();

        if (waterJetEffect != null)
        {
            _baseEmissionRate = waterJetEffect.emission.rateOverTime.constant;
            _baseStartSpeed = waterJetEffect.main.startSpeed.constant;
            waterJetEffect.Stop();
        }



        // S'enregistre auprès de la salle une seule fois
        if (room != null)
            room.RegisterHull(this);

        UpdateVisuals();
    }

    private void OnDestroy()
    {
        if (room != null)
            room.UnregisterHull(this);
    }

    /// <summary>
    /// Réduit l'intégrité de la coque (ex: choc, tir, pression).
    /// </summary>
    public void ApplyDamage(float damageNormalized)
    {
        if (damageNormalized <= 0f) return;
        integrity = Mathf.Clamp01(integrity - damageNormalized);
        UpdateVisuals();
    }

    /// Appelé par l'outil de soudure du joueur.
    public void Repair(float repairSpeedNormalized)
    {
        if (integrity >= 1f) return;
        integrity = Mathf.Clamp01(integrity + repairSpeedNormalized * Time.deltaTime);
        UpdateVisuals();
    }

    /// Calcule le débit d'eau entrant en m³/s selon les dégâts, la profondeur et le niveau interne.
    public float GetEffectiveLeakRate(float depthMeters, float roomFloodRatio)
    {
        if (!IsLeaking) return 0f;

        float sizeFactor = BreachRatio;
        float depthFactor = Mathf.Clamp(1f + depthMeters / 100f, 1f, 4f);
        float pressureDiff = Mathf.Lerp(1f, 0.35f, roomFloodRatio);

        return maxLeakRate * sizeFactor * depthFactor * pressureDiff;
    }

    private void UpdateVisuals()
    {
        // 1. Couleur du mur selon son intégrité (sans dupliquer le Material grâce au MaterialPropertyBlock)
        if (hullRenderer != null)
        {
            Color targetColor = integrity > 0.5f
                ? Color.Lerp(damagedColor, intactColor, (integrity - 0.5f) * 2f)
                : Color.Lerp(breachedColor, damagedColor, integrity * 2f);

            hullRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor("_BaseColor", targetColor); // URP Lit
            _mpb.SetColor("_Color", targetColor);     // Fallback Standard shader
            hullRenderer.SetPropertyBlock(_mpb);
        }

        // 2. Jet d'eau (particules)
        if (waterJetEffect != null)
        {
            if (IsLeaking)
            {
                var emission = waterJetEffect.emission;
                emission.rateOverTime = _baseEmissionRate * BreachRatio;

                var main = waterJetEffect.main;
                main.startSpeed = _baseStartSpeed * Mathf.Lerp(0.3f, 1f, BreachRatio);

                if (!waterJetEffect.isPlaying)
                    waterJetEffect.Play();
            }
            else if (waterJetEffect.isPlaying)
            {
                waterJetEffect.Stop();
            }
        }
        
        // 4. Si c'est une cloison interne avec un WaterGap, son ouverture suit la gravité de la fissure
        if (!isExterior && internalGap != null)
        {
            internalGap.openRatio = BreachRatio;
        }
    }
    
    public void HandleImpact(float impactSpeed, Vector3 contactPoint, Vector3 contactNormal)
    {
        if (impactSpeed < minImpactSpeed) return;

        float damage = Mathf.Clamp01((impactSpeed - minImpactSpeed) / 15f);
        ApplyDamage(damage);
    }
}