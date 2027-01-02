using System.Collections.Generic;
using UnityEngine;
using MarchingCubesProject;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
public class BarotraumaCaveGenerator : MonoBehaviour
{
    [Header("Taille du Monde (Voxels)")]
    [Tooltip("Augmente voxelSize plutôt que sizeX/Y/Z pour agrandir la grotte sans faire ramer Unity.")]
    public int sizeX = 64;

    public int sizeY = 80;
    public int sizeZ = 500;
    public float voxelSize = 3f; // 3m par voxel = une grotte de 240m x 192m x 144m !

    [Header("Tracé des Tunnels (Virages)")]
    public int tunnelSteps = 16; // Plus de segments = plus de virages

    public float segmentLength = 25f; // Longueur de chaque virage
    public float minRadius = 10f; // Rayon minimum (largeur pour le sous-marin)
    public float maxRadius = 20f; // Grandes cavernes / poches d'eau
    public bool mode2_5D = false;
    public float wideCavernMultiplier = 1.8f; // Multiplicateur pour les grandes salles

    [Header("Relief de la roche (Organique)")]
    public float noiseScale = 0.03f; // Forme globale des rochers

    public float noiseStrength = 8f; // Amplitude du relief principal
    public float detailNoiseScale = 0.12f; // Petites aspérités et fissures
    public float detailNoiseStrength = 2.5f;
    public float smoothBlend = 10f; // Arrondit la jonction entre les tunnels et les salles

    [Header("Grandes Cavernes")] [Range(0f, 1f)]
    public float cavernChance = 0.35f; // 35% de chance d'avoir une grande salle

    public float cavernMultiplier = 2.2f; // Taille de la salle par rapport au tunnel

    [Header("Décoration (Props)")] public GameObject[] wallProps;
    public int propsCount = 80;

    [Header("Référence du Sous-Marin")] public GameObject submarine; // Glisse ton prefab ou objet sous-marin ici
    public float clearanceMargin = 4f; // Marge de sécurité autour du sous-marin (en mètres)

    [Header("Salles de Départ et d'Arrivée")]
    public float startEndRoomMultiplier = 2.5f; // Taille de la salle par rapport à maxRadius

    private struct Segment
    {
        public Vector3 a, b;
        public float radius;
    }

    private List<Segment> tunnels = new List<Segment>();
    private Vector3 spawnOffset;

    void Start()
    {
        GenerateCave();
    }

    [ContextMenu("Regénérer la grotte")]
    public void GenerateCave()
    {
        ClearProps();
        CalculateSafeRadiiFromSubmarine();
        GenerateTunnelSkeleton();

        float[] densities = CalculateDensities1D();

        Marching marching = new MarchingCubes(0f);
        List<Vector3> verts = new List<Vector3>();
        List<int> indices = new List<int>();

        marching.Generate(densities, sizeX, sizeY, sizeZ, verts, indices);

        Vector3 offset = new Vector3(sizeX, sizeY, sizeZ) * voxelSize * 0.5f;
        for (int i = 0; i < verts.Count; i++)
        {
            verts[i] = (verts[i] * voxelSize) - spawnOffset;
        }

        Mesh caveMesh = new Mesh();
        caveMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        caveMesh.SetVertices(verts);
        caveMesh.SetTriangles(indices, 0);
        caveMesh.RecalculateNormals();

        GetComponent<MeshFilter>().mesh = caveMesh;
        GetComponent<MeshCollider>().sharedMesh = caveMesh;

        SpawnProps();
    }

    void GenerateTunnelSkeleton()
    {
        tunnels.Clear();
        Vector3 worldSize = new Vector3(sizeX, sizeY, sizeZ) * voxelSize;

        // Vrai rayon max d'une salle (en comptant le bruit et le lissage + 3 voxels de sécurité)
        float maxRoomRadius = maxRadius * Mathf.Max(cavernMultiplier, startEndRoomMultiplier);
        float fullSafetyMargin = maxRoomRadius + noiseStrength + smoothBlend + (voxelSize * 3f);

        // Les marges ne dépendent plus du % de la grille, mais de la vraie taille des salles !
        float marginX = Mathf.Min(fullSafetyMargin, worldSize.x * 0.45f);
        float marginY = Mathf.Min(fullSafetyMargin, worldSize.y * 0.45f);
        float marginZ = Mathf.Min(fullSafetyMargin, worldSize.z * 0.2f);
        
        float usableZ = worldSize.z - (marginZ * 2f);
        float stepZ = usableZ / Mathf.Max(1, tunnelSteps);

        // Départ au centre en X/Y, au tout début en Z
        Vector3 current = new Vector3(worldSize.x * 0.5f, worldSize.y * 0.5f, marginZ);

        // On mémorise l'offset pour que le point de départ soit exactement à (0, 0, 0) dans la scène
        spawnOffset = current;

        float directionY = 1f; // Alterne entre montée (+1) et descente (-1)

        for (int i = 0; i < tunnelSteps; i++)
        {
            float z = marginZ + (i + 1) * stepZ;

            // Vrai virage vertical : on force un changement d'altitude marqué à chaque segment
            float minY = marginY;
            float maxY = worldSize.y - marginY;
            float amplitudeY = (maxY - minY) * Random.Range(0.35f, 0.9f);

            float y = current.y + directionY * amplitudeY;
            y = Mathf.Clamp(y, minY, maxY);

            // On inverse la direction pour créer des montées/descentes en S
            if (Random.value < 0.75f || y <= minY + 1f || y >= maxY - 1f)
            {
                directionY *= -1f;
            }

            // Virage horizontal (X) uniquement si mode2_5D est décoché
            float x = mode2_5D
                ? worldSize.x * 0.5f
                : Mathf.Clamp(current.x + Random.Range(-worldSize.x * 0.35f, worldSize.x * 0.35f), marginX,
                    worldSize.x - marginX);

            Vector3 next = new Vector3(x, y, z);
            float radius;
            // Une chance sur 3 (selon cavernChance) de créer une grande caverne ouverte
            if (Random.value < cavernChance)
            {
                radius = maxRadius * Random.Range(1.3f, cavernMultiplier);
            }
            else
            {
                radius = Random.Range(minRadius, maxRadius);
            }

            tunnels.Add(new Segment { a = current, b = next, radius = radius });
            current = next;
        }

        // 1. Grande salle au DÉPART (centrée sur le tout premier point = spawnOffset = (0, 0, 0))
        float startEndRadius = maxRadius * startEndRoomMultiplier;
        tunnels.Add(new Segment { a = spawnOffset, b = spawnOffset, radius = startEndRadius });

        // 2. Grande salle à l'ARRIVÉE (centrée sur le tout dernier point `current`)
        tunnels.Add(new Segment { a = current, b = current, radius = startEndRadius });
    }

    float[] CalculateDensities1D()
    {
        float[] densities = new float[sizeX * sizeY * sizeZ];

        for (int x = 0; x < sizeX; x++)
        {
            for (int y = 0; y < sizeY; y++)
            {
                for (int z = 0; z < sizeZ; z++)
                {
                    int idx = x + y * sizeX + z * sizeX * sizeY;

                    if (x == 0 || x == sizeX - 1 || y == 0 || y == sizeY - 1 || z == 0 || z == sizeZ - 1)
                    {
                        densities[idx] = 10f;
                        continue;
                    }

                    Vector3 worldPos = new Vector3(x, y, z) * voxelSize;
                    float dist = 1000f;

                    foreach (var seg in tunnels)
                    {
                        float d = DistanceToSegment(worldPos, seg.a, seg.b) - seg.radius;
                        dist = SmoothMin(dist, d, smoothBlend);
                    }

                    // Couche 1 & 2 (inchangées)
                    float n1 = Mathf.PerlinNoise(worldPos.x * noiseScale, worldPos.y * noiseScale);
                    float n2 = Mathf.PerlinNoise(worldPos.y * noiseScale, worldPos.z * noiseScale);
                    float n3 = Mathf.PerlinNoise(worldPos.x * noiseScale, worldPos.z * noiseScale);
                    float mainNoise = ((n1 + n2 + n3) / 3f - 0.5f) * 2f * noiseStrength;

                    float d1 = Mathf.PerlinNoise(worldPos.x * detailNoiseScale + 50f, worldPos.y * detailNoiseScale);
                    float d2 = Mathf.PerlinNoise(worldPos.y * detailNoiseScale, worldPos.z * detailNoiseScale + 50f);
                    float detailNoise = ((d1 + d2) / 2f - 0.5f) * 2f * detailNoiseStrength;

                    // Fondu doux vers la roche près des bords de la grille (évite les murs plats)
                    int distToBorder = Mathf.Min(
                        Mathf.Min(x, sizeX - 1 - x),
                        Mathf.Min(Mathf.Min(y, sizeY - 1 - y), Mathf.Min(z, sizeZ - 1 - z))
                    );
                    float borderPush = distToBorder < 6 ? (6 - distToBorder) * voxelSize * 1.5f : 0f;

                    densities[idx] = dist + mainNoise + detailNoise + borderPush;
                }
            }
        }

        return densities;
    }

    // Fonction magique de fusion douce (Polynomial Smooth Min)
    float SmoothMin(float a, float b, float k)
    {
        float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k);
        return Mathf.Lerp(b, a, h) - k * h * (1f - h);
    }

    float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float sqrLen = ab.sqrMagnitude;
        if (sqrLen < 0.0001f)
            return Vector3.Distance(p, a);

        Vector3 ap = p - a;
        float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / sqrLen);
        return Vector3.Distance(p, a + t * ab);
    }

    void SpawnProps()
    {
        if (wallProps == null || wallProps.Length == 0) return;

        for (int i = 0; i < propsCount; i++)
        {
            Segment seg = tunnels[Random.Range(0, tunnels.Count)];
            Vector3 origin = Vector3.Lerp(seg.a, seg.b, Random.value) - spawnOffset + transform.position;
            Vector3 dir = Random.onUnitSphere;
            if (mode2_5D) dir.z *= 0.3f;

            if (Physics.Raycast(origin, dir, out RaycastHit hit, seg.radius * 2.5f))
            {
                GameObject prefab = wallProps[Random.Range(0, wallProps.Length)];
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, hit.normal);
                Instantiate(prefab, hit.point, rot, transform);
            }
        }
    }

    void ClearProps()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            DestroyImmediate(transform.GetChild(i).gameObject);
        }
    }

    void CalculateSafeRadiiFromSubmarine()
    {
        if (submarine == null) return;

        Bounds bounds = GetObjectBounds(submarine);
        Vector3 size = bounds.size;

        // Diamètre de la section (hauteur/largeur en diagonale pour permettre de manœuvrer)
        float subRadius = Mathf.Sqrt(size.y * size.y + size.z * size.z) * 0.5f;

        // On ajoute la marge de manœuvre ET le noiseStrength (pour compenser les rochers qui ressortent)
        minRadius = subRadius + clearanceMargin + noiseStrength;
        maxRadius = minRadius * wideCavernMultiplier;

        // On s'assure aussi que la longueur d'un segment est cohérente avec la taille du sous-marin
        if (segmentLength < size.x * 1.5f)
        {
            segmentLength = size.x * 1.5f;
        }
    }

    Bounds GetObjectBounds(GameObject target)
    {
        // On privilégie les Colliders (physique réelle du sous-marin)
        Collider[] colliders = target.GetComponentsInChildren<Collider>();
        if (colliders.Length > 0)
        {
            Bounds b = colliders[0].bounds;
            for (int i = 1; i < colliders.Length; i++)
                b.Encapsulate(colliders[i].bounds);
            return b;
        }

        // Sinon on se rabat sur les Renderers (visuel)
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);
            return b;
        }

        return new Bounds(target.transform.position, Vector3.one * 5f);
    }

    // Visualise le squelette du tunnel dans la vue Scene (très pratique pour régler les virages !)
    void OnDrawGizmosSelected()
    {
        if (tunnels == null) return;
        Gizmos.color = Color.cyan;
        foreach (var seg in tunnels)
        {
            Gizmos.DrawLine(transform.position + seg.a - spawnOffset, transform.position + seg.b - spawnOffset);
            Gizmos.DrawWireSphere(transform.position + seg.b - spawnOffset, seg.radius * 0.25f);
        }
    }
}