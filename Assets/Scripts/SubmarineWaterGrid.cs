using System.Collections.Generic;
using UnityEngine;

public class SubmarineWaterGrid : MonoBehaviour
{
    [Header("Grille 2D (auto-configurée par la salle)")]
    public int width = 8;

    public int depth = 8;
    public float cellSize = 0.75f;
    public Vector3 originLocal;
    public float maxWaterHeight = 2.8f;

    [Header("Physique (Pipe Model)")] public float gravity = 9.81f;
    [Range(0.5f, 0.999f)] public float damping = 0.90f; // Amortissement des vagues
    public float pipeFactor = 6f; // Vitesse de propagation

    [Header("Données")] public float[] waterHeight; // Hauteur d'eau en mètres par colonne
    public bool[] isSolid;

    [Header("Résolution visuelle")] [Range(1, 4)]
    public int visualSubdivision = 2;

    [Header("Debug Visuel")] public bool drawPhysicsGrid = true;
    public bool drawVisualGrid = true;
    public bool drawWaterHeights = true;

    [Header("Marges verticales (sol / plafond)")]
    public float floorOffsetY = 0f;

    public float ceilingOffsetY = 0f;

    private const float SmoothSpeed = 12f;

    // Flux sortants (+X, -X, +Z, -Z)
    private float[] _fluxR, _fluxL, _fluxF, _fluxB;

    // --- Rendu Marching Squares ---
    private Mesh _mesh;
    private Vector3[] _verts;
    private MeshRenderer _mr;
    private readonly List<Vector3> _msVerts = new List<Vector3>();
    private readonly List<Vector2> _msUVs = new List<Vector2>();
    private readonly List<int> _msTris = new List<int>();
    private readonly List<Vector3> _msNormals = new List<Vector3>();
    private float[] _cornerHeight;
    private float[] _smoothCornerHeight;
    private Vector3[] _cornerNormals;
    private float[] _tempHeight;

    public float CellArea => Mathf.Max(0.01f, cellSize * cellSize);


    public void InitializeForRoom(Vector3 roomSize, float targetCellSize, float customFloorOffset = -1f,
        float customCeilingOffset = -1f)
    {
        cellSize = Mathf.Max(0.2f, targetCellSize);
        width = Mathf.Max(1, Mathf.RoundToInt(roomSize.x / cellSize));
        depth = Mathf.Max(1, Mathf.RoundToInt(roomSize.z / cellSize));

        float floorY = customFloorOffset >= 0f ? customFloorOffset : floorOffsetY;
        float ceilY = customCeilingOffset >= 0f ? customCeilingOffset : ceilingOffsetY;

        originLocal = new Vector3(
            -roomSize.x * 0.5f,
            -roomSize.y * 0.5f + floorY,
            -roomSize.z * 0.5f
        );
        maxWaterHeight = Mathf.Max(0.1f, roomSize.y - floorY - ceilY);

        EnsureArrays();
    }

    private void EnsureArrays()
    {
        int count = width * depth;
        if (waterHeight == null || waterHeight.Length != count) waterHeight = new float[count];
        if (isSolid == null || isSolid.Length != count) isSolid = new bool[count];
        if (_fluxR == null || _fluxR.Length != count) _fluxR = new float[count];
        if (_fluxL == null || _fluxL.Length != count) _fluxL = new float[count];
        if (_fluxF == null || _fluxF.Length != count) _fluxF = new float[count];
        if (_fluxB == null || _fluxB.Length != count) _fluxB = new float[count];
    }

    private void Awake()
    {
        EnsureArrays();
        _mesh = new Mesh { name = "RoomWaterMesh" };
        GetComponent<MeshFilter>().mesh = _mesh;

        _mr = GetComponent<MeshRenderer>();
        if (_mr != null) _mr.enabled = false;

        int vWidth = width * visualSubdivision;
        int vDepth = depth * visualSubdivision;
        float vCellSize = cellSize / visualSubdivision;
        int stride = vWidth + 1;

        int vCount = (vWidth + 1) * (vDepth + 1);

        if (_verts == null || _verts.Length != vCount)
        {
            _verts = new Vector3[vCount];
            _cornerHeight = new float[vCount];
            _smoothCornerHeight = new float[vCount];
            _cornerNormals = new Vector3[vCount];
        }
    }

    private void FixedUpdate()
    {
        EnsureArrays();
        if (waterHeight.Length == 0) return;

        // Uniquement la simulation physique (fréquence fixe)
        SimulateStep(Time.fixedDeltaTime);
    }

    private void Update()
    {
        EnsureArrays();
        if (waterHeight.Length == 0) return;

        // Le visuel est lissé et reconstruit à chaque frame d'affichage
        UpdateMeshVertices(Time.deltaTime);
    }

    private void SimulateStep(float dt)
    {
        // Prise en compte de l'inclinaison (tangage / roulis)
        float slopeX = Mathf.Clamp(-transform.right.y, -0.5f, 0.5f) * cellSize;
        float slopeZ = Mathf.Clamp(-transform.forward.y, -0.5f, 0.5f) * cellSize;
        float accel = dt * pipeFactor * gravity / cellSize;

        // 1. Calcul des flux sortants entre cellules voisines
        for (int z = 0; z < depth; z++)
        for (int x = 0; x < width; x++)
        {
            int i = z * width + x;
            if (isSolid[i])
            {
                _fluxR[i] = _fluxL[i] = _fluxF[i] = _fluxB[i] = 0f;
                continue;
            }

            float h = waterHeight[i];
            if (h <= 0.00001f)
            {
                _fluxR[i] = _fluxL[i] = _fluxF[i] = _fluxB[i] = 0f;
                continue;
            }

            float fillRatio = Mathf.Clamp01(h / maxWaterHeight);
            float slopeFactor = fillRatio >= 0.9f ? 0f : (1f - fillRatio);
            float effSlopeX = slopeX * slopeFactor;
            float effSlopeZ = slopeZ * slopeFactor;

            if (x + 1 < width && !isSolid[i + 1])
            {
                float diff = (h - waterHeight[i + 1]) + effSlopeX;
                _fluxR[i] = diff > 0f ? Mathf.Max(0f, _fluxR[i] * damping + diff * accel) : 0f;
            }
            else _fluxR[i] = 0f;

            if (x - 1 >= 0 && !isSolid[i - 1])
            {
                float diff = (h - waterHeight[i - 1]) - effSlopeX;
                _fluxL[i] = diff > 0f ? Mathf.Max(0f, _fluxL[i] * damping + diff * accel) : 0f;
            }
            else _fluxL[i] = 0f;

            if (z + 1 < depth && !isSolid[i + width])
            {
                float diff = (h - waterHeight[i + width]) + effSlopeZ;
                _fluxF[i] = diff > 0f ? Mathf.Max(0f, _fluxF[i] * damping + diff * accel) : 0f;
            }
            else _fluxF[i] = 0f;

            if (z - 1 >= 0 && !isSolid[i - width])
            {
                float diff = (h - waterHeight[i - width]) - effSlopeZ;
                _fluxB[i] = diff > 0f ? Mathf.Max(0f, _fluxB[i] * damping + diff * accel) : 0f;
            }
            else _fluxB[i] = 0f;

            // Conservation stricte : impossible de vider plus d'eau que la cellule n'en contient
            float outSum = (_fluxR[i] + _fluxL[i] + _fluxF[i] + _fluxB[i]) * dt;
            float maxOut = h * 0.25f; // Ne jamais vider plus de 50% de la cellule en 1 tick
            if (outSum > maxOut)
            {
                float scale = maxOut / outSum;
                _fluxR[i] *= scale;
                _fluxL[i] *= scale;
                _fluxF[i] *= scale;
                _fluxB[i] *= scale;
            }
        }

        // 2. Mise à jour des hauteurs d'eau
        for (int z = 0; z < depth; z++)
        for (int x = 0; x < width; x++)
        {
            int i = z * width + x;
            if (isSolid[i]) continue;

            float inFlow = 0f;
            if (x > 0 && !isSolid[i - 1]) inFlow += _fluxR[i - 1];
            if (x < width - 1 && !isSolid[i + 1]) inFlow += _fluxL[i + 1];
            if (z > 0 && !isSolid[i - width]) inFlow += _fluxF[i - width];
            if (z < depth - 1 && !isSolid[i + width]) inFlow += _fluxB[i + width];

            float outFlow = _fluxR[i] + _fluxL[i] + _fluxF[i] + _fluxB[i];
            waterHeight[i] = Mathf.Clamp(waterHeight[i] + (inFlow - outFlow) * dt, 0f, maxWaterHeight);

            float newH = Mathf.Clamp(waterHeight[i] + (inFlow - outFlow) * dt, 0f, maxWaterHeight);
            // Élimine les micro-pellicules résiduelles (< 2 mm)
            waterHeight[i] = newH < 0.002f ? 0f : newH;
        }
    }

    // --- API publique (Source de vérité unique) ---

    public float GetMaxVolume()
    {
        EnsureArrays();
        int freeCells = 0;
        for (int i = 0; i < isSolid.Length; i++)
            if (!isSolid[i])
                freeCells++;
        return Mathf.Max(0.01f, freeCells * CellArea * maxWaterHeight);
    }

    public float GetTotalWaterVolume()
    {
        EnsureArrays();
        float sum = 0f;
        for (int i = 0; i < waterHeight.Length; i++)
            if (!isSolid[i])
                sum += waterHeight[i] * CellArea;
        return sum;
    }

    public float GetAverageWorldSurfaceY()
    {
        float avgH = (GetTotalWaterVolume() / GetMaxVolume()) * maxWaterHeight;
        return transform.TransformPoint(originLocal + new Vector3(0f, avgH, 0f)).y;
    }

    public int WorldToCellIndex(Vector3 worldPos)
    {
        EnsureArrays();
        Vector3 local = transform.InverseTransformPoint(worldPos) - originLocal;
        int x = Mathf.Clamp(Mathf.FloorToInt(local.x / cellSize), 0, width - 1);
        int z = Mathf.Clamp(Mathf.FloorToInt(local.z / cellSize), 0, depth - 1);
        return z * width + x;
    }

    public void AddWaterVolumeAtWorldPos(Vector3 worldPos, float volumeM3)
    {
        if (volumeM3 <= 0f) return;
        int i = WorldToCellIndex(worldPos);
        if (isSolid[i]) return;

        float spaceInCell = (maxWaterHeight - waterHeight[i]) * CellArea;
        if (volumeM3 <= spaceInCell)
        {
            waterHeight[i] += volumeM3 / CellArea;
        }
        else
        {
            waterHeight[i] = maxWaterHeight;
            float overflow = volumeM3 - spaceInCell;
            if (overflow > 0f)
                AddWaterVolumeDistributed(overflow);
        }
    }

    /// Aspire l'eau uniquement à la position exacte de la pompe.
    /// L'eau environnante coulera naturellement vers ce point grâce au Pipe Model.
    public float RemoveWaterVolumeAtWorldPos(Vector3 worldPos, float volumeM3)
    {
        EnsureArrays();
        if (volumeM3 <= 0f) return 0f;

        int i = WorldToCellIndex(worldPos);
        if (isSolid[i]) return 0f;

        float h = waterHeight[i];
        if (h <= 0.0001f) return 0f;

        float availableVol = h * CellArea;
        float removedVol = Mathf.Min(availableVol, volumeM3);
        waterHeight[i] = Mathf.Max(0f, h - (removedVol / CellArea));

        return removedVol;
    }

    public void AddWaterVolumeDistributed(float volumeM3)
    {
        EnsureArrays();
        float remainingVol = volumeM3;

        // Max 3 passes pour combler les cellules qui saturent pendant la distribution
        for (int pass = 0; pass < 3 && remainingVol > 0.00001f; pass++)
        {
            int free = 0;
            for (int i = 0; i < isSolid.Length; i++)
                if (!isSolid[i] && waterHeight[i] < maxWaterHeight - 0.0001f)
                    free++;

            if (free == 0) return;

            float perCellH = (remainingVol / CellArea) / free;
            float usedVol = 0f;

            for (int i = 0; i < waterHeight.Length; i++)
            {
                if (isSolid[i] || waterHeight[i] >= maxWaterHeight - 0.0001f) continue;

                float spaceH = maxWaterHeight - waterHeight[i];
                float addH = Mathf.Min(perCellH, spaceH);
                waterHeight[i] += addH;
                usedVol += addH * CellArea;
            }

            remainingVol -= usedVol;
        }
    }

    public float RemoveWaterVolume(float volumeM3)
    {
        EnsureArrays();
        if (volumeM3 <= 0f) return 0f;

        float totalVol = GetTotalWaterVolume();
        if (totalVol <= 0.0001f) return 0f;

        float ratio = Mathf.Clamp01(volumeM3 / totalVol);
        float removed = 0f;

        for (int i = 0; i < waterHeight.Length; i++)
        {
            if (isSolid[i] || waterHeight[i] <= 0.0001f) continue;
            float takeH = waterHeight[i] * ratio;
            waterHeight[i] -= takeH;
            removed += takeH * CellArea;
        }

        return removed;
    }

    public void FillColumnUpToWorldY(Vector3 worldPos, float worldTopY)
    {
        int i = WorldToCellIndex(worldPos);
        if (isSolid[i]) return;

        float localTopY = transform.InverseTransformPoint(new Vector3(worldPos.x, worldTopY, worldPos.z)).y -
                          originLocal.y;
        float targetH = Mathf.Clamp(localTopY, 0f, maxWaterHeight);
        if (waterHeight[i] < targetH)
            waterHeight[i] = targetH;
    }

    /// Transfère l'eau entre deux cellules de deux grilles collées (conservation 100% stricte).
    public static void TransferBetweenCells(
        SubmarineWaterGrid gridA, Vector3 worldPosA,
        SubmarineWaterGrid gridB, Vector3 worldPosB,
        float flowSpeed, float minWorldY, float maxWorldY, float dt,
        bool pressurizedA = false, bool pressurizedB = false)
    {
        int iA = gridA.WorldToCellIndex(worldPosA);
        int iB = gridB.WorldToCellIndex(worldPosB);
        if (gridA.isSolid[iA] || gridB.isSolid[iB]) return;

        float ratioA = gridA.GetTotalWaterVolume() / gridA.GetMaxVolume();
        float ratioB = gridB.GetTotalWaterVolume() / gridB.GetMaxVolume();

        float worldYA = gridA.GetAverageWorldSurfaceY();
        float worldYB = gridB.GetAverageWorldSurfaceY();

        float headA = Mathf.Max(0f, worldYA - minWorldY);
        float headB = Mathf.Max(0f, worldYB - minWorldY);

        // Tant que l'eau d'aucune des deux salles n'atteint le bas de la brèche (minWorldY), rien ne passe !
        if (headA <= 0.001f && headB <= 0.001f) return;

        // 0. PRESSION OCÉANIQUE (uniquement si la salle source atteint réellement la brèche : headA > 0 / headB > 0)
        if (pressurizedA && headA > 0.001f && ratioA > ratioB && ratioB < 1f)
        {
            float spaceB = gridB.GetMaxVolume() - gridB.GetTotalWaterVolume();
            if (spaceB > 0.0001f)
            {
                float volB = Mathf.Min(flowSpeed * dt, spaceB);
                float cellSpaceB = (gridB.maxWaterHeight - gridB.waterHeight[iB]) * gridB.CellArea;
                if (volB <= cellSpaceB)
                    gridB.waterHeight[iB] += volB / gridB.CellArea;
                else
                {
                    gridB.waterHeight[iB] = gridB.maxWaterHeight;
                    float overflow = volB - cellSpaceB;
                    if (overflow > 0f) gridB.AddWaterVolumeDistributed(overflow);
                }
            }

            return;
        }

        if (pressurizedB && headB > 0.001f && ratioB > ratioA && ratioA < 1f)
        {
            float spaceA = gridA.GetMaxVolume() - gridA.GetTotalWaterVolume();
            if (spaceA > 0.0001f)
            {
                float volA = Mathf.Min(flowSpeed * dt, spaceA);
                float cellSpaceA = (gridA.maxWaterHeight - gridA.waterHeight[iA]) * gridA.CellArea;
                if (volA <= cellSpaceA)
                    gridA.waterHeight[iA] += volA / gridA.CellArea;
                else
                {
                    gridA.waterHeight[iA] = gridA.maxWaterHeight;
                    float overflow = volA - cellSpaceA;
                    if (overflow > 0f) gridA.AddWaterVolumeDistributed(overflow);
                }
            }

            return;
        }

        // 1. ÉQUILIBRE NORMAL (vases communicants entre deux salles non pressurisées)
        float diffHead = headA - headB;
        if (Mathf.Abs(diffHead) <= 0.001f) return;

        bool aToB = diffHead > 0f;
        SubmarineWaterGrid src = aToB ? gridA : gridB;
        SubmarineWaterGrid dst = aToB ? gridB : gridA;
        int iSrc = aToB ? iA : iB;
        int iDst = aToB ? iB : iA;
        bool srcPressurized = aToB ? pressurizedA : pressurizedB;

        float absDiff = Mathf.Abs(diffHead);
        float dstSpace = dst.GetMaxVolume() - dst.GetTotalWaterVolume();
        if (dstSpace <= 0.0001f) return;

        float speedFactor = srcPressurized
            ? 1f
            : Mathf.Clamp(Mathf.Sqrt(absDiff), 0.25f, 1.5f);
        float transferVol = Mathf.Min(flowSpeed * speedFactor * dt, dstSpace);

        float realVol;
        if (srcPressurized)
        {
            realVol = transferVol;
        }
        else
        {
            float cellVolSrc = src.waterHeight[iSrc] * src.CellArea;
            if (transferVol <= cellVolSrc)
            {
                src.waterHeight[iSrc] -= transferVol / src.CellArea;
                realVol = transferVol;
            }
            else
            {
                src.waterHeight[iSrc] = 0f;
                realVol = cellVolSrc + src.RemoveWaterVolume(transferVol - cellVolSrc);
            }
        }

        float cellSpaceDst = (dst.maxWaterHeight - dst.waterHeight[iDst]) * dst.CellArea;
        if (realVol <= cellSpaceDst)
        {
            dst.waterHeight[iDst] += realVol / dst.CellArea;
        }
        else
        {
            dst.waterHeight[iDst] = dst.maxWaterHeight;
            float overflow = realVol - cellSpaceDst;
            if (overflow > 0f)
                dst.AddWaterVolumeDistributed(overflow);
        }
    }

    /// Transfère l'eau verticalement entre une grille du haut (upperGrid) et une grille du bas (lowerGrid).
    public static void TransferVerticalBetweenCells(
        SubmarineWaterGrid upperGrid,
        SubmarineWaterGrid lowerGrid,
        Vector3 worldPos,
        float flowSpeed,
        float dt,
        bool lowerPressurized = false,
        bool upperPressurized = false)
    {
        int iUp = upperGrid.WorldToCellIndex(worldPos);
        int iLow = lowerGrid.WorldToCellIndex(worldPos);
        if (upperGrid.isSolid[iUp] || lowerGrid.isSolid[iLow]) return;

        float hUp = upperGrid.waterHeight[iUp];
        float hLow = lowerGrid.waterHeight[iLow];
        float lowVol = lowerGrid.GetTotalWaterVolume();
        float lowMax = lowerGrid.GetMaxVolume();
        float lowRatio = lowVol / lowMax;

        float upVol = upperGrid.GetTotalWaterVolume();
        float upMax = upperGrid.GetMaxVolume();
        float upRatio = upVol / upMax;

        // 0. PRESSION OCÉANIQUE (montée) :
        // Uniquement si le bas est presque plein ET que le haut n'est pas déjà plein
        // (sinon on laisse le Bloc 1 finir de remplir le bas jusqu'à 100 %)
        if (lowerPressurized && lowRatio >= 0.99f && upRatio < 0.99f)
        {
            float upSpace = upMax - upVol;
            if (upSpace > 0.0001f)
            {
                float transferVol = Mathf.Min(flowSpeed * dt, upSpace);
                float cellSpaceUp = (upperGrid.maxWaterHeight - hUp) * upperGrid.CellArea;
                if (transferVol <= cellSpaceUp)
                    upperGrid.waterHeight[iUp] += transferVol / upperGrid.CellArea;
                else
                {
                    upperGrid.waterHeight[iUp] = upperGrid.maxWaterHeight;
                    float overflow = transferVol - cellSpaceUp;
                    if (overflow > 0f) upperGrid.AddWaterVolumeDistributed(overflow);
                }
            }

            return;
        }

        // 1. DESCENTE (gravité) : laisse l'eau tomber tant que le bas n'est pas plein
        if (hUp > 0.0001f && lowRatio < 0.999f)
        {
            float volUp = hUp * upperGrid.CellArea;
            float totalSpaceLow = lowMax - lowVol;
            float gravityFlow = upperPressurized
                ? flowSpeed
                : flowSpeed * Mathf.Clamp(hUp * 4f, 0.25f, 2f);
            float transferVol = upperPressurized
                ? Mathf.Min(totalSpaceLow, gravityFlow * dt)
                : Mathf.Min(volUp, totalSpaceLow, gravityFlow * dt);

            if (!upperPressurized)
            {
                upperGrid.waterHeight[iUp] = Mathf.Max(0f, hUp - transferVol / upperGrid.CellArea);
                if (upperGrid.waterHeight[iUp] < 0.005f)
                    upperGrid.waterHeight[iUp] = 0f;
            }

            float cellSpaceLow = (lowerGrid.maxWaterHeight - hLow) * lowerGrid.CellArea;
            if (transferVol <= cellSpaceLow)
                lowerGrid.waterHeight[iLow] += transferVol / lowerGrid.CellArea;
            else
            {
                lowerGrid.waterHeight[iLow] = lowerGrid.maxWaterHeight;
                float overflow = transferVol - cellSpaceLow;
                if (overflow > 0f) lowerGrid.AddWaterVolumeDistributed(overflow);
            }
        }
        // 2. MONTÉE (pression) : le bas est plein et pousse vers le haut ET si le haut n'est pas déjà plein
        else if (!lowerPressurized && lowRatio >= 0.95f && upRatio < 0.999f)
        {
            float upSpace = upperGrid.GetMaxVolume() - upperGrid.GetTotalWaterVolume();
            if (upSpace <= 0.0001f) return;

            float transferVol = Mathf.Min(flowSpeed * dt, upSpace);
            if (transferVol <= 0.0001f) return;

            float cellVolLow = hLow * lowerGrid.CellArea;
            float realVol;
            if (transferVol <= cellVolLow)
            {
                lowerGrid.waterHeight[iLow] -= transferVol / lowerGrid.CellArea;
                realVol = transferVol;
            }
            else
            {
                lowerGrid.waterHeight[iLow] = 0f;
                realVol = cellVolLow + lowerGrid.RemoveWaterVolume(transferVol - cellVolLow);
            }

            float cellSpaceUp = (upperGrid.maxWaterHeight - hUp) * upperGrid.CellArea;
            if (realVol <= cellSpaceUp)
                upperGrid.waterHeight[iUp] += realVol / upperGrid.CellArea;
            else
            {
                upperGrid.waterHeight[iUp] = upperGrid.maxWaterHeight;
                float overflow = realVol - cellSpaceUp;
                if (overflow > 0f) upperGrid.AddWaterVolumeDistributed(overflow);
            }
        }
    }

    // --- Rendu Marching Squares + Normales lisses ---

    private void UpdateMeshVertices(float dt)
    {
        int vWidth = width * visualSubdivision;
        int vDepth = depth * visualSubdivision;
        float vCellSize = cellSize / visualSubdivision;
        int stride = vWidth + 1;

        int gridVertCount = (vWidth + 1) * (vDepth + 1);
        if (_verts == null || _verts.Length != gridVertCount)
        {
            _verts = new Vector3[gridVertCount];
            _cornerHeight = new float[gridVertCount];
            _smoothCornerHeight = new float[gridVertCount];
            _cornerNormals = new Vector3[gridVertCount];
        }

        if (_tempHeight == null || _tempHeight.Length != gridVertCount)
            _tempHeight = new float[gridVertCount];


        // 1. Échantillonnage bilinéaire + lissage temporel (c'est cette boucle qui manquait !)
        for (int vz = 0; vz <= vDepth; vz++)
        for (int vx = 0; vx <= vWidth; vx++)
        {
            float fx = ((float)vx / visualSubdivision) - 0.5f;
            float fz = ((float)vz / visualSubdivision) - 0.5f;

            float targetH = SampleWaterHeightBilinear(fx, fz);
            int vi = vz * stride + vx;

            _smoothCornerHeight[vi] = Mathf.Lerp(_smoothCornerHeight[vi], targetH, 1f - Mathf.Exp(-SmoothSpeed * dt));
        }

        // 2. Passe de lissage spatial douce (casse les longues arêtes droites sans déplacer la physique)
        for (int vz = 0; vz <= vDepth; vz++)
        for (int vx = 0; vx <= vWidth; vx++)
        {
            int vi = vz * stride + vx;
            float sum = _smoothCornerHeight[vi] * 2f;
            float weight = 2f;

            if (vx > 0)
            {
                sum += _smoothCornerHeight[vi - 1];
                weight += 1f;
            }

            if (vx < vWidth)
            {
                sum += _smoothCornerHeight[vi + 1];
                weight += 1f;
            }

            if (vz > 0)
            {
                sum += _smoothCornerHeight[vi - stride];
                weight += 1f;
            }

            if (vz < vDepth)
            {
                sum += _smoothCornerHeight[vi + stride];
                weight += 1f;
            }

            _tempHeight[vi] = sum / weight;
        }

        // 3. Application finale aux sommets du mesh
        for (int vz = 0; vz <= vDepth; vz++)
        for (int vx = 0; vx <= vWidth; vx++)
        {
            int vi = vz * stride + vx;
            _cornerHeight[vi] = _tempHeight[vi];
            float h = _cornerHeight[vi];

            // Fait passer doucement de 0 à 1.5 cm entre h = 0.001m et h = 0.02m, au lieu de sauter à 1.5 cm d'un coup
            float displayH = h > 0.001f ? Mathf.Lerp(0.001f, Mathf.Max(h, 0.015f), Mathf.Clamp01(h / 0.02f)) : 0f;

            _verts[vi] = new Vector3(
                originLocal.x + vx * vCellSize,
                originLocal.y + Mathf.Clamp(displayH, 0f, maxWaterHeight),
                originLocal.z + vz * vCellSize
            );
        }

        RebuildMesh();
    }

    public void RebuildMesh()
    {
        if (_mesh == null || _verts == null || _cornerHeight == null) return;

        float iso = 0.001f;
        bool hasAnyWater = false;
        for (int i = 0; i < _cornerHeight.Length; i++)
        {
            if (_cornerHeight[i] > iso)
            {
                hasAnyWater = true;
                break;
            }
        }

        if (_mr != null && _mr.enabled != hasAnyWater)
            _mr.enabled = hasAnyWater;

        if (!hasAnyWater) return;

        int vWidth = width * visualSubdivision;
        int vDepth = depth * visualSubdivision;
        float vCellSize = cellSize / visualSubdivision;
        int stride = vWidth + 1;

        if (_cornerNormals == null || _cornerNormals.Length != _cornerHeight.Length)
            _cornerNormals = new Vector3[_cornerHeight.Length];

        for (int z = 0; z <= vDepth; z++)
        for (int x = 0; x <= vWidth; x++)
        {
            int vi = z * stride + x;
            float hL = _cornerHeight[z * stride + Mathf.Max(0, x - 1)];
            float hR = _cornerHeight[z * stride + Mathf.Min(vWidth, x + 1)];
            float hD = _cornerHeight[Mathf.Max(0, z - 1) * stride + x];
            float hU = _cornerHeight[Mathf.Min(vDepth, z + 1) * stride + x];
            float dx = (x > 0 && x < vWidth) ? 2f * vCellSize : vCellSize;
            float dz = (z > 0 && z < vDepth) ? 2f * vCellSize : vCellSize;
            _cornerNormals[vi] = new Vector3((hL - hR) / dx, 1f, (hD - hU) / dz).normalized;
        }

        _msVerts.Clear();
        _msUVs.Clear();
        _msNormals.Clear();
        _msTris.Clear();

        for (int z = 0; z < vDepth; z++)
        for (int x = 0; x < vWidth; x++)
        {
            int vBL = z * stride + x, vBR = vBL + 1, vTR = vBL + stride + 1, vTL = vBL + stride;
            float hBL = _cornerHeight[vBL],
                hBR = _cornerHeight[vBR],
                hTR = _cornerHeight[vTR],
                hTL = _cornerHeight[vTL];
            int config = (hBL > iso ? 1 : 0) | (hBR > iso ? 2 : 0) | (hTR > iso ? 4 : 0) | (hTL > iso ? 8 : 0);
            if (config == 0) continue;

            Vector3 pBL = _verts[vBL], pBR = _verts[vBR], pTR = _verts[vTR], pTL = _verts[vTL];
            Vector3 nBL = _cornerNormals[vBL],
                nBR = _cornerNormals[vBR],
                nTR = _cornerNormals[vTR],
                nTL = _cornerNormals[vTL];

            Vector3 pB = InterpEdge(pBL, pBR, hBL, hBR, iso, out float tB);
            Vector3 pR = InterpEdge(pBR, pTR, hBR, hTR, iso, out float tR);
            Vector3 pT = InterpEdge(pTL, pTR, hTL, hTR, iso, out float tT);
            Vector3 pL = InterpEdge(pBL, pTL, hBL, hTL, iso, out float tL);

            Vector3 nB = Vector3.Lerp(nBL, nBR, tB).normalized;
            Vector3 nR = Vector3.Lerp(nBR, nTR, tR).normalized;
            Vector3 nT = Vector3.Lerp(nTL, nTR, tT).normalized;
            Vector3 nL = Vector3.Lerp(nBL, nTL, tL).normalized;

            switch (config)
            {
                case 1: AddTri(pBL, pL, pB, nBL, nL, nB); break;
                case 2: AddTri(pB, pR, pBR, nB, nR, nBR); break;
                case 3: AddQuad(pBL, pL, pR, pBR, nBL, nL, nR, nBR); break;
                case 4: AddTri(pR, pT, pTR, nR, nT, nTR); break;
                case 5:
                    AddTri(pBL, pL, pB, nBL, nL, nB);
                    AddTri(pR, pT, pTR, nR, nT, nTR);
                    break;
                case 6: AddQuad(pB, pT, pTR, pBR, nB, nT, nTR, nBR); break;
                case 7: AddPent(pBL, pL, pT, pTR, pBR, nBL, nL, nT, nTR, nBR); break;
                case 8: AddTri(pL, pTL, pT, nL, nTL, nT); break;
                case 9: AddQuad(pBL, pTL, pT, pB, nBL, nTL, nT, nB); break;
                case 10:
                    AddTri(pB, pR, pBR, nB, nR, nBR);
                    AddTri(pL, pTL, pT, nL, nTL, nT);
                    break;
                case 11: AddPent(pBL, pTL, pT, pR, pBR, nBL, nTL, nT, nR, nBR); break;
                case 12: AddQuad(pL, pTL, pTR, pR, nL, nTL, nTR, nR); break;
                case 13: AddPent(pBL, pTL, pTR, pR, pB, nBL, nTL, nTR, nR, nB); break;
                case 14: AddPent(pB, pL, pTL, pTR, pBR, nB, nL, nTL, nTR, nBR); break;
                case 15: AddQuad(pBL, pTL, pTR, pBR, nBL, nTL, nTR, nBR); break;
            }
        }

        _mesh.Clear();
        _mesh.SetVertices(_msVerts);
        _mesh.SetUVs(0, _msUVs);
        _mesh.SetNormals(_msNormals);
        _mesh.SetTriangles(_msTris, 0);
    }

    public static void WeldBoundaryVertices(
        SubmarineWaterGrid gridA, Vector3 worldPosA, Vector3 dirIntoA,
        SubmarineWaterGrid gridB, Vector3 worldPosB, Vector3 dirIntoB,
        float minWorldY = float.NegativeInfinity,
        float maxWorldY = float.PositiveInfinity,
        int blendVisualCells = 2)
    {
        if (gridA._cornerHeight == null || gridB._cornerHeight == null) return;
        if (gridA._verts == null || gridB._verts == null) return;

        int vWidthA = gridA.width * gridA.visualSubdivision;
        int vDepthA = gridA.depth * gridA.visualSubdivision;
        float vCellA = gridA.cellSize / gridA.visualSubdivision;

        int vWidthB = gridB.width * gridB.visualSubdivision;
        int vDepthB = gridB.depth * gridB.visualSubdivision;
        float vCellB = gridB.cellSize / gridB.visualSubdivision;

        Vector3 localA = gridA.transform.InverseTransformPoint(worldPosA) - gridA.originLocal;
        int vxA = Mathf.Clamp(Mathf.RoundToInt(localA.x / vCellA), 0, vWidthA);
        int vzA = Mathf.Clamp(Mathf.RoundToInt(localA.z / vCellA), 0, vDepthA);
        int viA = vzA * (vWidthA + 1) + vxA;

        Vector3 localB = gridB.transform.InverseTransformPoint(worldPosB) - gridB.originLocal;
        int vxB = Mathf.Clamp(Mathf.RoundToInt(localB.x / vCellB), 0, vWidthB);
        int vzB = Mathf.Clamp(Mathf.RoundToInt(localB.z / vCellB), 0, vDepthB);
        int viB = vzB * (vWidthB + 1) + vxB;

        // Lecture stateless depuis _tempHeight (jamais polluée par LateUpdate)
        float hA = (gridA._tempHeight != null && viA < gridA._tempHeight.Length)
            ? gridA._tempHeight[viA]
            : gridA._cornerHeight[viA];
        float hB = (gridB._tempHeight != null && viB < gridB._tempHeight.Length)
            ? gridB._tempHeight[viB]
            : gridB._cornerHeight[viB];

        float worldYA = gridA.transform.TransformPoint(gridA.originLocal + new Vector3(0f, hA, 0f)).y;
        float worldYB = gridB.transform.TransformPoint(gridB.originLocal + new Vector3(0f, hB, 0f)).y;

        if (worldYA <= minWorldY && worldYB <= minWorldY)
            return;

        bool aAboveMax = worldYA > maxWorldY;
        bool bAboveMax = worldYB > maxWorldY;
        if (aAboveMax && bAboveMax)
            return;

        float targetWorldYA = worldYA;
        float targetWorldYB = worldYB;

        if (aAboveMax && !bAboveMax)
        {
            targetWorldYB = maxWorldY;
        }
        else if (bAboveMax && !aAboveMax)
        {
            targetWorldYA = maxWorldY;
        }
        else if (worldYA > minWorldY && worldYB <= minWorldY)
        {
            targetWorldYB = worldYA;
        }
        else if (worldYB > minWorldY && worldYA <= minWorldY)
        {
            targetWorldYA = worldYB;
        }
        else
        {
            float seamWorldY = (worldYA + worldYB) * 0.5f;
            targetWorldYA = seamWorldY;
            targetWorldYB = seamWorldY;
        }

        // Applique la soudure + un blend linéaire vers l'intérieur sur `blendVisualCells` cases visuelles
        ApplyBlendedSeam(gridA, worldPosA, dirIntoA, targetWorldYA, blendVisualCells);
        ApplyBlendedSeam(gridB, worldPosB, dirIntoB, targetWorldYB, blendVisualCells);
    }

    /// Transfère l'eau depuis un océan infini vers une cellule de la grille.
    public static void TransferFromOcean(
        SubmarineWaterGrid grid, Vector3 worldPos,
        float flowSpeed, float minWorldY, float maxWorldY, float dt)
    {
        int i = grid.WorldToCellIndex(worldPos);
        if (grid.isSolid[i]) return;

        float h = grid.waterHeight[i];

        float transferVol = flowSpeed * dt;

        float spaceInCell = (grid.maxWaterHeight - h) * grid.CellArea;
        if (transferVol <= spaceInCell)
        {
            grid.waterHeight[i] = h + transferVol / grid.CellArea;
        }
        else
        {
            // Remplit la cellule de la brèche au max, et répartit le surplus dans la salle
            grid.waterHeight[i] = grid.maxWaterHeight;
            float overflowVol = transferVol - spaceInCell;
            if (overflowVol > 0f)
                grid.AddWaterVolumeDistributed(overflowVol);
        }
    }

    /// Soude la bordure d'une grille vers l'océan (à hauteur maxWorldY) de façon stateless.
    public static void WeldBoundaryToOcean(
        SubmarineWaterGrid grid, Vector3 worldPos, Vector3 dirIntoGrid,
        float maxWorldY, int blendVisualCells = 2, float strength = 1f)
    {
        if (grid._cornerHeight == null || grid._verts == null) return;
        if (strength <= 0.001f) return;

        int vWidth = grid.width * grid.visualSubdivision;
        int vDepth = grid.depth * grid.visualSubdivision;
        float vCell = grid.cellSize / grid.visualSubdivision;

        Vector3 local = grid.transform.InverseTransformPoint(worldPos) - grid.originLocal;
        int vx = Mathf.Clamp(Mathf.RoundToInt(local.x / vCell), 0, vWidth);
        int vz = Mathf.Clamp(Mathf.RoundToInt(local.z / vCell), 0, vDepth);
        int vi = vz * (vWidth + 1) + vx;

        float baseH = (grid._tempHeight != null && vi < grid._tempHeight.Length)
            ? grid._tempHeight[vi]
            : grid._cornerHeight[vi];
        float baseWorldY = grid.transform.TransformPoint(grid.originLocal + new Vector3(0f, baseH, 0f)).y;

        // L'océan impose un MINIMUM (doorMaxY), mais n'écrase jamais l'eau
        // si le niveau de la salle est déjà au-dessus de la porte.
        float desiredWorldY = Mathf.Max(baseWorldY, maxWorldY);
        float targetWorldY = Mathf.Lerp(baseWorldY, desiredWorldY, Mathf.Clamp01(strength));
        ApplyBlendedSeam(grid, worldPos, dirIntoGrid, targetWorldY, blendVisualCells);
    }

    private static void ApplyBlendedSeam(
        SubmarineWaterGrid grid,
        Vector3 seamWorldPos,
        Vector3 dirIntoRoom,
        float targetWorldY,
        int blendVisualCells)
    {
        int vWidth = grid.width * grid.visualSubdivision;
        int vDepth = grid.depth * grid.visualSubdivision;
        float vCell = grid.cellSize / grid.visualSubdivision;
        int stride = vWidth + 1;

        float targetLocalH =
            grid.transform.InverseTransformPoint(new Vector3(seamWorldPos.x, targetWorldY, seamWorldPos.z)).y
            - grid.originLocal.y;
        targetLocalH = Mathf.Clamp(targetLocalH, 0f, grid.maxWaterHeight);

        for (int d = 0; d <= blendVisualCells; d++)
        {
            Vector3 sampleWorldPos = seamWorldPos + dirIntoRoom * (d * vCell);
            Vector3 local = grid.transform.InverseTransformPoint(sampleWorldPos) - grid.originLocal;
            int vx = Mathf.Clamp(Mathf.RoundToInt(local.x / vCell), 0, vWidth);
            int vz = Mathf.Clamp(Mathf.RoundToInt(local.z / vCell), 0, vDepth);
            int vi = vz * stride + vx;

            // d = 0 -> poids 1.0 (soudure exacte), d = blendVisualCells -> poids 0.0 (raccord naturel sur la grille)
            // t va de 0 (sur le seuil) à 1 (à l'intérieur de la salle)
            float t = blendVisualCells > 0 ? (float)d / (blendVisualCells + 1) : 1f;

            // Courbe quadratique (chute rapide après le seuil, raccord très doux en bas)
            float inv = 1f - t;
            float weight = inv * inv; // ou Mathf.Pow(inv, 3f) pour une chute encore plus serrée
            float baseH = (grid._tempHeight != null && vi < grid._tempHeight.Length)
                ? grid._tempHeight[vi]
                : grid._cornerHeight[vi];

            float finalH = Mathf.Clamp(Mathf.Lerp(baseH, targetLocalH, weight), 0f, grid.maxWaterHeight);
            grid._cornerHeight[vi] = finalH;
            grid._verts[vi].y = grid.originLocal.y + finalH;
        }
    }

    private float SampleWaterHeightBilinear(float fx, float fz)
    {
        int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, width - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, depth - 1);
        int x1 = Mathf.Min(x0 + 1, width - 1);
        int z1 = Mathf.Min(z0 + 1, depth - 1);

        float tx = Mathf.Clamp01(fx - x0);
        float tz = Mathf.Clamp01(fz - z0);

        float h00 = isSolid[z0 * width + x0] ? 0f : waterHeight[z0 * width + x0];
        float h10 = isSolid[z0 * width + x1] ? 0f : waterHeight[z0 * width + x1];
        float h01 = isSolid[z1 * width + x0] ? 0f : waterHeight[z1 * width + x0];
        float h11 = isSolid[z1 * width + x1] ? 0f : waterHeight[z1 * width + x1];

        float hx0 = Mathf.Lerp(h00, h10, tx);
        float hx1 = Mathf.Lerp(h01, h11, tx);
        return Mathf.Lerp(hx0, hx1, tz);
    }

    private Vector3 InterpEdge(Vector3 p1, Vector3 p2, float h1, float h2, float iso, out float t)
    {
        float diff = h2 - h1;
        t = Mathf.Abs(diff) < 0.00001f ? 0.5f : Mathf.Clamp01((iso - h1) / diff);
        Vector3 p = Vector3.Lerp(p1, p2, t);
        p.y = originLocal.y;
        return p;
    }

    private void AddTri(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
    {
        int i = _msVerts.Count;
        _msVerts.Add(a);
        _msVerts.Add(b);
        _msVerts.Add(c);
        _msUVs.Add(PosToUV(a));
        _msUVs.Add(PosToUV(b));
        _msUVs.Add(PosToUV(c));
        _msNormals.Add(na);
        _msNormals.Add(nb);
        _msNormals.Add(nc);
        _msTris.Add(i);
        _msTris.Add(i + 1);
        _msTris.Add(i + 2);
    }

    private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
    {
        int i = _msVerts.Count;
        _msVerts.Add(a);
        _msVerts.Add(b);
        _msVerts.Add(c);
        _msVerts.Add(d);
        _msUVs.Add(PosToUV(a));
        _msUVs.Add(PosToUV(b));
        _msUVs.Add(PosToUV(c));
        _msUVs.Add(PosToUV(d));
        _msNormals.Add(na);
        _msNormals.Add(nb);
        _msNormals.Add(nc);
        _msNormals.Add(nd);
        _msTris.Add(i);
        _msTris.Add(i + 1);
        _msTris.Add(i + 2);
        _msTris.Add(i);
        _msTris.Add(i + 2);
        _msTris.Add(i + 3);
    }

    private void AddPent(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 e, Vector3 na, Vector3 nb, Vector3 nc,
        Vector3 nd, Vector3 ne)
    {
        int i = _msVerts.Count;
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
        _msNormals.Add(na);
        _msNormals.Add(nb);
        _msNormals.Add(nc);
        _msNormals.Add(nd);
        _msNormals.Add(ne);
        _msTris.Add(i);
        _msTris.Add(i + 1);
        _msTris.Add(i + 2);
        _msTris.Add(i);
        _msTris.Add(i + 2);
        _msTris.Add(i + 3);
        _msTris.Add(i);
        _msTris.Add(i + 3);
        _msTris.Add(i + 4);
    }

    private Vector2 PosToUV(Vector3 p) =>
        new Vector2((p.x - originLocal.x) / (width * cellSize), (p.z - originLocal.z) / (depth * cellSize));

    private void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;

        // 1. Grille visuelle (subdivisée) : cyan léger
        if (drawVisualGrid && visualSubdivision > 0)
        {
            int vWidth = width * visualSubdivision;
            int vDepth = depth * visualSubdivision;
            float vCellSize = cellSize / visualSubdivision;

            Gizmos.color = new Color(0f, 1f, 1f, 0.35f);
            for (int z = 0; z <= vDepth; z++)
            {
                Vector3 start = originLocal + new Vector3(0f, 0f, z * vCellSize);
                Vector3 end = originLocal + new Vector3(vWidth * vCellSize, 0f, z * vCellSize);
                Gizmos.DrawLine(start, end);
            }

            for (int x = 0; x <= vWidth; x++)
            {
                Vector3 start = originLocal + new Vector3(x * vCellSize, 0f, 0f);
                Vector3 end = originLocal + new Vector3(x * vCellSize, 0f, vDepth * vCellSize);
                Gizmos.DrawLine(start, end);
            }

            // Hauteur visuelle à chaque sommet subdivisé (_cornerHeight)
            if (drawWaterHeights && _cornerHeight != null && _cornerHeight.Length == (vWidth + 1) * (vDepth + 1))
            {
                Gizmos.color = new Color(0f, 0.8f, 1f, 0.8f);
                int stride = vWidth + 1;
                for (int vz = 0; vz <= vDepth; vz++)
                for (int vx = 0; vx <= vWidth; vx++)
                {
                    float h = _cornerHeight[vz * stride + vx];
                    if (h <= 0.005f) continue;

                    Vector3 b = originLocal + new Vector3(vx * vCellSize, 0f, vz * vCellSize);
                    Vector3 t = originLocal +
                                new Vector3(vx * vCellSize, Mathf.Clamp(h, 0f, maxWaterHeight), vz * vCellSize);
                    Gizmos.DrawLine(b, t);
                }
            }
        }

        // 2. Grille physique (cellules de simulation) : jaune + cellules solides en rouge
        if (drawPhysicsGrid)
        {
            Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.8f);
            for (int z = 0; z <= depth; z++)
            {
                Vector3 start = originLocal + new Vector3(0f, 0.01f, z * cellSize);
                Vector3 end = originLocal + new Vector3(width * cellSize, 0.01f, z * cellSize);
                Gizmos.DrawLine(start, end);
            }

            for (int x = 0; x <= width; x++)
            {
                Vector3 start = originLocal + new Vector3(x * cellSize, 0.01f, 0f);
                Vector3 end = originLocal + new Vector3(x * cellSize, 0.01f, depth * cellSize);
                Gizmos.DrawLine(start, end);
            }

            if (isSolid != null && isSolid.Length == width * depth)
            {
                for (int z = 0; z < depth; z++)
                for (int x = 0; x < width; x++)
                {
                    int i = z * width + x;
                    Vector3 center = originLocal + new Vector3((x + 0.5f) * cellSize, 0f, (z + 0.5f) * cellSize);

                    if (isSolid[i])
                    {
                        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.45f);
                        Gizmos.DrawCube(center + new Vector3(0f, 0.02f, 0f),
                            new Vector3(cellSize * 0.9f, 0.04f, cellSize * 0.9f));
                    }
                    else if (drawWaterHeights && waterHeight != null && waterHeight.Length == width * depth)
                    {
                        float h = waterHeight[i];
                        if (h <= 0.005f) continue;

                        // Colonne translucide bleue représentant la hauteur physique exacte de la case
                        float clampedH = Mathf.Clamp(h, 0f, maxWaterHeight);
                        Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.25f);
                        Gizmos.DrawCube(center + new Vector3(0f, clampedH * 0.5f, 0f),
                            new Vector3(cellSize * 0.85f, clampedH, cellSize * 0.85f));
                    }
                }
            }

            // Enveloppe exacte de la zone d'eau (sol = originLocal.y, plafond = originLocal.y + maxWaterHeight)
            Gizmos.color = new Color(0f, 1f, 0.5f, 0.6f);
            Vector3 boundsSize = new Vector3(width * cellSize, maxWaterHeight, depth * cellSize);
            Vector3 boundsCenter = originLocal + boundsSize * 0.5f;
            Gizmos.DrawWireCube(boundsCenter, boundsSize);
        }
    }
}