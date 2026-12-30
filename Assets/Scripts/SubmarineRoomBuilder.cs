using UnityEngine;
using System.Collections.Generic;

[ExecuteInEditMode]
public class SubmarineRoomBuilder : MonoBehaviour
{
    [Header("Dimensions intérieures de la salle")]
    public Vector3 roomSize = new Vector3(4f, 3f, 6f);

    [Header("Alignement Grille (Éditeur)")]
    public bool snapToWaterGrid = true;

    public float fallbackCellSize = 0.5f; // Utilisé si aucun SubmarineBuilderManager parent n'est trouvé

    [Header("Prefab par défaut (glisse ta prefab ici depuis Project)")]
    public GameObject defaultDoorPrefab;
    public GameObject defaultSasPrefab; // Optionnel si tu as une prefab visuelle différente pour les sas

    [Header("Type de chaque face")] public WallType leftWall = WallType.ExteriorHull;
    public WallType rightWall = WallType.ExteriorHull;
    public WallType frontWall = WallType.ExteriorHull;
    public WallType backWall = WallType.ExteriorHull;
    public WallType floor = WallType.ExteriorHull;
    public WallType ceiling = WallType.ExteriorHull;

    [System.Serializable]
    public class DoorPlacement
    {
        public enum WallSide
        {
            Left,
            Right,
            Front,
            Back,
            Floor,
            Ceiling
        }

        public WallSide side = WallSide.Front;

        [Tooltip("Décalage sur le mur (ou sur X pour un sas), en nombre de cellules")]
        public int offsetCells = 0;

        [Tooltip("Décalage sur Z (utilisé uniquement pour Floor / Ceiling / Sas), en nombre de cellules")]
        public int offsetCellsZ = 0;

        [Tooltip("Largeur (ou taille X pour un sas) en nombre de cellules")]
        public int widthCells = 2;

        [Tooltip("Hauteur (ou taille Z pour un sas) en nombre de cellules")]
        public int heightCells = 4;

        [Tooltip("Référence vers le GameObject WaterDoor (porte ou sas) à positionner")]
        public WaterDoor doorInstance;

        public bool IsSas => side == WallSide.Floor || side == WallSide.Ceiling;
    }

    [Header("Portes (alignées sur la grille)")]
    public List<DoorPlacement> doors = new List<DoorPlacement>();

    public enum WallType
    {
        None,
        ExteriorHull, // Donne sur l'océan -> peut avoir une brèche
        InteriorWall // Cloison interne entre deux salles -> pas de brèche
    }

    [Header("Visuels (Cubes)")] public bool generateVisuals = true;
    public Material wallMaterial;
    public Material floorMaterial;
    public Material ceilingMaterial;

    [Header("Debug / Éditeur")] public bool showGizmos = true;

    private SubmarineBuilderManager _manager;

    private void OnValidate()
    {
        if (!snapToWaterGrid) return;

        float step = GetCellSize();
        roomSize.x = Mathf.Max(step, Mathf.Round(roomSize.x / step) * step);
        roomSize.y = Mathf.Max(step, Mathf.Round(roomSize.y / step) * step);
        roomSize.z = Mathf.Max(step, Mathf.Round(roomSize.z / step) * step);

        // false = on déplace/redimensionne seulement les portes déjà instanciées
        AlignDoorsToGrid(false);
    }

    private void Update()
    {
        // En mode Éditeur uniquement : aligne aussi la position quand tu déplaces la salle à la souris
        if (Application.isPlaying || !snapToWaterGrid) return;
        if (!transform.hasChanged) return;

        float step = GetCellSize();
        Vector3 half = roomSize * 0.5f;

        Vector3 localPos = (_manager != null)
            ? _manager.transform.InverseTransformPoint(transform.position)
            : transform.localPosition;

        // Aligne les bords (min) sur la grille pour que les tailles impaires ne soient pas à cheval
        Vector3 snappedMin = new Vector3(
            Mathf.Round((localPos.x - half.x) / step) * step,
            Mathf.Round((localPos.y - half.y) / step) * step,
            Mathf.Round((localPos.z - half.z) / step) * step
        );

        Vector3 targetLocalPos = snappedMin + half;

        if (_manager != null)
            transform.position = _manager.transform.TransformPoint(targetLocalPos);
        else
            transform.localPosition = targetLocalPos;

        transform.hasChanged = false;
    }

    private float GetCellSize()
    {
        if (_manager == null)
            _manager = GetComponentInParent<SubmarineBuilderManager>();

        float cell = (_manager != null) ? _manager.waterCellSize : fallbackCellSize;
        return Mathf.Max(0.05f, cell);
    }

    [ContextMenu("Générer / Mettre à jour l'intérieur de la salle")]
    public void BuildRoom()
    {
        // Trigger intérieur de la salle (utile pour détecter le joueur / les sons / les zones)
        BoxCollider roomTrigger = GetComponent<BoxCollider>();
        if (roomTrigger == null) roomTrigger = gameObject.AddComponent<BoxCollider>();
        roomTrigger.isTrigger = true;
        roomTrigger.center = Vector3.zero;
        roomTrigger.size = roomSize;

        // Nettoyage des anciens objets d'eau s'ils existent encore
        DestroyChildIfExists("WaterPlane");
        DestroyChildIfExists("FullLocalY");
        AlignDoorsToGrid(true);
    }

    [ContextMenu("Supprimer la génération")]
    [ContextMenu("Supprimer la génération")]
    public void ClearRoom()
    {
        DestroyChildIfExists("WaterPlane");
        DestroyChildIfExists("FullLocalY");

        // Détruit les portes et sas générés et vide les références
        if (doors != null)
        {
            foreach (var d in doors)
            {
                if (d != null && d.doorInstance != null)
                {
                    DestroyImmediate(d.doorInstance.gameObject);
                    d.doorInstance = null;
                }
            }
        }

        // Sécurité : supprime d'éventuelles instances restantes non référencées
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name == "Door_Instance" || child.name == "Sas_Instance")
            {
                DestroyImmediate(child.gameObject);
            }
        }

        if (TryGetComponent<BoxCollider>(out var roomTrigger))
        {
            DestroyImmediate(roomTrigger);
        }
    }

    private void DestroyChildIfExists(string childName)
    {
        Transform child = transform.Find(childName);
        if (child != null)
        {
            DestroyImmediate(child.gameObject);
        }
    }

    public void AlignDoorsToGrid(bool spawnIfMissing = false)
    {
        if (doors == null || doors.Count == 0) return;

        float step = GetCellSize();
        float thickness = (_manager != null) ? _manager.wallThickness : 0.25f;

        foreach (var d in doors)
        {
            if (d == null) continue;

            // Si aucune instance dans la scène et qu'on autorise le spawn, on instancie la prefab
            if (d.doorInstance == null && spawnIfMissing)
            {
                GameObject prefabToUse = d.IsSas
                    ? (defaultSasPrefab != null ? defaultSasPrefab : defaultDoorPrefab)
                    : defaultDoorPrefab;

                if (prefabToUse != null)
                {
                    GameObject go;
#if UNITY_EDITOR
                    go = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefabToUse, transform);
#else
                    go = Instantiate(prefabToUse, transform);
#endif
                    go.name = d.IsSas ? "Sas_Instance" : "Door_Instance";

                    // Récupère WaterDoor sur la racine ou dans un enfant
                    d.doorInstance = go.GetComponentInChildren<WaterDoor>();
                    if (d.doorInstance == null)
                    {
                        Debug.LogWarning(
                            $"[SubmarineRoomBuilder] Le prefab {prefabToUse.name} n'a pas de script WaterDoor !");
                    }
                }
            }

            if (d.doorInstance == null) continue;

            // Positionnement, rotation et taille exacte sur la grille
            GetOpeningTransform(d, step, out Vector3 localPos, out Quaternion localRot, out _, out Vector2 openingSize);

            if (d.doorInstance.transform.parent != transform)
                d.doorInstance.transform.SetParent(transform, false);

            d.doorInstance.transform.localPosition = localPos;
            d.doorInstance.transform.localRotation = localRot;
            d.doorInstance.SetOpeningSize(openingSize, thickness, d.IsSas);
        }
    }

    private void OnDrawGizmos()
        {
            if (!showGizmos) return;

            // 1. Volume de la salle
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0f, 0.7f, 1f, 0.25f);
            Gizmos.DrawCube(Vector3.zero, roomSize);
            Gizmos.color = new Color(0f, 0.7f, 1f, 1f);
            Gizmos.DrawWireCube(Vector3.zero, roomSize);

            // 2. Aperçu visuel de chaque porte et sas
            if (doors == null || doors.Count == 0) return;

            float step = GetCellSize();
            foreach (var d in doors)
            {
                if (d == null) continue;

                GetOpeningTransform(d, step, out Vector3 localPos, out Quaternion localRot, out Vector3 localScale,
                    out _);

                Matrix4x4 prevMatrix = Gizmos.matrix;
                Gizmos.matrix = transform.localToWorldMatrix * Matrix4x4.TRS(localPos, localRot, Vector3.one);

                // Vert = Sas horizontal (Floor/Ceiling) | Orange = Porte verticale
                Color baseColor = d.IsSas ? new Color(0.1f, 1f, 0.35f) : new Color(1f, 0.65f, 0.1f);

                // Plus opaque si l'instance WaterDoor n'est pas encore assignée (pour attirer l'oeil)
                float alpha = (d.doorInstance == null) ? 0.55f : 0.25f;

                Gizmos.color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
                Gizmos.DrawCube(Vector3.zero, localScale);

                Gizmos.color = baseColor;
                Gizmos.DrawWireCube(Vector3.zero, localScale);

                Gizmos.matrix = prevMatrix;
            }
        }

        private void GetOpeningTransform(DoorPlacement d, float step, out Vector3 localPos, out Quaternion localRot,
            out Vector3 localScale, out Vector2 openingSize)
        {
            Vector3 half = roomSize * 0.5f;
            float thickness = (_manager != null) ? _manager.wallThickness : 0.25f;

            d.widthCells = Mathf.Max(1, d.widthCells);
            d.heightCells = Mathf.Max(1, d.heightCells);

            if (d.IsSas)
            {
                float sasW = Mathf.Min(d.widthCells * step, roomSize.x);
                float sasD = Mathf.Min(d.heightCells * step, roomSize.z);

                float maxOffsetX = Mathf.Max(0f, (roomSize.x - sasW) * 0.5f);
                float maxOffsetZ = Mathf.Max(0f, (roomSize.z - sasD) * 0.5f);

                float posX = Mathf.Clamp(d.offsetCells * step, -maxOffsetX, maxOffsetX);
                float posZ = Mathf.Clamp(d.offsetCellsZ * step, -maxOffsetZ, maxOffsetZ);
                float posY = (d.side == DoorPlacement.WallSide.Ceiling) ? half.y : -half.y;

                localPos = new Vector3(posX, posY, posZ);
                localRot = Quaternion.identity;
                localScale = new Vector3(sasW, thickness, sasD);
                openingSize = new Vector2(sasW, sasD);
                return;
            }

            // Porte verticale (Left, Right, Front, Back)
            float doorW = d.widthCells * step;
            float doorH = Mathf.Min(d.heightCells * step, roomSize.y);
            float centerY = -half.y + doorH * 0.5f;

            float wallLength = (d.side == DoorPlacement.WallSide.Left || d.side == DoorPlacement.WallSide.Right)
                ? roomSize.z
                : roomSize.x;

            float maxOffset = Mathf.Max(0f, (wallLength - doorW) * 0.5f);
            float offsetMeters = Mathf.Clamp(d.offsetCells * step, -maxOffset, maxOffset);

            localPos = Vector3.zero;
            localRot = Quaternion.identity;

            switch (d.side)
            {
                case DoorPlacement.WallSide.Front:
                    localPos = new Vector3(offsetMeters, centerY, half.z);
                    localRot = Quaternion.Euler(0f, 0f, 0f);
                    break;
                case DoorPlacement.WallSide.Back:
                    localPos = new Vector3(offsetMeters, centerY, -half.z);
                    localRot = Quaternion.Euler(0f, 180f, 0f);
                    break;
                case DoorPlacement.WallSide.Right:
                    localPos = new Vector3(half.x, centerY, offsetMeters);
                    localRot = Quaternion.Euler(0f, 90f, 0f);
                    break;
                case DoorPlacement.WallSide.Left:
                    localPos = new Vector3(-half.x, centerY, offsetMeters);
                    localRot = Quaternion.Euler(0f, -90f, 0f);
                    break;
            }

            localScale = new Vector3(doorW, doorH, thickness);
            openingSize = new Vector2(doorW, doorH);
        }
    }