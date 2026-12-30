using UnityEngine;

public class SubmarineWaterGrid : MonoBehaviour
{
    [Header("Grille")] public int width = 40; // Cellules sur X
    public int depth = 20; // Cellules sur Z
    public float cellSize = 0.5f; // Taille d'une cellule en mètres
    public Vector3 originLocal; // Coin min (X, Y sol, Z) en local du manager

    [Header("Physique")] public float gravity = 9.81f;
    public float damping = 0.98f; // Amortissement des vagues (0.98 = très visqueux, 0.998 = très vif)
    public float pipeFactor = 6f; // Vitesse de propagation

    [Header("Auto-Dimensionnement")] 
    public bool autoFitToStructure = true;
    public float boundsPadding = 0.25f; // Petite marge autour de la coque
    public float floorOffsetY = 0.05f; // Décalage vertical léger au-dessus du sol

    [Header("Étage (filtre vertical en local)")]
    public float floorMinY = 0f; // Bas de cet étage (en local de la grille)

    public float floorMaxY = 2.8f; // Haut de cet étage (plafond)

    [Header("Océan (extérieur)")] 
    public float oceanWaterHeight = 20f; // Hauteur de pression de l'océan
    public float oceanFlowMultiplier = 10f; // Multiplicateur de flux quand une porte s'ouvre sur l'océan

    [Header("Étage (filtre vertical en local)")]
    public float ceilingMargin = 0f; // 0f = colle pile au plafond (floorMaxY - floorMinY)

    [Header("Couplage Vertical")] public SubmarineWaterGrid lowerGrid; // Grille de l'étage en dessous (null si étage 0)
    public SubmarineWaterGrid upperGrid; // Grille de l'étage au-dessus (null si dernier étage)
    [Range(1f, 20f)] public float verticalFlowRate = 8f; // Vitesse de chute/montée à travers un sas ouvert
    
    // True = une trappe est ouverte au plafond de cette cellule (l'eau peut monter vers upperGrid / descendre depuis upperGrid)
    [HideInInspector] public bool[] isCeilingOpen;

    public bool[] isOcean;
    
    // Tableaux plats (z * width + x) pour de meilleures perfs
    public float[] waterHeight;
    public bool[] isSolid; // True = mur ou porte fermée

    // Flux sortants vers Right(+X), Left(-X), Forward(+Z), Back(-Z)
    private float[] _fluxR, _fluxL, _fluxF, _fluxB;

    private Mesh _mesh;
    private Vector3[] _verts;
    private int[] _tris;

    private MeshRenderer _mr;
    private System.Collections.Generic.List<int> _activeTris = new System.Collections.Generic.List<int>();
    private System.Collections.Generic.List<Vector3> _msVerts = new System.Collections.Generic.List<Vector3>();
    private System.Collections.Generic.List<Vector2> _msUVs = new System.Collections.Generic.List<Vector2>();
    private System.Collections.Generic.List<int> _msTris = new System.Collections.Generic.List<int>();
    private float[] _cornerHeight; // Hauteur interpolée de chaque sommet de la grille
    private float[] _smoothCornerHeight;
    private float[] _blurredHeight;
    private float smoothSpeed = 6f; // Plus bas = plus fluide, plus haut = plus réactif
    private System.Collections.Generic.Queue<int> _bfsQueue = new System.Collections.Generic.Queue<int>();
    private bool[] _bfsVisited;

    private void Awake()
    {
        if (mergedStructure == null && transform.parent != null)
            mergedStructure = transform.parent.Find("Merged_Structure");

        if (autoFitToStructure)
            AutoFitBoundsFromStructure();


        int count = width * depth;
        waterHeight = new float[count];
        isSolid = new bool[count];
        _fluxR = new float[count];
        _fluxL = new float[count];
        _fluxF = new float[count];
        _fluxB = new float[count];
        isCeilingOpen = new bool[count];

        BuildMesh();
        BakeWallsFromStructure();

        _mr = GetComponent<MeshRenderer>();
        if (_mr != null) _mr.enabled = false;
    }

    private void BuildMesh()
    {
        _mesh = new Mesh { name = "SimulatedWaterMesh" };
        _verts = new Vector3[(width + 1) * (depth + 1)];
        Vector2[] uvs = new Vector2[_verts.Length];
        _tris = new int[width * depth * 6];

        for (int z = 0; z <= depth; z++)
        {
            for (int x = 0; x <= width; x++)
            {
                int i = z * (width + 1) + x;
                _verts[i] = originLocal + new Vector3(x * cellSize, 0f, z * cellSize);
                uvs[i] = new Vector2((float)x / width, (float)z / depth);
            }
        }

        int ti = 0;
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int v = z * (width + 1) + x;
                _tris[ti++] = v;
                _tris[ti++] = v + width + 1;
                _tris[ti++] = v + 1;
                _tris[ti++] = v + 1;
                _tris[ti++] = v + width + 1;
                _tris[ti++] = v + width + 2;
            }
        }

        _mesh.vertices = _verts;
        _mesh.uv = uvs;
        _mesh.triangles = _tris;
        GetComponent<MeshFilter>().mesh = _mesh;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        // Gravité exprimée dans le repère local du sous-marin (gère le tangage et le roulis !)
        Vector3 localDown = transform.InverseTransformDirection(Vector3.down);
        float tiltX = -localDown.x * cellSize; // Pente apparente sur X
        float tiltZ = -localDown.z * cellSize; // Pente apparente sur Z


        SimulateStep(dt, tiltX, tiltZ);
        //SimulateVerticalExchange(dt);
        UpdateMeshVertices();
    }

    private void SimulateStep(float dt, float tiltX, float tiltZ)
    {
        // On ignore les paramètres passés et on lit l'inclinaison réelle de la grille
        // Signe négatif : l'eau descend vers le côté le plus bas
        float slopeX = Mathf.Clamp(-transform.right.y, -0.5f, 0.5f) * cellSize;
        float slopeZ = Mathf.Clamp(-transform.forward.y, -0.5f, 0.5f) * cellSize;

        float accel = dt * pipeFactor * gravity / cellSize;
        float maxWaterH = Mathf.Max(0.1f, (floorMaxY - floorMinY) - ceilingMargin);
        // 1. Calcul des flux sortants entre cellules voisines
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = z * width + x;

                if (isSolid[i])
                {
                    _fluxR[i] = 0f;
                    _fluxL[i] = 0f;
                    _fluxF[i] = 0f;
                    _fluxB[i] = 0f;
                    continue;
                }

                if (isSolid[i])
                {
                    _fluxR[i] = _fluxL[i] = _fluxF[i] = _fluxB[i] = 0f;
                    continue;
                }

                float h = isOcean[i] ? oceanWaterHeight : waterHeight[i];
                float cellAccel = isOcean[i] ? accel * oceanFlowMultiplier : accel;
                float fillRatio = Mathf.Clamp01(waterHeight[i] / maxWaterH);
                float slopeFactor = fillRatio >= 0.9f ? 0f : (1f - fillRatio);
                float effSlopeX = slopeX * slopeFactor;
                float effSlopeZ = slopeZ * slopeFactor;


                // Si la cellule est sèche, elle ne peut AUCUN flux sortant
                if (h <= 0.00001f)
                {
                    _fluxR[i] = 0f;
                    _fluxL[i] = 0f;
                    _fluxF[i] = 0f;
                    _fluxB[i] = 0f;
                    continue;
                }

                // Droite (+X)
                if (x + 1 < width && !isSolid[i + 1])
                {
                    float diff = (h - waterHeight[i + 1]) + effSlopeX;
                    _fluxR[i] = Mathf.Max(0f, _fluxR[i] * damping + diff * cellAccel);
                }
                else _fluxR[i] = 0f;

                // Gauche (-X)
                if (x - 1 >= 0 && !isSolid[i - 1])
                {
                    float diff = (h - waterHeight[i - 1]) - effSlopeX;
                    _fluxL[i] = Mathf.Max(0f, _fluxL[i] * damping + diff * cellAccel);
                }
                else _fluxL[i] = 0f;

                // Avant (+Z)
                if (z + 1 < depth && !isSolid[i + width])
                {
                    float diff = (h - waterHeight[i + width]) + effSlopeZ;
                    _fluxF[i] = Mathf.Max(0f, _fluxF[i] * damping + diff * cellAccel);
                }
                else _fluxF[i] = 0f;

                // Arrière (-Z)
                if (z - 1 >= 0 && !isSolid[i - width])
                {
                    float diff = (h - waterHeight[i - width]) - effSlopeZ;
                    _fluxB[i] = Mathf.Max(0f, _fluxB[i] * damping + diff * cellAccel);
                }
                else _fluxB[i] = 0f;

                // Empêche STRICTEMENT de vider plus d'eau que la cellule n'en contient
                float outSum = (_fluxR[i] + _fluxL[i] + _fluxF[i] + _fluxB[i]) * dt;
                if (outSum > h)
                {
                    float scale = h / outSum;
                    _fluxR[i] *= scale;
                    _fluxL[i] *= scale;
                    _fluxF[i] *= scale;
                    _fluxB[i] *= scale;
                }
            }
        }

        // 2. Mise à jour des hauteurs d'eau
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = z * width + x;
                if (isSolid[i]) continue;

                if (isSolid[i]) continue;
                if (isOcean[i])
                {
                    waterHeight[i] = oceanWaterHeight; // Reste toujours plein
                    continue;
                }

                float inFlow = 0f;
                if (x > 0 && !isSolid[i - 1]) inFlow += _fluxR[i - 1];
                if (x < width - 1 && !isSolid[i + 1]) inFlow += _fluxL[i + 1];
                if (z > 0 && !isSolid[i - width]) inFlow += _fluxF[i - width];
                if (z < depth - 1 && !isSolid[i + width]) inFlow += _fluxB[i + width];

                float outFlow = _fluxR[i] + _fluxL[i] + _fluxF[i] + _fluxB[i];
                //waterHeight[i] = Mathf.Clamp(waterHeight[i] + (inFlow - outFlow) * dt, 0f, maxWaterH);

                float nextH = waterHeight[i] + (inFlow - outFlow) * dt;
                waterHeight[i] = Mathf.Clamp(nextH, 0f, maxWaterH);
            }
        }
    }

    private void SimulateVerticalExchange(float dt)
    {
        // On ne traite l'échange vertical que si on a une grille au-dessus
        if (upperGrid == null || isCeilingOpen == null || upperGrid.waterHeight == null) return;

        float lowerMaxH = GetMaxWaterHeight();
        float upperMaxH = upperGrid.GetMaxWaterHeight();
        float transferSpeed = Mathf.Clamp01(verticalFlowRate * dt);

        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = z * width + x;
                if (!isCeilingOpen[i] || isSolid[i] || isOcean[i]) continue;

                // Convertit le centre de la cellule en position monde pour trouver la bonne cellule dans upperGrid
                Vector3 localPos = originLocal + new Vector3((x + 0.5f) * cellSize, 0f, (z + 0.5f) * cellSize);
                Vector3 worldPos = transform.TransformPoint(localPos);

                Vector3 uLocal = upperGrid.transform.InverseTransformPoint(worldPos) - upperGrid.originLocal;
                int ux = Mathf.Clamp(Mathf.FloorToInt(uLocal.x / upperGrid.cellSize), 0, upperGrid.width - 1);
                int uz = Mathf.Clamp(Mathf.FloorToInt(uLocal.z / upperGrid.cellSize), 0, upperGrid.depth - 1);
                int ui = uz * upperGrid.width + ux;

                if (upperGrid.isSolid[ui] || (upperGrid.isOcean != null && upperGrid.isOcean[ui])) continue;

                float hLow = waterHeight[i];
                float hUp = upperGrid.waterHeight[ui];

                // 1. DESCENTE (gravité) : si le haut a de l'eau et le bas a encore de la place
                if (hUp > 0.0001f && hLow < lowerMaxH)
                {
                    float spaceLow = lowerMaxH - hLow;
                    float flowDown = Mathf.Min(hUp, spaceLow) * transferSpeed;
                    upperGrid.waterHeight[ui] -= flowDown;
                    waterHeight[i] += flowDown;
                }
                // 2. MONTÉE (pression / trop-plein) : si le bas dépasse le plafond, l'excédent monte exactement tel quel
                else if (hLow > lowerMaxH && hUp < upperMaxH)
                {
                    float excess = hLow - lowerMaxH;
                    float spaceUp = upperMaxH - hUp;
                    float flowUp = Mathf.Min(excess, spaceUp);
                    waterHeight[i] -= flowUp;
                    upperGrid.waterHeight[ui] += flowUp;
                }
            }
        }
    }

    private void UpdateMeshVertices()
    {
        int gridVertCount = (width + 1) * (depth + 1);
        if (_cornerHeight == null || _cornerHeight.Length != gridVertCount)
        {
            _cornerHeight = new float[gridVertCount];
            _smoothCornerHeight = new float[gridVertCount];
        }

        bool hasAnyWater = false; // <-- À rajouter ici

        float maxLocalHeight = Mathf.Max(0.1f, (floorMaxY - floorMinY) - ceilingMargin);
        float wallExtend = cellSize * 0.55f;
        float iso = 0.005f;


        // 1. Calcul des hauteurs cibles + lissage temporel
        for (int z = 0; z <= depth; z++)
        {
            for (int x = 0; x <= width; x++)
            {
                float sum = 0f;
                int count = 0;

                bool hasSolidLeft = false, hasSolidRight = false;
                bool hasSolidBack = false, hasSolidFront = false;
                bool hasWaterLeft = false, hasWaterRight = false;
                bool hasWaterBack = false, hasWaterFront = false;

                for (int dz = -1; dz <= 0; dz++)
                {
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        int cx = x + dx;
                        int cz = z + dz;
                        if (cx >= 0 && cx < width && cz >= 0 && cz < depth)
                        {
                            int ci = cz * width + cx;

                            if (isSolid[ci] || isOcean[ci])
                            {
                                if (dx == -1) hasSolidLeft = true;
                                else hasSolidRight = true;

                                if (dz == -1) hasSolidBack = true;
                                else hasSolidFront = true;
                            }

                            if (isSolid[ci])
                            {
                                if (dx == -1) hasSolidLeft = true;
                                else hasSolidRight = true;

                                if (dz == -1) hasSolidBack = true;
                                else hasSolidFront = true;
                            }
                            else
                            {
                                // On inclut aussi les cellules sèches (0) dans la moyenne
                                // pour que la pente vers le sol soit progressive et jamais brutale !
                                float wh = waterHeight[ci];
                                sum += wh;
                                count++;

                                if (wh > iso)
                                {
                                    if (dx == -1) hasWaterLeft = true;
                                    else hasWaterRight = true;

                                    if (dz == -1) hasWaterBack = true;
                                    else hasWaterFront = true;
                                }
                            }
                        }
                    }
                }

                float targetH = count > 0 ? sum / count : 0f;
                int vi = z * (width + 1) + x;

                // Lissage temporel : élimine le popping et les secousses
                _smoothCornerHeight[vi] = Mathf.Lerp(_smoothCornerHeight[vi], targetH, smoothSpeed * Time.deltaTime);
                float avgH = _smoothCornerHeight[vi];
                _cornerHeight[vi] = avgH;

                if (avgH > iso) hasAnyWater = true;

                float vx = originLocal.x + x * cellSize;
                float vz = originLocal.z + z * cellSize;

                if (hasWaterLeft || hasWaterRight || hasWaterBack || hasWaterFront)
                {
                    if (hasSolidLeft && !hasWaterLeft && hasWaterRight) vx -= wallExtend;
                    else if (hasSolidRight && !hasWaterRight && hasWaterLeft) vx += wallExtend;

                    if (hasSolidBack && !hasWaterBack && hasWaterFront) vz -= wallExtend;
                    else if (hasSolidFront && !hasWaterFront && hasWaterBack) vz += wallExtend;
                }

                // Hauteur toujours continue (plus de saut binaire touchesDryOpen)
                float targetY = originLocal.y + Mathf.Clamp(avgH, 0f, maxLocalHeight);
                _verts[vi] = new Vector3(vx, targetY, vz);
            }
        }

        // Flou gaussien 3x3
        if (_blurredHeight == null || _blurredHeight.Length != gridVertCount)
            _blurredHeight = new float[gridVertCount];

        for (int z = 0; z <= depth; z++)
        {
            for (int x = 0; x <= width; x++)
            {
                float sum = 0f;
                float weight = 0f;

                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx;
                        int nz = z + dz;
                        if (nx >= 0 && nx <= width && nz >= 0 && nz <= depth)
                        {
                            // Noyau gaussien simple : centre = 4, croix = 2, coins = 1
                            float w = (dx == 0 && dz == 0) ? 4f : (dx == 0 || dz == 0) ? 2f : 1f;
                            sum += _cornerHeight[nz * (width + 1) + nx] * w;
                            weight += w;
                        }
                    }
                }

                int vi = z * (width + 1) + x;
                _blurredHeight[vi] = sum / weight;
            }
        }


        if (_mr != null && _mr.enabled != hasAnyWater)
            _mr.enabled = hasAnyWater;

        if (!hasAnyWater) return;

        // 2. Marching Squares (16 cas) avec interpolation sur les arêtes
        _msVerts.Clear();
        _msUVs.Clear();
        _msTris.Clear();

        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int ci = z * width + x;
                if (isSolid[ci] || isOcean[ci]) continue;

                int vBL = z * (width + 1) + x; // Bas-Gauche (bit 1)
                int vBR = vBL + 1; // Bas-Droite (bit 2)
                int vTR = vBL + width + 2; // Haut-Droite (bit 4)
                int vTL = vBL + width + 1; // Haut-Gauche (bit 8)

                float hBL = _cornerHeight[vBL];
                float hBR = _cornerHeight[vBR];
                float hTR = _cornerHeight[vTR];
                float hTL = _cornerHeight[vTL];

                int config = 0;
                if (hBL > iso) config |= 1;
                if (hBR > iso) config |= 2;
                if (hTR > iso) config |= 4;
                if (hTL > iso) config |= 8;

                if (config == 0) continue; // Complètement sec

                Vector3 pBL = _verts[vBL];
                Vector3 pBR = _verts[vBR];
                Vector3 pTR = _verts[vTR];
                Vector3 pTL = _verts[vTL];

                // Points interpolés sur les 4 arêtes : Bas (B), Droite (R), Haut (T), Gauche (L)
                Vector3 pB = InterpEdge(pBL, pBR, hBL, hBR, iso);
                Vector3 pR = InterpEdge(pBR, pTR, hBR, hTR, iso);
                Vector3 pT = InterpEdge(pTL, pTR, hTL, hTR, iso);
                Vector3 pL = InterpEdge(pBL, pTL, hBL, hTL, iso);

                switch (config)
                {
                    case 1: AddTri(pBL, pL, pB); break;
                    case 2: AddTri(pB, pR, pBR); break;
                    case 3: AddQuad(pBL, pL, pR, pBR); break;
                    case 4: AddTri(pR, pT, pTR); break;
                    case 5: // Selle : 2 coins opposés (BL & TR)
                        AddTri(pBL, pL, pB);
                        AddTri(pR, pT, pTR);
                        break;
                    case 6: AddQuad(pB, pT, pTR, pBR); break;
                    case 7: AddPent(pBL, pL, pT, pTR, pBR); break;
                    case 8: AddTri(pL, pTL, pT); break;
                    case 9: AddQuad(pBL, pTL, pT, pB); break;
                    case 10: // Selle : 2 coins opposés (BR & TL)
                        AddTri(pB, pR, pBR);
                        AddTri(pL, pTL, pT);
                        break;
                    case 11: AddPent(pBL, pTL, pT, pR, pBR); break;
                    case 12: AddQuad(pL, pTL, pTR, pR); break;
                    case 13: AddPent(pBL, pTL, pTR, pR, pB); break;
                    case 14: AddPent(pB, pL, pTL, pTR, pBR); break;
                    case 15: AddQuad(pBL, pTL, pTR, pBR); break;
                }
            }
        }

        _mesh.Clear();
        _mesh.SetVertices(_msVerts);
        _mesh.SetUVs(0, _msUVs);
        _mesh.SetTriangles(_msTris, 0);
        _mesh.RecalculateNormals();
        var norms = _mesh.normals;
        for (int i = 0; i < norms.Length; i++)
        {
            norms[i] = Vector3.Lerp(norms[i], Vector3.up, 0.7f).normalized;
        }

        _mesh.normals = norms;
    }

    // --- API pratique pour tes brèches et tes portes ---

    public void AddWaterAtWorldPos(Vector3 worldPos, float amount)
    {
        Vector3 local = transform.InverseTransformPoint(worldPos) - originLocal;
        int cx = Mathf.Clamp(Mathf.FloorToInt(local.x / cellSize), 0, width - 1);
        int cz = Mathf.Clamp(Mathf.FloorToInt(local.z / cellSize), 0, depth - 1);

        int i = cz * width + cx;
        if (!isSolid[i])
        {
            waterHeight[i] = Mathf.Max(0f, waterHeight[i] + amount);
            return;
        }

        int[] dx = { 1, -1, 0, 0 };
        int[] dz = { 0, 0, 1, -1 };
        for (int k = 0; k < 4; k++)
        {
            int nx = cx + dx[k];
            int nz = cz + dz[k];
            if (nx >= 0 && nx < width && nz >= 0 && nz < depth)
            {
                int ni = nz * width + nx;
                if (!isSolid[ni])
                {
                    waterHeight[ni] = Mathf.Max(0f, waterHeight[ni] + amount);
                    return;
                }
            }
        }
    }

    public void SetBoxSolid(Bounds localBounds, bool solid)
    {
        int xMin = Mathf.Max(0, Mathf.FloorToInt((localBounds.min.x - originLocal.x) / cellSize));
        int xMax = Mathf.Min(width - 1, Mathf.FloorToInt((localBounds.max.x - originLocal.x) / cellSize));
        int zMin = Mathf.Max(0, Mathf.FloorToInt((localBounds.min.z - originLocal.z) / cellSize));
        int zMax = Mathf.Min(depth - 1, Mathf.FloorToInt((localBounds.max.z - originLocal.z) / cellSize));

        for (int z = zMin; z <= zMax; z++)
        for (int x = xMin; x <= xMax; x++)
            isSolid[z * width + x] = solid;
    }

    [Header("Références")]
    public Transform mergedStructure; // Assigne Merged_Structure (généré par SubmarineBuilderManager)

    public float wallHeightTolerance = 0.5f; // Ignore les sols/plafonds lors du marquage des murs

    [ContextMenu("Initialiser la grille depuis Merged_Structure")]
    public void BakeWallsFromStructure()
    {
        if (mergedStructure == null)
        {
            mergedStructure = transform.Find("Merged_Structure");
            if (mergedStructure == null)
            {
                Debug.LogWarning("[SubmarineWaterGrid] Merged_Structure introuvable !");
                return;
            }
        }

        int count = width * depth;
        if (isSolid == null || isSolid.Length != count)
            isSolid = new bool[count];

        for (int i = 0; i < count; i++)

            isSolid[i] = false;

        BoxCollider[] colliders = mergedStructure.GetComponentsInChildren<BoxCollider>();
        foreach (var col in colliders)
        {
            // Ignore les sols et plafonds (on ne bloque que les murs verticaux)
            if (col.gameObject.name.Contains("Floor") || col.gameObject.name.Contains("Roof"))
                continue;

            Vector3 localCenter = transform.InverseTransformPoint(col.transform.TransformPoint(col.center));
            Vector3 localRight = transform.InverseTransformDirection(col.transform.right);
            Vector3 localUp = transform.InverseTransformDirection(col.transform.up);
            Vector3 localForward = transform.InverseTransformDirection(col.transform.forward);

            Vector3 localSize = new Vector3(
                Mathf.Abs(localRight.x) * col.size.x + Mathf.Abs(localUp.x) * col.size.y + Mathf.Abs(localForward.x) * col.size.z,
                Mathf.Abs(localRight.y) * col.size.x + Mathf.Abs(localUp.y) * col.size.y + Mathf.Abs(localForward.y) * col.size.z,
                Mathf.Abs(localRight.z) * col.size.x + Mathf.Abs(localUp.z) * col.size.y + Mathf.Abs(localForward.z) * col.size.z
            );

            // IGNORE tout mur qui appartient à un autre étage
            Bounds localBounds = new Bounds(localCenter, localSize);
            if (localBounds.max.y <= floorMinY + 0.05f || localBounds.min.y >= floorMaxY - 0.05f)
                continue;

            // Petite tolérance anti-débordement flottant sur les cellules voisines
            localSize.x = Mathf.Max(0.01f, localSize.x - 0.04f);
            localSize.z = Mathf.Max(0.01f, localSize.z - 0.04f);
            SetBoxSolid(new Bounds(localCenter, localSize), true);
        }

        DetectOceanCells();

        Debug.Log($"[SubmarineWaterGrid] Grille initialisée ({width}x{depth}) depuis {colliders.Length} colliders.");
    }

    // Retourne le volume d'eau total actuel (en m³) dans toute la grille.
    public float GetTotalWaterVolume()
    {
        if (waterHeight == null) return 0f;
        float sum = 0f;
        float cellArea = cellSize * cellSize;
        for (int i = 0; i < waterHeight.Length; i++)
        {
            if (!isSolid[i] && !isOcean[i]) sum += waterHeight[i] * cellArea;
        }

        return sum;
    }

    //Retourne la ratio d'inondation total (0 à 1) par rapport à une capacité maximale estimée.
    public float GetTotalFloodRatio(float maxWaterHeight = -1f)
    {
        if (waterHeight == null) return 0f;

        float realMaxH = maxWaterHeight > 0f
            ? maxWaterHeight
            : Mathf.Max(0.1f, (floorMaxY - floorMinY) - ceilingMargin);

        int walkableCells = 0;
        int notFullCells = 0;
        float sumHeight = 0f;

        for (int i = 0; i < waterHeight.Length; i++)
        {
            if (!isSolid[i] && !isOcean[i])
            {
                walkableCells++;
                sumHeight += waterHeight[i];
                if (waterHeight[i] < realMaxH - 0.05f)
                    notFullCells++;
            }
        }

        float maxVolume = walkableCells * realMaxH;
        float ratio = maxVolume > 0f ? Mathf.Clamp01(sumHeight / maxVolume) : 0f;
        return ratio >= 0.995f ? 1f : ratio;
    }


    // Ouvre ou ferme une zone rectangulaire (utilisé par WaterDoor).
    public void SetDoorState(Transform doorTransform, Vector2 openingSize, float thickness, bool isOpen)
    {
        Vector3 localCenter = transform.InverseTransformPoint(doorTransform.position);

        // Oriente la boîte de blocage selon la rotation locale de la porte
        Vector3 localRight = transform.InverseTransformDirection(doorTransform.right);
        Vector3 localForward = transform.InverseTransformDirection(doorTransform.forward);

        Vector3 size = new Vector3(
            Mathf.Abs(localRight.x) * openingSize.x + Mathf.Abs(localForward.x) * thickness,
            openingSize.y,
            Mathf.Abs(localRight.z) * openingSize.x + Mathf.Abs(localForward.z) * thickness
        );

        Bounds doorBounds = new Bounds(localCenter, size);
        SetBoxSolid(doorBounds, !isOpen);
    }

    [ContextMenu("Auto-dimensionner depuis Merged_Structure")]
    public void AutoFitBoundsFromStructure()
    {
        if (mergedStructure == null && transform.parent != null)
            mergedStructure = transform.parent.Find("Merged_Structure");

        if (mergedStructure == null)
        {
            Debug.LogWarning("[SubmarineWaterGrid] Merged_Structure introuvable pour l'auto-dimensionnement !");
            return;
        }

        BoxCollider[] colliders = mergedStructure.GetComponentsInChildren<BoxCollider>();
        if (colliders.Length == 0)
        {
            Debug.LogWarning("[SubmarineWaterGrid] Aucun BoxCollider trouvé dans Merged_Structure !");
            return;
        }

        bool hasBounds = false;
        Bounds localBounds = new Bounds();

        foreach (var col in colliders)
        {
            Vector3 c = col.center;
            Vector3 e = col.size * 0.5f;

            // Projette les 8 coins du collider dans le repère local de la grille
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 worldCorner =
                            col.transform.TransformPoint(c + Vector3.Scale(e, new Vector3(sx, sy, sz)));
                        Vector3 localCorner = transform.InverseTransformPoint(worldCorner);

                        if (!hasBounds)
                        {
                            localBounds = new Bounds(localCorner, Vector3.zero);
                            hasBounds = true;
                        }
                        else
                        {
                            localBounds.Encapsulate(localCorner);
                        }
                    }
                }
            }
        }
        
        // Aligne le coin min sur un multiple exact de cellSize
        float minX = Mathf.Floor((localBounds.min.x - boundsPadding) / cellSize) * cellSize;
        float minZ = Mathf.Floor((localBounds.min.z - boundsPadding) / cellSize) * cellSize;
        float maxX = Mathf.Ceil((localBounds.max.x + boundsPadding) / cellSize) * cellSize;
        float maxZ = Mathf.Ceil((localBounds.max.z + boundsPadding) / cellSize) * cellSize;

        originLocal = new Vector3(minX, localBounds.min.y + floorOffsetY, minZ);
        width = Mathf.Max(1, Mathf.RoundToInt((maxX - minX) / cellSize));
        depth = Mathf.Max(1, Mathf.RoundToInt((maxZ - minZ) / cellSize));

        Debug.Log(
            $"[SubmarineWaterGrid] Auto-Fit : originLocal={originLocal} | size={width}x{depth} (cellSize={cellSize})");
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Vector3 size = new Vector3(width * cellSize, 0.1f, depth * cellSize);
        Vector3 localCenter = originLocal + size * 0.5f;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(localCenter, size);

        if (isSolid == null || isSolid.Length != width * depth) return;
        bool hasWaterArray = waterHeight != null && waterHeight.Length == width * depth;

        // Affiche les murs détectés en rouge et l'eau en bleu
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = z * width + x;
                Vector3 p = originLocal + new Vector3((x + 0.5f) * cellSize, 0.2f, (z + 0.5f) * cellSize);

                if (isSolid[i])
                {
                    Gizmos.color = new Color(1f, 0f, 0f, 0.45f);
                    Gizmos.DrawCube(p, new Vector3(cellSize * 0.9f, 0.3f, cellSize * 0.9f));
                }
                else if (hasWaterArray && waterHeight[i] > 0.01f)
                {
                    Gizmos.color = new Color(0f, 0.5f, 1f, 0.4f);
                    Gizmos.DrawCube(p + Vector3.up * (waterHeight[i] * 0.5f),
                        new Vector3(cellSize * 0.9f, waterHeight[i], cellSize * 0.9f));
                }

                if (isCeilingOpen != null && isCeilingOpen.Length == width * depth && isCeilingOpen[i])
                {
                    Gizmos.color = new Color(0f, 1f, 0.3f, 0.55f); // Vert = trappe ouverte (l'eau passe)
                    Gizmos.DrawCube(p + Vector3.up * GetMaxWaterHeight(),
                        new Vector3(cellSize * 0.9f, 0.1f, cellSize * 0.9f));
                }
            }
        }
    }

    public bool ContainsWorldPos(Vector3 worldPos)
    {
        float localY = transform.InverseTransformPoint(worldPos).y;
        return localY >= floorMinY && localY <= floorMaxY;
    }

    // --- Helpers Marching Squares ---

    private Vector3 InterpEdge(Vector3 p1, Vector3 p2, float h1, float h2, float iso)
    {
        float diff = h2 - h1;
        float t = Mathf.Abs(diff) < 0.00001f ? 0.5f : Mathf.Clamp01((iso - h1) / diff);
        Vector3 p = Vector3.Lerp(p1, p2, t);
        p.y = originLocal.y; // Le front d'eau interpolé touche exactement le sol
        return p;
    }

    private void AddTri(Vector3 a, Vector3 b, Vector3 c)
    {
        int idx = _msVerts.Count;
        _msVerts.Add(a);
        _msVerts.Add(b);
        _msVerts.Add(c);
        _msUVs.Add(PosToUV(a));
        _msUVs.Add(PosToUV(b));
        _msUVs.Add(PosToUV(c));
        _msTris.Add(idx);
        _msTris.Add(idx + 1);
        _msTris.Add(idx + 2);
    }

    private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int idx = _msVerts.Count;
        _msVerts.Add(a);
        _msVerts.Add(b);
        _msVerts.Add(c);
        _msVerts.Add(d);
        _msUVs.Add(PosToUV(a));
        _msUVs.Add(PosToUV(b));
        _msUVs.Add(PosToUV(c));
        _msUVs.Add(PosToUV(d));
        _msTris.Add(idx);
        _msTris.Add(idx + 1);
        _msTris.Add(idx + 2);
        _msTris.Add(idx);
        _msTris.Add(idx + 2);
        _msTris.Add(idx + 3);
    }

    private void AddPent(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 e)
    {
        int idx = _msVerts.Count;
        _msVerts.Add(a);
        _msVerts.Add(b);
        _msVerts.Add(c);
        _msVerts.Add(d);
        _msVerts.Add(e);
        _msUVs.Add(PosToUV(a));
        _msUVs.Add(PosToUV(b));
        _msUVs.Add(PosToUV(c));
        _msUVs.Add(PosToUV(d));
        _msUVs.Add(PosToUV(e));
        _msTris.Add(idx);
        _msTris.Add(idx + 1);
        _msTris.Add(idx + 2);
        _msTris.Add(idx);
        _msTris.Add(idx + 2);
        _msTris.Add(idx + 3);
        _msTris.Add(idx);
        _msTris.Add(idx + 3);
        _msTris.Add(idx + 4);
    }

    private Vector2 PosToUV(Vector3 p)
    {
        float u = (p.x - originLocal.x) / (width * cellSize);
        float v = (p.z - originLocal.z) / (depth * cellSize);
        return new Vector2(u, v);
    }

    private void DetectOceanCells()
    {
        int count = width * depth;
        if (isOcean == null || isOcean.Length != count)
            isOcean = new bool[count];
        if (waterHeight == null || waterHeight.Length != count)
            waterHeight = new float[count];

        for (int i = 0; i < count; i++)
            isOcean[i] = false;

        var queue = new System.Collections.Generic.Queue<int>();

        // Initialise avec les 4 bords de la grille
        for (int x = 0; x < width; x++)
        {
            TryEnqueueOcean(x, 0, queue);
            TryEnqueueOcean(x, depth - 1, queue);
        }

        for (int z = 1; z < depth - 1; z++)
        {
            TryEnqueueOcean(0, z, queue);
            TryEnqueueOcean(width - 1, z, queue);
        }

        int[] dx = { 1, -1, 0, 0 };
        int[] dz = { 0, 0, 1, -1 };

        while (queue.Count > 0)
        {
            int curr = queue.Dequeue();
            int cx = curr % width;
            int cz = curr / width;

            for (int k = 0; k < 4; k++)
                TryEnqueueOcean(cx + dx[k], cz + dz[k], queue);
        }
    }

    private void TryEnqueueOcean(int x, int z, System.Collections.Generic.Queue<int> queue)
    {
        if (x < 0 || x >= width || z < 0 || z >= depth) return;
        int i = z * width + x;
        if (isSolid[i] || isOcean[i]) return;

        isOcean[i] = true;
        waterHeight[i] = oceanWaterHeight;
        queue.Enqueue(i);
    }

    // Retourne la hauteur d'eau actuelle à une position monde (en mètres), ou 0 si sec/solide.
    public float GetWaterHeightAtWorldPos(Vector3 worldPos)
    {
        Vector3 local = transform.InverseTransformPoint(worldPos) - originLocal;
        int cx = Mathf.Clamp(Mathf.FloorToInt(local.x / cellSize), 0, width - 1);
        int cz = Mathf.Clamp(Mathf.FloorToInt(local.z / cellSize), 0, depth - 1);
        int i = cz * width + cx;

        if (isSolid[i]) return 0f;
        return isOcean[i] ? oceanWaterHeight : waterHeight[i];
    }

    public float GetMaxWaterHeight()
    {
        return Mathf.Max(0.1f, (floorMaxY - floorMinY) - ceilingMargin);
    }

    public bool IsCompletelyFull()
    {
        return GetTotalFloodRatio() >= 0.95f;
    }

    // Ouvre ou ferme une trappe (sas) entre cet étage et upperGrid.
    // À appeler sur l'étage INFÉRIEUR (lowerGrid).
    public void SetSasState(Transform sasTransform, Vector2 openingSize, bool isOpen)
    {
        if (isCeilingOpen == null || isCeilingOpen.Length != width * depth)
            isCeilingOpen = new bool[width * depth];

        Vector3 localCenter = transform.InverseTransformPoint(sasTransform.position);
        Vector3 localRight = transform.InverseTransformDirection(sasTransform.right);
        Vector3 localForward = transform.InverseTransformDirection(sasTransform.forward);

        Vector3 size = new Vector3(
            Mathf.Abs(localRight.x) * openingSize.x + Mathf.Abs(localForward.x) * openingSize.y,
            1f,
            Mathf.Abs(localRight.z) * openingSize.x + Mathf.Abs(localForward.z) * openingSize.y
        );

        Bounds sasBounds = new Bounds(localCenter, size);
        int xMin = Mathf.Max(0, Mathf.FloorToInt((sasBounds.min.x - originLocal.x) / cellSize));
        int xMax = Mathf.Min(width - 1, Mathf.FloorToInt((sasBounds.max.x - originLocal.x) / cellSize));
        int zMin = Mathf.Max(0, Mathf.FloorToInt((sasBounds.min.z - originLocal.z) / cellSize));
        int zMax = Mathf.Min(depth - 1, Mathf.FloorToInt((sasBounds.max.z - originLocal.z) / cellSize));

        for (int z = zMin; z <= zMax; z++)
        for (int x = xMin; x <= xMax; x++)
            isCeilingOpen[z * width + x] = isOpen;
    }
    
    /// Recale progressivement les cellules d'une salle sur la hauteur cible issue de SubmarineRoomWater,
    /// tout en conservant les vagues horizontales (tangage, ouvertures de portes).
    public void SyncRoomHeight(Vector3 roomWorldCenter, Vector3 roomSize, float targetFloodRatio, float syncSpeed = 6f)
    {
        if (waterHeight == null || isSolid == null) return;

        float maxH = GetMaxWaterHeight();
        float targetH = Mathf.Clamp01(targetFloodRatio) * maxH;

        Vector3 localCenter = transform.InverseTransformPoint(roomWorldCenter) - originLocal;
        Vector3 half = roomSize * 0.5f;

        int xMin = Mathf.Clamp(Mathf.FloorToInt((localCenter.x - half.x) / cellSize), 0, width - 1);
        int xMax = Mathf.Clamp(Mathf.FloorToInt((localCenter.x + half.x) / cellSize), 0, width - 1);
        int zMin = Mathf.Clamp(Mathf.FloorToInt((localCenter.z - half.z) / cellSize), 0, depth - 1);
        int zMax = Mathf.Clamp(Mathf.FloorToInt((localCenter.z + half.z) / cellSize), 0, depth - 1);

        float sum = 0f;
        int count = 0;

        for (int z = zMin; z <= zMax; z++)
        {
            for (int x = xMin; x <= xMax; x++)
            {
                int i = z * width + x;
                if (!isSolid[i] && (isOcean == null || !isOcean[i]))
                {
                    sum += waterHeight[i];
                    count++;
                }
            }
        }

        if (count == 0) return;

        float avgH = sum / count;
        float error = targetH - avgH;

        // Si la salle est physiquement vide, on coupe net pour éviter toute flaque fantôme
        if (targetFloodRatio <= 0.001f)
        {
            for (int z = zMin; z <= zMax; z++)
            for (int x = xMin; x <= xMax; x++)
            {
                int i = z * width + x;
                if (!isSolid[i] && (isOcean == null || !isOcean[i]))
                    waterHeight[i] = 0f;
            }

            return;
        }

        // Correction proportionnelle douce : garde les vagues intactes mais supprime toute dérive
        float delta = error * Mathf.Clamp01(syncSpeed * Time.fixedDeltaTime);
        for (int z = zMin; z <= zMax; z++)
        {
            for (int x = xMin; x <= xMax; x++)
            {
                int i = z * width + x;
                if (!isSolid[i] && (isOcean == null || !isOcean[i]))
                    waterHeight[i] = Mathf.Clamp(waterHeight[i] + delta, 0f, maxH);
            }
        }
    }
    
    
    // Ouvre ou referme une brèche dans la grille d'eau en prenant en compte sa position exacte
    // et son orientation dans le repère du sous-marin.
    public void SetBreachState(Vector3 breachWorldPos, Vector3 breachLocalSize, Transform breachTransform, bool isOpen)
    {
        Vector3 localCenter = transform.InverseTransformPoint(breachWorldPos);

        // Projette les axes du segment de coque dans le repère de la grille
        Vector3 localRight = transform.InverseTransformDirection(breachTransform.right);
        Vector3 localUp = transform.InverseTransformDirection(breachTransform.up);
        Vector3 localForward = transform.InverseTransformDirection(breachTransform.forward);

        Vector3 size = new Vector3(
            Mathf.Abs(localRight.x) * breachLocalSize.x + Mathf.Abs(localUp.x) * breachLocalSize.y + Mathf.Abs(localForward.x) * breachLocalSize.z,
            Mathf.Abs(localRight.y) * breachLocalSize.x + Mathf.Abs(localUp.y) * breachLocalSize.y + Mathf.Abs(localForward.y) * breachLocalSize.z,
            Mathf.Abs(localRight.z) * breachLocalSize.x + Mathf.Abs(localUp.z) * breachLocalSize.y + Mathf.Abs(localForward.z) * breachLocalSize.z
        );

        // Petite marge horizontale pour garantir que la cellule rouge du mur est bien libérée
        size.x += 0.05f;
        size.z += 0.05f;

        Bounds breachBounds = new Bounds(localCenter, size);
        SetBoxSolid(breachBounds, !isOpen);
    }
}