using UnityEngine;

public class SubmarineHull : MonoBehaviour
{
    [Header("Liens")]
    public SubmarineRoom room;

    [Header("Intégrité de la coque")]
    [Range(0f, 1f)] public float integrity = 1f; // 1 = intacte, 0 = détruite
    [Range(0f, 1f)] public float passableThreshold = 0.01f; // En dessous de 1%, on peut passer à travers
    public float minImpactSpeed = 15f;
    public float maxLeakRate = 10f; // m³/s quand integrity == 0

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

    // Fuit dès que la coque n'est plus à 100% (ex: à 99%)
    public bool IsLeaking => isExterior && integrity < 1f;

    // 0.01 à 99% -> 0.50 à 50% -> 1.00 à 0%
    public float BreachRatio => isExterior ? Mathf.Clamp01(1f - integrity) : 0f;
    
    private MaterialPropertyBlock _mpb;
    
    public bool IsPassable => integrity < passableThreshold;
    
    private BoxCollider _col;
    private SubmarineWaterGrid _submarineWaterGrid;
    
    private void Awake()
    {
        if (hullRenderer == null)
            hullRenderer = GetComponentInChildren<MeshRenderer>();

        _mpb = new MaterialPropertyBlock();

        if (room != null)
        {
            room.RegisterHull(this);
            // Récupère la grille logique 3D attachée à la même salle
            _submarineWaterGrid = room.GetComponentInChildren<SubmarineWaterGrid>();
        }

        _col = GetComponent<BoxCollider>();

        if (hullRenderer != null)
        {
            originalMaterial = hullRenderer.sharedMaterial;
        }

        UpdateVisuals();
    }

    private void FixedUpdate()
    {
        if (!IsLeaking || _submarineWaterGrid == null) return;

        float damageRatio = BreachRatio;
        float depth = Mathf.Max(0f, -transform.position.y);
        float depthFactor = Mathf.Clamp(1f + depth / 100f, 1f, 4f);
        float flowSpeed = maxLeakRate * (damageRatio * damageRatio) * depthFactor;

        float minWorldY = _col != null ? _col.bounds.min.y : transform.position.y - 0.5f;
        float maxWorldY = _col != null ? _col.bounds.max.y : transform.position.y + 0.5f;

        // Utilise la même logique physique que les portes, au lieu de forcer waterHeight + AddWaterVolume
        SubmarineWaterGrid.TransferFromOcean(
            _submarineWaterGrid,
            transform.position,
            flowSpeed,
            minWorldY,
            maxWorldY,
            Time.fixedDeltaTime
        );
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
    

    private void UpdateVisuals()
    {
        
        // 4. Si c'est une cloison interne avec un WaterGap, son ouverture suit la gravité de la fissure
        if (!isExterior && internalGap != null)
        {
            internalGap.openRatio = BreachRatio;
        }

        // 5. Passage physique : sous 30%, le mur devient traversable (mais reste réparable)
        bool isPassableNow = IsPassable;
        if (_col != null)
        {
            _col.isTrigger = isPassableNow;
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
    
    
}