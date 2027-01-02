using UnityEngine;
using UnityEngine.InputSystem;

public class Submarine3DSonar : MonoBehaviour
{
    [Header("Références")]
    [SerializeField] private SubmarineBuilderManager subBuilder; // Pour récupérer la vraie taille du sous-marin
    [SerializeField] private Transform subOrientation;
    [SerializeField] private Transform hologramOrigin;
    [SerializeField] private LayerMask terrainLayer;
    [SerializeField] private ParticleSystem pointCloudPS;
    
    [Header("Apparence du Sous-Marin Holographique")]
    [SerializeField] private Material holoSubMaterial; // Unlit transparent jaune/cyan
    
    [Header("Représentation du Sous-Marin (Optionnel)")]
    [SerializeField] private Transform holoSubBox; // Un cube transparent ou wireframe au centre de l'hologramme

    [Header("Réglages du Scan 3D")]
    [SerializeField] private float scanRange = 90f;         // Portée réelle en mètres
    [SerializeField] private float hologramRadius = 0.35f;  // Rayon de la bulle holographique
    [SerializeField] private int raysPerPing = 1200;        // Plus de points = parois beaucoup plus nettes
    [SerializeField] private float pingInterval = 1.8f;
    [SerializeField] private float sweepSpeed = 65f;

    [Header("Apparence & Seuils d'Alerte")]
    [SerializeField] private float pointSize = 0.01f;
    [SerializeField] private float pointLifetime = 3.2f;
    [SerializeField] private float dangerDistanceFromHull = 4f; // Rouge si le mur est à moins de 4m de la COQUE
    [SerializeField] private Color nearColor = new Color(1f, 0.2f, 0.1f, 1f);
    [SerializeField] private Color farColor = new Color(0.1f, 0.95f, 0.65f, 1f);
    
    [Header("Rotation manuelle (Clic droit)")]
    [SerializeField] private float rotateSpeed = 200f;
    [SerializeField] private float minPitch = -60f;
    [SerializeField] private float maxPitch = 60f;
    
    private float _currentYaw;
    private float _currentPitch;
    
    private struct ScanHit
    {
        public Vector3 localOffset;
        public float distanceFromCenter;
        public float distanceFromHull;
        public bool hit;
        public bool emitted;
    }

    private ScanHit[] _hits;
    private Vector3[] _sphereDirs;
    private Bounds _localSubBounds; // Taille réelle de la coque en repère local de subOrientation
    private float _pingTimer;
    private float _currentSweepRadius;
    private bool _isSweeping;
    private bool _isRotating;

    private void Awake()
    {
        if (subOrientation == null) subOrientation = transform;
        if (hologramOrigin == null) hologramOrigin = transform;

        _hits = new ScanHit[raysPerPing];
        _sphereDirs = GenerateFibonacciSphere(raysPerPing);

        ConfigureParticleSystem();
    }

    private void Start()
    {
        ComputeSubmarineLocalBounds();
        UpdateHoloSubVisual();
        Vector3 initEuler = hologramOrigin.localEulerAngles;
        _currentYaw = initEuler.y;
        _currentPitch = initEuler.x > 180f ? initEuler.x - 360f : initEuler.x;
    }

    /// <summary>
    /// Calcule les dimensions exactes du sous-marin à partir des salles ou des colliders de SubmarineBuilderManager.
    /// </summary>
    [ContextMenu("Recalculer la taille du sous-marin")]
    public void ComputeSubmarineLocalBounds()
    {
        Transform targetRoot = subBuilder != null ? subBuilder.transform : subOrientation;
        bool initialized = false;
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);

        // 1. Priorité aux salles (SubmarineRoomBuilder) : ultra fiable et propre
        SubmarineRoomBuilder[] rooms = targetRoot.GetComponentsInChildren<SubmarineRoomBuilder>();
        foreach (var room in rooms)
        {
            Vector3 localCenter = subOrientation.InverseTransformPoint(room.transform.position);
            Vector3 half = room.roomSize * 0.5f;

            // On ajoute l'épaisseur de la coque extérieure
            if (subBuilder != null) half += Vector3.one * (subBuilder.wallThickness * 0.5f);

            Bounds roomBounds = new Bounds(localCenter, half * 2f);
            if (!initialized) { b = roomBounds; initialized = true; }
            else b.Encapsulate(roomBounds);
        }

        // 2. Fallback sur les BoxColliders si pas de SubmarineRoomBuilder
        if (!initialized)
        {
            BoxCollider[] cols = targetRoot.GetComponentsInChildren<BoxCollider>();
            foreach (var col in cols)
            {
                if (col.isTrigger) continue;
                Vector3 localCenter = subOrientation.InverseTransformPoint(col.transform.TransformPoint(col.center));
                Vector3 size = Vector3.Scale(col.size, col.transform.lossyScale);
                Bounds cb = new Bounds(localCenter, size);
                if (!initialized) { b = cb; initialized = true; }
                else b.Encapsulate(cb);
            }
        }

        _localSubBounds = initialized ? b : new Bounds(Vector3.zero, Vector3.one * 5f);
    }

    private void UpdateHoloSubVisual()
    {
        if (holoSubBox == null) return;

        // Nettoie les anciens blocs s'il y en a déjà
        for (int i = holoSubBox.childCount - 1; i >= 0; i--)
        {
            Destroy(holoSubBox.GetChild(i).gameObject);
        }

        // Désactive le MeshRenderer du cube englobant parent (on s'en sert juste de conteneur)
        if (holoSubBox.TryGetComponent<MeshRenderer>(out var parentMr))
            parentMr.enabled = false;
        if (holoSubBox.TryGetComponent<Collider>(out var parentCol))
            Destroy(parentCol);

        // On remet le conteneur à l'origine avec une échelle de (1, 1, 1)
        holoSubBox.localPosition = Vector3.zero;
        holoSubBox.localRotation = Quaternion.identity;
        holoSubBox.localScale = Vector3.one;

        float scale = hologramRadius / scanRange;
        Transform targetRoot = subBuilder != null ? subBuilder.transform : subOrientation;
        SubmarineRoomBuilder[] rooms = targetRoot.GetComponentsInChildren<SubmarineRoomBuilder>();

        foreach (var room in rooms)
        {
            Vector3 localPos = subOrientation.InverseTransformPoint(room.transform.position);
            Vector3 size = room.roomSize;

            // Ajoute l'épaisseur de la coque extérieure
            if (subBuilder != null)
                size += Vector3.one * subBuilder.wallThickness;

            GameObject miniRoom = GameObject.CreatePrimitive(PrimitiveType.Cube);
            miniRoom.name = $"Holo_{room.name}";
            miniRoom.transform.SetParent(holoSubBox, false);

            miniRoom.transform.localPosition = localPos * scale;
            miniRoom.transform.localRotation = Quaternion.identity;
            miniRoom.transform.localScale = size * scale;

            // Pas de collider sur l'hologramme
            if (miniRoom.TryGetComponent<BoxCollider>(out var col))
                Destroy(col);

            if (holoSubMaterial != null && miniRoom.TryGetComponent<MeshRenderer>(out var mr))
                mr.sharedMaterial = holoSubMaterial;
        }
    }

    private void ConfigureParticleSystem()
    {
        if (pointCloudPS == null) return;

        var main = pointCloudPS.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Custom;
        main.customSimulationSpace = hologramOrigin;
        main.maxParticles = raysPerPing * 3;
        main.startSpeed = 0f;
        main.loop = true;

        var emission = pointCloudPS.emission;
        emission.enabled = false;

        var colorOverLifetime = pointCloudPS.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) }
        );
        colorOverLifetime.color = grad;
        
        ApplyRoundParticleTexture();
    }

    private void Update()
    {
        HandleSonarRotation();
        
        _pingTimer -= Time.deltaTime;
        if (_pingTimer <= 0f)
        {
            _pingTimer = pingInterval;
            Trigger3DPing();
        }

        if (_isSweeping)
        {
            float prevR = _currentSweepRadius;
            _currentSweepRadius += sweepSpeed * Time.deltaTime;

            EmitSweepHits(prevR, _currentSweepRadius);

            if (_currentSweepRadius >= scanRange)
                _isSweeping = false;
        }
    }

    private void Trigger3DPing()
    {
        _currentSweepRadius = 0f;
        _isSweeping = true;

        // Centre réel de la coque du sous-marin en espace monde
        Vector3 worldSubCenter = subOrientation.TransformPoint(_localSubBounds.center);

        for (int i = 0; i < raysPerPing; i++)
        {
            Vector3 localDir = _sphereDirs[i];
            Vector3 worldDir = subOrientation.TransformDirection(localDir);

            // On part de la surface de la coque dans cette direction (pas du centre)
            // pour ne jamais rater un mur collé au sous-marin et éviter de toucher sa propre coque
            float hullExtent = GetHullDistanceInDirection(localDir);
            Vector3 rayStart = worldSubCenter + worldDir * (hullExtent + 0.1f);
            float remainingRange = Mathf.Max(0f, scanRange - hullExtent);

            if (Physics.Raycast(rayStart, worldDir, out RaycastHit hit, remainingRange, terrainLayer))
            {
                Vector3 localHit = subOrientation.InverseTransformPoint(hit.point);

                _hits[i] = new ScanHit
                {
                    localOffset = localHit,
                    distanceFromCenter = hit.distance + hullExtent,
                    distanceFromHull = hit.distance, // Vraie distance entre la coque et la roche !
                    hit = true,
                    emitted = false
                };
            }
            else
            {
                _hits[i].hit = false;
                _hits[i].emitted = true;
            }
        }
    }

    /// <summary>
    /// Distance approximative entre le centre de la coque et son bord dans la direction localDir.
    /// </summary>
    private float GetHullDistanceInDirection(Vector3 localDir)
    {
        Vector3 ext = _localSubBounds.extents;
        float tx = Mathf.Abs(localDir.x) > 0.0001f ? ext.x / Mathf.Abs(localDir.x) : float.MaxValue;
        float ty = Mathf.Abs(localDir.y) > 0.0001f ? ext.y / Mathf.Abs(localDir.y) : float.MaxValue;
        float tz = Mathf.Abs(localDir.z) > 0.0001f ? ext.z / Mathf.Abs(localDir.z) : float.MaxValue;
        return Mathf.Min(tx, Mathf.Min(ty, tz));
    }

    private void EmitSweepHits(float prevR, float currR)
    {
        if (pointCloudPS == null) return;

        float scale = hologramRadius / scanRange;

        for (int i = 0; i < _hits.Length; i++)
        {
            if (!_hits[i].hit || _hits[i].emitted) continue;

            if (_hits[i].distanceFromCenter <= currR)
            {
                Vector3 holoPos = _hits[i].localOffset * scale;

                // Alerte rouge basée sur la distance RÉELLE à la coque
                float t = Mathf.Clamp01(_hits[i].distanceFromHull / (dangerDistanceFromHull * 4f));
                Color col = Color.Lerp(nearColor, farColor, t);

                var emitParams = new ParticleSystem.EmitParams
                {
                    position = holoPos,
                    startColor = col,
                    startSize = pointSize,
                    startLifetime = pointLifetime
                };

                pointCloudPS.Emit(emitParams, 1);
                _hits[i].emitted = true;
            }
        }
    }

    private Vector3[] GenerateFibonacciSphere(int samples)
    {
        Vector3[] points = new Vector3[samples];
        float phi = Mathf.PI * (3f - Mathf.Sqrt(5f));

        for (int i = 0; i < samples; i++)
        {
            float y = 1f - (i / (float)(samples - 1)) * 2f;
            float radius = Mathf.Sqrt(1f - y * y);
            float theta = phi * i;
            points[i] = new Vector3(Mathf.Cos(theta) * radius, y, Mathf.Sin(theta) * radius);
        }

        return points;
    }
    
    public void SetRotating(bool state)
    {
        _isRotating = state;
    }

    private void HandleSonarRotation()
    {
        if (!_isRotating || hologramOrigin == null || Mouse.current == null) return;

        Vector2 delta = Mouse.current.delta.ReadValue();
        _currentYaw -= delta.x * rotateSpeed * 0.01f;
        _currentPitch = Mathf.Clamp(_currentPitch + delta.y * rotateSpeed * 0.01f, minPitch, maxPitch);

        hologramOrigin.localRotation = Quaternion.Euler(_currentPitch, _currentYaw, 0f);
    }
    
    private void ApplyRoundParticleTexture()
    {
        if (pointCloudPS == null) return;

        var renderer = pointCloudPS.GetComponent<ParticleSystemRenderer>();
        if (renderer == null) return;

        int size = 64;
        Texture2D circleTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float center = (size - 1) * 0.5f;
        float radius = size * 0.45f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                // Bord net avec un léger anti-aliasing pour un rendu lisse
                float alpha = Mathf.Clamp01(radius - dist);
                circleTex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        circleTex.Apply();

        // Applique la texture ronde au Material existant (instancié pour ne pas modifier l'asset)
        renderer.material.mainTexture = circleTex;
    }
}