using UnityEngine;

public class SubmarineHull : MonoBehaviour
{
    [Header("Liens")]
    public SubmarineRoom room;

    [Header("Intégrité de la coque")]
    [Range(0f, 1f)] public float integrity = 1f; // 1 = intacte, 0 = détruite
    [Range(0f, 1f)] public float leakThreshold = 0.75f; // En dessous de 85%, l'eau commence à s'infiltrer
    [Range(0f, 1f)] public float passableThreshold = 0.30f; // En dessous de 30%, on peut passer à travers
    public float minImpactSpeed = 15f;
    public float maxLeakRate = 50f; // m³/s quand integrity == 0

    [Header("Visuel d'intégrité")]
    public MeshRenderer hullRenderer;
    public Color intactColor = Color.gray7;
    public Color damagedColor = new Color(0.55f, 0.35f, 0.25f); // Teinte rouillée / brûlée
    public Color breachedColor = new Color(0.2f, 0.1f, 0.1f);  // Presque noir / percé
    public Material fogMaterial;
    public Material originalMaterial;

    
    [Header("Type de cloison")]
    public bool isExterior = true; // false = cloison interne (ne fuit pas depuis l'océan)
    [HideInInspector] public WaterGap internalGap; // Rempli automatiquement par SubmarineBuilderManager pour les SharedWall/SharedFloor

    public bool IsLeaking => isExterior && integrity < leakThreshold;
    public float BreachRatio => integrity < leakThreshold ? Mathf.InverseLerp(leakThreshold, 0f, integrity) : 0f;
    
    private MaterialPropertyBlock _mpb;
    private float _baseEmissionRate;
    private float _baseStartSpeed;
    
    public bool IsPassable => integrity < passableThreshold;
    
    private BoxCollider _col;
    private bool _wasPassable = false;
    private SubmarineWaterGrid[] _waterGrids;
    
    private void Awake()
    {
        if (hullRenderer == null)
            hullRenderer = GetComponentInChildren<MeshRenderer>();

        _mpb = new MaterialPropertyBlock();
        
        // S'enregistre auprès de la salle une seule fois
        if (room != null)
            room.RegisterHull(this);
        
        _col = GetComponent<BoxCollider>();
        _waterGrids = GetComponentsInParent<SubmarineWaterGrid>(true);
        if (_waterGrids.Length == 0 && transform.root != null)
            _waterGrids = transform.root.GetComponentsInChildren<SubmarineWaterGrid>(true);

        if (hullRenderer != null)
        {
            originalMaterial = hullRenderer.sharedMaterial;
        }

        UpdateVisuals();
    }

    private void OnDestroy()
    {
        if (room != null)
            room.UnregisterHull(this);
    }

    // Réduit l'intégrité de la coque (ex: choc, tir, pression).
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
        integrity = Mathf.Clamp01(integrity + repairSpeedNormalized);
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
            _mpb.SetColor("_Color", targetColor); // Fallback Standard shader
            hullRenderer.SetPropertyBlock(_mpb);
        }

        // 4. Si c'est une cloison interne avec un WaterGap, son ouverture suit la gravité de la fissure
        if (!isExterior && internalGap != null)
        {
            internalGap.openRatio = BreachRatio;
        }

        // 5. Passage physique : sous 30%, le mur devient traversable (mais reste réparable)
        if (_col != null)
        {
            _col.isTrigger = IsPassable;
        }
        
        bool isPassableNow = IsPassable;
        if (_col != null)
        {
            _col.isTrigger = isPassableNow;
        }

        // Dès que le mur passe sous 30% (ou repasse au-dessus après réparation),
        // on met à jour la grille d'eau exactement comme une porte qui s'ouvre/se ferme
        if (isPassableNow != _wasPassable)
        {
            _wasPassable = isPassableNow;
            UpdateWaterGridOpening(isPassableNow);
        }

        // 6. Visuel : applique le matériau Fog quand c'est une brèche, sinon remet le matériau d'origine
        if (hullRenderer != null)
        {
            Material targetMat = (IsPassable && fogMaterial != null) ? fogMaterial : originalMaterial;
            
            // Cache le mur intérieur s'il est traversable (< 30%), laisse le fog visible sur l'extérieur
            hullRenderer.enabled = !(IsPassable && !isExterior);            
            if (targetMat != null && hullRenderer.sharedMaterial != targetMat)
            {
                hullRenderer.sharedMaterial = targetMat;
            }

            // Ne colore via MaterialPropertyBlock que si on affiche le mur d'origine (pas le fog)
            if (!IsPassable)
            {
                Color targetColor = integrity > 0.5f
                    ? Color.Lerp(damagedColor, intactColor, (integrity - 0.5f) * 2f)
                    : Color.Lerp(breachedColor, damagedColor, integrity * 2f);

                hullRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor("_BaseColor", targetColor);
                _mpb.SetColor("_Color", targetColor);
                hullRenderer.SetPropertyBlock(_mpb);
            }
            else
            {
                hullRenderer.SetPropertyBlock(null); // Réinitialise le MPB pour ne pas teinter le shader de fog
            }
        }
    }

    public void HandleImpact(float impactSpeed, Vector3 contactPoint, Vector3 contactNormal)
    {
        if (impactSpeed < minImpactSpeed) return;

        float damage = Mathf.Clamp01((impactSpeed - minImpactSpeed) / 15f);
        ApplyDamage(damage);
    }
    
    private void UpdateWaterGridOpening(bool isOpen)
    {
        if (_col == null || _waterGrids == null) return;

        // Position exacte du centre de la brèche dans le monde
        Vector3 breachWorldPos = transform.TransformPoint(_col.center);

        foreach (var grid in _waterGrids)
        {
            if (grid == null || !grid.ContainsWorldPos(breachWorldPos)) continue;
            grid.SetBreachState(breachWorldPos, _col.size, transform, isOpen);
        }
    }
    
}