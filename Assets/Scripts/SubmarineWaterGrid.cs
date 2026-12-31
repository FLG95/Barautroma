using System.Collections.Generic;
using UnityEngine;

public class SubmarineWaterGrid : MonoBehaviour
{
    [Header("Grille (auto-configurée par la salle)")]
    public int width = 8;
    public int depth = 8;
    public float cellSize = 0.75f;
    public Vector3 originLocal; // Coin min intérieur en local de la salle
    public float maxWaterHeight = 2.8f;

    [Header("Physique")]
    public float gravity = 9.81f;
    public float damping = 0.98f;
    public float pipeFactor = 6f;

    public float[] waterHeight;
    private float[] _fluxR, _fluxL, _fluxF, _fluxB;

    private Mesh _mesh;
    private Vector3[] _verts;
    private MeshRenderer _mr;
    private readonly List<Vector3> _msVerts = new List<Vector3>();
    private readonly List<Vector2> _msUVs = new List<Vector2>();
    private readonly List<int> _msTris = new List<int>();
    private float[] _cornerHeight;
    private float[] _smoothCornerHeight;
    private const float SmoothSpeed = 6f;

    public void InitializeForRoom(Vector3 roomSize, float targetCellSize, float floorOffsetY = 0.05f)
    {
        cellSize = Mathf.Max(0.1f, targetCellSize);
        width = Mathf.Max(1, Mathf.RoundToInt(roomSize.x / cellSize));
        depth = Mathf.Max(1, Mathf.RoundToInt(roomSize.z / cellSize));
        maxWaterHeight = Mathf.Max(0.1f, roomSize.y - floorOffsetY);
        originLocal = new Vector3(-roomSize.x * 0.5f, -roomSize.y * 0.5f + floorOffsetY, -roomSize.z * 0.5f);

        int count = width * depth;
        waterHeight = new float[count];
        _fluxR = new float[count];
        _fluxL = new float[count];
        _fluxF = new float[count];
        _fluxB = new float[count];
    }

    private void EnsureArrays()
    {
        int count = width * depth;
        if (waterHeight == null || waterHeight.Length != count)
            waterHeight = new float[count];
        if (_fluxR == null || _fluxR.Length != count)
        {
            _fluxR = new float[count];
            _fluxL = new float[count];
            _fluxF = new float[count];
            _fluxB = new float[count];
        }
    }
    
    private void Awake()
    {
        EnsureArrays();

        _mesh = new Mesh { name = "RoomWaterMesh" };
        _verts = new Vector3[(width + 1) * (depth + 1)];
        GetComponent<MeshFilter>().mesh = _mesh;

        _mr = GetComponent<MeshRenderer>();
        if (_mr != null) _mr.enabled = false;
    }

    private void FixedUpdate()
    {
        SimulateStep(Time.fixedDeltaTime);
        UpdateMeshVertices();
    }

    private void SimulateStep(float dt)
    {
        EnsureArrays();
        
        float slopeX = Mathf.Clamp(-transform.right.y, -0.5f, 0.5f) * cellSize;
        float slopeZ = Mathf.Clamp(-transform.forward.y, -0.5f, 0.5f) * cellSize;
        float accel = dt * pipeFactor * gravity / cellSize;

        for (int z = 0; z < depth; z++)
        for (int x = 0; x < width; x++)
        {
            int i = z * width + x;
            float h = waterHeight[i];
            if (h <= 0.00001f) { _fluxR[i] = _fluxL[i] = _fluxF[i] = _fluxB[i] = 0f; continue; }

            float fillRatio = Mathf.Clamp01(h / maxWaterHeight);
            float slopeFactor = fillRatio >= 0.9f ? 0f : (1f - fillRatio);
            float effX = slopeX * slopeFactor;
            float effZ = slopeZ * slopeFactor;

            _fluxR[i] = (x + 1 < width) ? Mathf.Max(0f, _fluxR[i] * damping + ((h - waterHeight[i + 1]) + effX) * accel) : 0f;
            _fluxL[i] = (x - 1 >= 0) ? Mathf.Max(0f, _fluxL[i] * damping + ((h - waterHeight[i - 1]) - effX) * accel) : 0f;
            _fluxF[i] = (z + 1 < depth) ? Mathf.Max(0f, _fluxF[i] * damping + ((h - waterHeight[i + width]) + effZ) * accel) : 0f;
            _fluxB[i] = (z - 1 >= 0) ? Mathf.Max(0f, _fluxB[i] * damping + ((h - waterHeight[i - width]) - effZ) * accel) : 0f;

            float outSum = (_fluxR[i] + _fluxL[i] + _fluxF[i] + _fluxB[i]) * dt;
            if (outSum > h)
            {
                float s = h / outSum;
                _fluxR[i] *= s; _fluxL[i] *= s; _fluxF[i] *= s; _fluxB[i] *= s;
            }
        }

        for (int z = 0; z < depth; z++)
        for (int x = 0; x < width; x++)
        {
            int i = z * width + x;
            float inFlow = 0f;
            if (x > 0) inFlow += _fluxR[i - 1];
            if (x < width - 1) inFlow += _fluxL[i + 1];
            if (z > 0) inFlow += _fluxF[i - width];
            if (z < depth - 1) inFlow += _fluxB[i + width];

            float outFlow = _fluxR[i] + _fluxL[i] + _fluxF[i] + _fluxB[i];
            waterHeight[i] = Mathf.Clamp(waterHeight[i] + (inFlow - outFlow) * dt, 0f, maxWaterHeight);
        }
    }

    // --- API pour les échanges inter-salles (WaterGap / SubmarineRoomWater) ---

    public int WorldToCellIndex(Vector3 worldPos)
    {
        Vector3 local = transform.InverseTransformPoint(worldPos) - originLocal;
        int x = Mathf.Clamp(Mathf.FloorToInt(local.x / cellSize), 0, width - 1);
        int z = Mathf.Clamp(Mathf.FloorToInt(local.z / cellSize), 0, depth - 1);
        return z * width + x;
    }

    public void AddWaterAtWorldPos(Vector3 worldPos, float amount)
    {
        if (waterHeight == null || waterHeight.Length == 0) return;
        int i = WorldToCellIndex(worldPos);
        waterHeight[i] = Mathf.Clamp(waterHeight[i] + amount, 0f, maxWaterHeight);
    }

    public void SyncRoomHeight(float targetFloodRatio, float syncSpeed = 6f)
    {
        if (waterHeight == null) return;
        float targetH = Mathf.Clamp01(targetFloodRatio) * maxWaterHeight;

        if (targetFloodRatio <= 0.001f)
        {
            for (int i = 0; i < waterHeight.Length; i++) waterHeight[i] = 0f;
            return;
        }

        float sum = 0f;
        for (int i = 0; i < waterHeight.Length; i++) sum += waterHeight[i];
        float avgH = sum / waterHeight.Length;
        float delta = (targetH - avgH) * Mathf.Clamp01(syncSpeed * Time.fixedDeltaTime);

        for (int i = 0; i < waterHeight.Length; i++)
            waterHeight[i] = Mathf.Clamp(waterHeight[i] + delta, 0f, maxWaterHeight);
    }

    // Garde ton UpdateMeshVertices() / Marching Squares habituel en retirant simplement les tests `isSolid` et `isOcean`
    private void UpdateMeshVertices()
    {
        int gridVertCount = (width + 1) * (depth + 1);
        if (_cornerHeight == null || _cornerHeight.Length != gridVertCount)
        {
            _cornerHeight = new float[gridVertCount];
            _smoothCornerHeight = new float[gridVertCount];
        }

        bool hasAnyWater = false;
        float iso = 0.005f;

        for (int z = 0; z <= depth; z++)
        for (int x = 0; x <= width; x++)
        {
            float sum = 0f; int count = 0;
            for (int dz = -1; dz <= 0; dz++)
            for (int dx = -1; dx <= 0; dx++)
            {
                int cx = x + dx, cz = z + dz;
                if (cx < 0 || cx >= width || cz < 0 || cz >= depth) continue;
                sum += waterHeight[cz * width + cx];
                count++;
            }

            int vi = z * (width + 1) + x;
            _smoothCornerHeight[vi] = Mathf.Lerp(_smoothCornerHeight[vi], count > 0 ? sum / count : 0f, SmoothSpeed * Time.deltaTime);
            float avgH = _smoothCornerHeight[vi];
            _cornerHeight[vi] = avgH;
            if (avgH > iso) hasAnyWater = true;

            _verts[vi] = new Vector3(
                originLocal.x + x * cellSize,
                originLocal.y + Mathf.Clamp(avgH, 0f, maxWaterHeight),
                originLocal.z + z * cellSize
            );
        }

        if (_mr != null && _mr.enabled != hasAnyWater) _mr.enabled = hasAnyWater;
        if (!hasAnyWater) return;

        _msVerts.Clear(); _msUVs.Clear(); _msTris.Clear();
        for (int z = 0; z < depth; z++)
        for (int x = 0; x < width; x++)
        {
            int vBL = z * (width + 1) + x, vBR = vBL + 1, vTR = vBL + width + 2, vTL = vBL + width + 1;
            float hBL = _cornerHeight[vBL], hBR = _cornerHeight[vBR], hTR = _cornerHeight[vTR], hTL = _cornerHeight[vTL];
            int config = (hBL > iso ? 1 : 0) | (hBR > iso ? 2 : 0) | (hTR > iso ? 4 : 0) | (hTL > iso ? 8 : 0);
            if (config == 0) continue;

            Vector3 pBL = _verts[vBL], pBR = _verts[vBR], pTR = _verts[vTR], pTL = _verts[vTL];
            Vector3 pB = InterpEdge(pBL, pBR, hBL, hBR, iso), pR = InterpEdge(pBR, pTR, hBR, hTR, iso);
            Vector3 pT = InterpEdge(pTL, pTR, hTL, hTR, iso), pL = InterpEdge(pBL, pTL, hBL, hTL, iso);

            switch (config)
            {
                case 1: AddTri(pBL, pL, pB); break;
                case 2: AddTri(pB, pR, pBR); break;
                case 3: AddQuad(pBL, pL, pR, pBR); break;
                case 4: AddTri(pR, pT, pTR); break;
                case 5: AddTri(pBL, pL, pB); AddTri(pR, pT, pTR); break;
                case 6: AddQuad(pB, pT, pTR, pBR); break;
                case 7: AddPent(pBL, pL, pT, pTR, pBR); break;
                case 8: AddTri(pL, pTL, pT); break;
                case 9: AddQuad(pBL, pTL, pT, pB); break;
                case 10: AddTri(pB, pR, pBR); AddTri(pL, pTL, pT); break;
                case 11: AddPent(pBL, pTL, pT, pR, pBR); break;
                case 12: AddQuad(pL, pTL, pTR, pR); break;
                case 13: AddPent(pBL, pTL, pTR, pR, pB); break;
                case 14: AddPent(pB, pL, pTL, pTR, pBR); break;
                case 15: AddQuad(pBL, pTL, pTR, pBR); break;
            }
        }

        _mesh.Clear();
        _mesh.SetVertices(_msVerts);
        _mesh.SetUVs(0, _msUVs);
        _mesh.SetTriangles(_msTris, 0);
        _mesh.RecalculateNormals();
    }

    private Vector3 InterpEdge(Vector3 p1, Vector3 p2, float h1, float h2, float iso)
    {
        float diff = h2 - h1;
        float t = Mathf.Abs(diff) < 0.00001f ? 0.5f : Mathf.Clamp01((iso - h1) / diff);
        Vector3 p = Vector3.Lerp(p1, p2, t);
        p.y = originLocal.y;
        return p;
    }

    private void AddTri(Vector3 a, Vector3 b, Vector3 c)
    {
        int i = _msVerts.Count;
        _msVerts.Add(a); _msVerts.Add(b); _msVerts.Add(c);
        _msUVs.Add(PosToUV(a)); _msUVs.Add(PosToUV(b)); _msUVs.Add(PosToUV(c));
        _msTris.Add(i); _msTris.Add(i + 1); _msTris.Add(i + 2);
    }

    private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int i = _msVerts.Count;
        _msVerts.Add(a); _msVerts.Add(b); _msVerts.Add(c); _msVerts.Add(d);
        _msUVs.Add(PosToUV(a)); _msUVs.Add(PosToUV(b)); _msUVs.Add(PosToUV(c)); _msUVs.Add(PosToUV(d));
        _msTris.Add(i); _msTris.Add(i + 1); _msTris.Add(i + 2);
        _msTris.Add(i); _msTris.Add(i + 2); _msTris.Add(i + 3);
    }

    private void AddPent(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 e)
    {
        int i = _msVerts.Count;
        _msVerts.Add(a); _msVerts.Add(b); _msVerts.Add(c); _msVerts.Add(d); _msVerts.Add(e);
        _msUVs.Add(PosToUV(a)); _msUVs.Add(PosToUV(b)); _msUVs.Add(PosToUV(c)); _msUVs.Add(PosToUV(d)); _msUVs.Add(PosToUV(e));
        _msTris.Add(i); _msTris.Add(i + 1); _msTris.Add(i + 2);
        _msTris.Add(i); _msTris.Add(i + 2); _msTris.Add(i + 3);
        _msTris.Add(i); _msTris.Add(i + 3); _msTris.Add(i + 4);
    }

    private Vector2 PosToUV(Vector3 p) =>
        new Vector2((p.x - originLocal.x) / (width * cellSize), (p.z - originLocal.z) / (depth * cellSize));

    private void OnDrawGizmosSelected()
    {
#if UNITY_EDITOR
        if (UnityEditor.Selection.activeGameObject != gameObject) return;
#endif

        Gizmos.matrix = transform.localToWorldMatrix;

        Vector3 size = new Vector3(width * cellSize, maxWaterHeight, depth * cellSize);
        Vector3 localCenter = originLocal + size * 0.5f;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(localCenter, size);

        if (waterHeight == null || waterHeight.Length != width * depth) return;

        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = z * width + x;
                float h = waterHeight[i];

                if (h > 0.01f)
                {
                    Vector3 p = originLocal + new Vector3((x + 0.5f) * cellSize, h * 0.5f, (z + 0.5f) * cellSize);
                    Gizmos.color = new Color(0f, 0.5f, 1f, 0.4f);
                    Gizmos.DrawCube(p, new Vector3(cellSize * 0.9f, h, cellSize * 0.9f));
                }
            }
        }
    }
}