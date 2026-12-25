using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[ExecuteInEditMode]
public class SubmarineBuilderManager : MonoBehaviour
{
    [Header("Paramètres")]
    public float wallThickness = 0.25f;
    public float planeTolerance = 0.05f;
    public float minSegmentSize = 0.05f;
    public float maxHullSegmentSize = 2.0f; // Taille cible des dalles de coque (0 = désactivé)

    [Header("Matériaux (optionnel, repris sinon depuis les salles)")]
    public Material sharedWallMaterial;

    public Material sharedFloorMaterial;

    [Header("Simulation d'eau")] public SubmarineWaterGrid waterGrid;

    [Header("Simulation d'eau (Auto-génération par étage)")]
    public Material waterMaterial;
    
    [Header("Debug / Éditeur")]
    public bool hideRightWalls = false;
    public bool hideParticleGizmos = false;
    
    public float waterCellSize = 0.5f;
    public float floorTolerance = 0.35f; // Deux salles dont le sol est à moins de 35cm d'écart = même étage

    private struct RoomFace
    {
        public SubmarineRoomBuilder room;
        public SubmarineRoomBuilder.WallType type;
        public int thinAxis; // 0 = X (Left/Right), 1 = Y (Floor/Ceiling), 2 = Z (Front/Back)
        public float planePos; // Position sur l'axe fin (en local du manager)
        public Vector2 minUV; // Bornes sur les 2 autres axes
        public Vector2 maxUV;
        public bool isFloorOrCeiling;
        public bool isRoof;
        public Material material;
        public GameObject breachPrefab;
    }

    [ContextMenu("Générer toutes les salles + Découper murs et sols communs")]
    public void BuildAllAndMerge()
    {
        SubmarineRoomBuilder[] rooms = GetComponentsInChildren<SubmarineRoomBuilder>();
        WaterDoor[] doors = GetComponentsInChildren<WaterDoor>();
        WaterSas[] sases = GetComponentsInChildren<WaterSas>();

        if (waterGrid == null)
            waterGrid = GetComponentInChildren<SubmarineWaterGrid>();

        // 1. Générer le trigger de chaque salle
        foreach (var room in rooms)
        {
            room.BuildRoom();
            Transform hullRoot = room.transform.Find("Hull_Colliders");
            Transform visualRoot = room.transform.Find("Room_Visuals");
            if (hullRoot != null) ClearChildren(hullRoot);
            if (visualRoot != null) ClearChildren(visualRoot);
        }

        // Nettoyer l'ancien conteneur généré par le manager
        Transform mergedRoot = transform.Find("Merged_Structure");
        if (mergedRoot != null) DestroyImmediate(mergedRoot.gameObject);
        mergedRoot = new GameObject("Merged_Structure").transform;
        mergedRoot.SetParent(transform, false);

        // 2. Extraire les 6 faces théoriques de chaque salle (en repère local du manager)
        List<RoomFace> allFaces = new List<RoomFace>();
        foreach (var room in rooms)
        {
            Vector3 center = transform.InverseTransformPoint(room.transform.position);
            Vector3 half = room.roomSize * 0.5f;

            Vector3 min = center - half;
            Vector3 max = center + half;

            AddFace(allFaces, room, room.leftWall, 0, min.x, new Vector2(min.y, min.z), new Vector2(max.y, max.z),
                false, false, room.wallMaterial);
            AddFace(allFaces, room, room.rightWall, 0, max.x, new Vector2(min.y, min.z), new Vector2(max.y, max.z),
                false, false, room.wallMaterial);
            AddFace(allFaces, room, room.floor, 1, min.y, new Vector2(min.x, min.z), new Vector2(max.x, max.z), true,
                false, room.floorMaterial);
            AddFace(allFaces, room, room.ceiling, 1, max.y, new Vector2(min.x, min.z), new Vector2(max.x, max.z), true,
                true, room.ceilingMaterial);
            AddFace(allFaces, room, room.backWall, 2, min.z, new Vector2(min.x, min.y), new Vector2(max.x, max.y),
                false, false, room.wallMaterial);
            AddFace(allFaces, room, room.frontWall, 2, max.z, new Vector2(min.x, min.y), new Vector2(max.x, max.y),
                false, false, room.wallMaterial);
        }

        // 3. Regrouper les faces qui sont sur le même plan
        List<List<RoomFace>> planes = GroupByPlane(allFaces);

        int sharedCount = 0;
        int exteriorCount = 0;
        int doorCutCount = 0;

        // 4. Découper chaque plan en une grille exacte
        foreach (var planeFaces in planes)
        {
            int thinAxis = planeFaces[0].thinAxis;
            float planePos = planeFaces.Average(f => f.planePos);

            List<float> uCuts = new List<float>();
            List<float> vCuts = new List<float>();

            foreach (var f in planeFaces)
            {
                uCuts.Add(f.minUV.x);
                uCuts.Add(f.maxUV.x);
                vCuts.Add(f.minUV.y);
                vCuts.Add(f.maxUV.y);
            }

            foreach (var door in doors)
            {
                if (IsDoorOnPlane(door, thinAxis, planePos, out float dU, out float dV, out float halfU,
                        out float halfV))
                {
                    uCuts.Add(dU - halfU);
                    uCuts.Add(dU + halfU);
                    vCuts.Add(dV - halfV);
                    vCuts.Add(dV + halfV);
                }
            }

            foreach (var sas in sases)
            {
                if (IsSasOnPlane(sas, thinAxis, planePos, out float sU, out float sV, out float halfU, out float halfV))
                {
                    uCuts.Add(sU - halfU);
                    uCuts.Add(sU + halfU);
                    vCuts.Add(sV - halfV);
                    vCuts.Add(sV + halfV);
                }
            }

            uCuts = DeduplicateSorted(uCuts, minSegmentSize);
            vCuts = DeduplicateSorted(vCuts, minSegmentSize);

            // Subdivise les grands pans de mur en dalles régulières pour des dégâts localisés
            uCuts = SubdivideCuts(uCuts, maxHullSegmentSize);
            vCuts = SubdivideCuts(vCuts, maxHullSegmentSize);

            for (int iu = 0; iu < uCuts.Count - 1; iu++)
            {
                for (int iv = 0; iv < vCuts.Count - 1; iv++)
                {
                    float u0 = uCuts[iu], u1 = uCuts[iu + 1];
                    float v0 = vCuts[iv], v1 = vCuts[iv + 1];
                    Vector2 cellCenter = new Vector2((u0 + u1) * 0.5f, (v0 + v1) * 0.5f);

                    List<RoomFace> covering = planeFaces.Where(f =>
                        cellCenter.x >= f.minUV.x - 0.001f && cellCenter.x <= f.maxUV.x + 0.001f &&
                        cellCenter.y >= f.minUV.y - 0.001f && cellCenter.y <= f.maxUV.y + 0.001f
                    ).ToList();

                    if (covering.Count == 0) continue;

                    bool isDoorOpening = false;
                    foreach (var door in doors)
                    {
                        if (IsDoorOnPlane(door, thinAxis, planePos, out float dU, out float dV, out float halfU,
                                out float halfV))
                        {
                            if (cellCenter.x > dU - halfU + 0.001f && cellCenter.x < dU + halfU - 0.001f &&
                                cellCenter.y > dV - halfV + 0.001f && cellCenter.y < dV + halfV - 0.001f)
                            {
                                isDoorOpening = true;
                                break;
                            }
                        }
                    }

                    if (!isDoorOpening)
                    {
                        foreach (var sas in sases)
                        {
                            if (IsSasOnPlane(sas, thinAxis, planePos, out float sU, out float sV, out float halfU,
                                    out float halfV))
                            {
                                if (cellCenter.x > sU - halfU + 0.001f && cellCenter.x < sU + halfU - 0.001f &&
                                    cellCenter.y > sV - halfV + 0.001f && cellCenter.y < sV + halfV - 0.001f)
                                {
                                    isDoorOpening = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (isDoorOpening)
                    {
                        doorCutCount++;
                        continue;
                    }

                    RoomFace refFace = covering[0];

                    Vector3 pos = Vector3.zero;
                    Vector3 size = Vector3.zero;
                    SetAxisValues(ref pos, thinAxis, planePos, (u0 + u1) * 0.5f, (v0 + v1) * 0.5f);
                    SetAxisValues(ref size, thinAxis, wallThickness, u1 - u0, v1 - v0);

                    Vector3 offset = Vector3.zero;
                    if (thinAxis == 0) offset.x = wallThickness * 0.6f;
                    else if (thinAxis == 1) offset.y = wallThickness * 0.6f;
                    else offset.z = wallThickness * 0.6f;

                    bool sideAInside = IsInsideAnyOtherRoom(pos + offset, refFace.room, rooms);
                    bool sideBInside = IsInsideAnyOtherRoom(pos - offset, refFace.room, rooms);

                    bool isShared = (sideAInside && sideBInside) ||
                                    covering.Select(c => c.room).Distinct().Count() >= 2;

                    CreateSegment(mergedRoot, pos, size, isShared, refFace);

                    if (isShared) sharedCount++;
                    else exteriorCount++;
                }
            }
        }

        // 5. Générer les grilles visuelles par étage + le système volumétrique
        BuildWaterGridsByFloor(rooms, mergedRoot);
        SetupVolumetricWater(rooms, doors, sases);
    }

    private bool IsDoorOnPlane(WaterDoor door, int thinAxis, float planePos, out float dU, out float dV,
        out float halfU, out float halfV)
    {
        dU = dV = halfU = halfV = 0f;
        if (door == null || thinAxis == 1) return false;

        Vector3 doorLocal = transform.InverseTransformPoint(door.transform.position);
        float doorPlanePos = thinAxis == 0 ? doorLocal.x : doorLocal.z;

        if (Mathf.Abs(doorPlanePos - planePos) > planeTolerance + wallThickness)
            return false;

        Vector2 halfOpen = door.GetOpeningSize() * 0.5f;

        if (thinAxis == 0)
        {
            dU = doorLocal.y;
            dV = doorLocal.z;
            halfU = halfOpen.y;
            halfV = halfOpen.x;
        }
        else
        {
            dU = doorLocal.x;
            dV = doorLocal.y;
            halfU = halfOpen.x;
            halfV = halfOpen.y;
        }

        return true;
    }

    private void CreateSegment(Transform parent, Vector3 localPos, Vector3 size, bool isShared, RoomFace refFace)
    {
        string prefix = isShared
            ? (refFace.isFloorOrCeiling ? "SharedFloor" : "SharedWall")
            : (refFace.isFloorOrCeiling
                ? (refFace.isRoof ? "Hull_Roof" : "Hull_Floor")
                : (refFace.type == SubmarineRoomBuilder.WallType.ExteriorHull ? "Hull_Wall" : "Wall"));

        GameObject go = new GameObject(prefix);
        go.layer = LayerMask.NameToLayer("Submarine");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;


        BoxCollider col = go.AddComponent<BoxCollider>();
        col.isTrigger = false;
        col.size = size;

        SubmarineHull hull = go.AddComponent<SubmarineHull>();
        hull.isExterior = !isShared;
        hull.room = refFace.room.GetComponent<SubmarineRoom>();
        hull.hullRenderer = null;

        if (isShared)
        {
            WaterGap gap = go.AddComponent<WaterGap>();
            gap.openRatio = 0f; // Étanche tant que la cloison est intacte

            // Détermine l'axe perpendiculaire à la cloison (en local du manager)
            Vector3 localNormal = Vector3.zero;
            if (refFace.isFloorOrCeiling)
            {
                gap.gapType = WaterGap.GapType.VerticalHatch;
                localNormal = Vector3.up;
            }
            else
            {
                gap.gapType = WaterGap.GapType.HorizontalDoor;
                // Détecte si le mur est fin sur X ou sur Z
                localNormal = (size.x < size.z) ? Vector3.right : Vector3.forward;
            }

            Vector3 worldNormal = parent.TransformDirection(localNormal);
            Vector3 worldOffset = worldNormal * (wallThickness + 0.5f);

            // Stocke les références dans la scène (seront trouvées parmi tous les SubmarineRoomWater)
            var allWaterRooms = new List<SubmarineRoomWater>(GetComponentsInChildren<SubmarineRoomWater>());
            gap.roomA = FindRoomWaterAt(go.transform.position + worldOffset, allWaterRooms);
            gap.roomB = FindRoomWaterAt(go.transform.position - worldOffset, allWaterRooms);

            if (gap.roomA != null) gap.visualGridA = GetWaterGridAtWorldPos(gap.roomA.transform.position);
            if (gap.roomB != null) gap.visualGridB = GetWaterGridAtWorldPos(gap.roomB.transform.position);

            hull.internalGap = gap;
        }
        else if (refFace.breachPrefab != null)
        {
            GameObject jetGO = Instantiate(refFace.breachPrefab, go.transform);

            Vector3 localRoom = go.transform.InverseTransformPoint(refFace.room.transform.position);
            Vector3 half = size * 0.5f;
            float margin = 0.05f;

            Vector3 localPosOnInnerFace = Vector3.zero;
            Vector3 localNormal = Vector3.forward;

            // Détecte l'axe fin (X, Y ou Z) et se place exactement sur la face tournée vers la salle
            if (size.x <= size.y && size.x <= size.z)
            {
                float sign = Mathf.Sign(localRoom.x);
                localPosOnInnerFace.x = sign * (half.x + margin);
                localNormal = Vector3.right * sign;
            }
            else if (size.y <= size.x && size.y <= size.z)
            {
                float sign = Mathf.Sign(localRoom.y);
                localPosOnInnerFace.y = sign * (half.y + margin);
                localNormal = Vector3.up * sign;
            }
            else
            {
                float sign = Mathf.Sign(localRoom.z);
                localPosOnInnerFace.z = sign * (half.z + margin);
                localNormal = Vector3.forward * sign;
            }

            jetGO.transform.localPosition = localPosOnInnerFace;
            jetGO.transform.localRotation = Quaternion.LookRotation(localNormal);

            hull.waterJetEffect = jetGO.GetComponentInChildren<ParticleSystem>();
        }
        
        if (refFace.room.generateVisuals)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Visual";
            cube.transform.SetParent(go.transform, false);
            cube.transform.localPosition = Vector3.zero;
            cube.transform.localScale = size;

            if (cube.TryGetComponent<BoxCollider>(out var visualCol))
                DestroyImmediate(visualCol);

            Material mat = isShared
                ? (refFace.isFloorOrCeiling
                    ? (sharedFloorMaterial ?? refFace.material)
                    : (sharedWallMaterial ?? refFace.material))
                : refFace.material;

            if (mat != null && cube.TryGetComponent<MeshRenderer>(out var renderer))
                renderer.sharedMaterial = mat;
        }
    }

    private void AddFace(List<RoomFace> list, SubmarineRoomBuilder room, SubmarineRoomBuilder.WallType type,
        int thinAxis, float planePos, Vector2 minUV, Vector2 maxUV, bool isFloorOrCeiling, bool isRoof, Material mat)
    {
        if (type == SubmarineRoomBuilder.WallType.None) return;

        list.Add(new RoomFace
        {
            room = room,
            type = type,
            thinAxis = thinAxis,
            planePos = planePos,
            minUV = minUV,
            maxUV = maxUV,
            isFloorOrCeiling = isFloorOrCeiling,
            isRoof = isRoof,
            material = mat,
            breachPrefab = room.breachPrefab
        });
    }

    private bool IsInsideAnyOtherRoom(Vector3 localPoint, SubmarineRoomBuilder ignoreRoom,
        SubmarineRoomBuilder[] allRooms)
    {
        foreach (var r in allRooms)
        {
            if (r == ignoreRoom) continue;

            Vector3 center = transform.InverseTransformPoint(r.transform.position);
            Vector3 half = r.roomSize * 0.5f;

            if (localPoint.x > center.x - half.x + 0.01f && localPoint.x < center.x + half.x - 0.01f &&
                localPoint.y > center.y - half.y + 0.01f && localPoint.y < center.y + half.y - 0.01f &&
                localPoint.z > center.z - half.z + 0.01f && localPoint.z < center.z + half.z - 0.01f)
            {
                return true;
            }
        }

        return false;
    }

    private List<List<RoomFace>> GroupByPlane(List<RoomFace> faces)
    {
        List<List<RoomFace>> groups = new List<List<RoomFace>>();
        foreach (var f in faces)
        {
            bool added = false;
            foreach (var g in groups)
            {
                if (g[0].thinAxis == f.thinAxis && Mathf.Abs(g[0].planePos - f.planePos) <= planeTolerance)
                {
                    g.Add(f);
                    added = true;
                    break;
                }
            }

            if (!added) groups.Add(new List<RoomFace> { f });
        }

        return groups;
    }

    private List<float> DeduplicateSorted(List<float> values, float minGap)
    {
        values.Sort();
        List<float> result = new List<float>();
        foreach (float v in values)
        {
            if (result.Count == 0 || v - result[result.Count - 1] >= minGap)
                result.Add(v);
        }

        return result;
    }

    private void SetAxisValues(ref Vector3 v, int thinAxis, float thinVal, float uVal, float vVal)
    {
        if (thinAxis == 0)
        {
            v.x = thinVal;
            v.y = uVal;
            v.z = vVal;
        }
        else if (thinAxis == 1)
        {
            v.y = thinVal;
            v.x = uVal;
            v.z = vVal;
        }
        else
        {
            v.z = thinVal;
            v.x = uVal;
            v.y = vVal;
        }
    }

    private void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            DestroyImmediate(parent.GetChild(i).gameObject);
        }
    }

    [ContextMenu("ClearAllRooms")]
    public void ClearAllRooms()
    {
        SubmarineRoomBuilder[] rooms = GetComponentsInChildren<SubmarineRoomBuilder>();
        foreach (var room in rooms)
        {
            room.ClearRoom();
        }

        Transform mergedRoot = transform.Find("Merged_Structure");
        if (mergedRoot != null)
        {
            DestroyImmediate(mergedRoot.gameObject);
        }

        // Supprime toutes les grilles d'eau auto-générées
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name.StartsWith("WaterGrid_Floor_"))
            {
                DestroyImmediate(child.gameObject);
            }
        }

        waterGrid = null;
    }

    public SubmarineWaterGrid GetWaterGridAtWorldPos(Vector3 worldPos)
    {
        var grids = GetComponentsInChildren<SubmarineWaterGrid>();
        foreach (var grid in grids)
        {
            if (grid.ContainsWorldPos(worldPos))
                return grid;
        }

        return grids.Length > 0 ? grids[0] : null;
    }

    private void BuildWaterGridsByFloor(SubmarineRoomBuilder[] rooms, Transform mergedRoot)
    {
        // Supprime les anciennes grilles auto-générées
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name.StartsWith("WaterGrid_Floor_"))
                DestroyImmediate(child.gameObject);
        }

        if (rooms == null || rooms.Length == 0) return;

        // 1. Regrouper les salles par hauteur de sol (étages)
        var floorGroups = new List<List<SubmarineRoomBuilder>>();
        foreach (var room in rooms)
        {
            Vector3 localCenter = transform.InverseTransformPoint(room.transform.position);
            float roomFloorY = localCenter.y - room.roomSize.y * 0.5f;

            List<SubmarineRoomBuilder> matchingGroup = null;
            foreach (var group in floorGroups)
            {
                Vector3 refCenter = transform.InverseTransformPoint(group[0].transform.position);
                float refFloorY = refCenter.y - group[0].roomSize.y * 0.5f;

                if (Mathf.Abs(roomFloorY - refFloorY) <= floorTolerance)
                {
                    matchingGroup = group;
                    break;
                }
            }

            if (matchingGroup == null)
            {
                matchingGroup = new List<SubmarineRoomBuilder>();
                floorGroups.Add(matchingGroup);
            }

            matchingGroup.Add(room);
        }

        // Trier les étages du plus bas au plus haut
        floorGroups = floorGroups.OrderBy(g =>
        {
            Vector3 c = transform.InverseTransformPoint(g[0].transform.position);
            return c.y - g[0].roomSize.y * 0.5f;
        }).ToList();

        // 2. Créer un GameObject WaterGrid pour chaque étage
        // 2. Créer un GameObject WaterGrid pour chaque étage
        List<SubmarineWaterGrid> createdGrids = new List<SubmarineWaterGrid>();

        for (int i = 0; i < floorGroups.Count; i++)
        {
            var group = floorGroups[i];
            float minY = float.MaxValue;
            float maxY = float.MinValue;

            foreach (var room in group)
            {
                Vector3 c = transform.InverseTransformPoint(room.transform.position);
                float halfY = room.roomSize.y * 0.5f;
                minY = Mathf.Min(minY, c.y - halfY);
                maxY = Mathf.Max(maxY, c.y + halfY);
            }

            GameObject gridGO = new GameObject($"WaterGrid_Floor_{i}");
            gridGO.transform.SetParent(transform, false);
            gridGO.transform.localPosition = Vector3.zero;
            gridGO.transform.localRotation = Quaternion.identity;

            var mr = gridGO.AddComponent<MeshRenderer>();
            if (waterMaterial != null)
                mr.sharedMaterial = waterMaterial;

            gridGO.AddComponent<MeshFilter>();
            var grid = gridGO.AddComponent<SubmarineWaterGrid>();

            grid.cellSize = waterCellSize;
            grid.floorMinY = minY;
            grid.floorMaxY = maxY;
            grid.mergedStructure = mergedRoot;
            grid.autoFitToStructure = false;

            // Calcule les bornes X/Z uniquement à partir des salles de cet étage
            Bounds floorBounds = new Bounds();
            bool hasBounds = false;
            foreach (var room in group)
            {
                Vector3 c = transform.InverseTransformPoint(room.transform.position);
                Vector3 half = room.roomSize * 0.5f;
                if (!hasBounds)
                {
                    floorBounds = new Bounds(c, Vector3.zero);
                    hasBounds = true;
                }

                floorBounds.Encapsulate(c - half);
                floorBounds.Encapsulate(c + half);
            }

            float pad = Mathf.Max(waterCellSize * 1.5f, wallThickness + waterCellSize);
            float floorTopY = minY + wallThickness * 0.5f + 0.02f;
            float ceilingBottomY = maxY - wallThickness * 0.5f - 0.02f;

            grid.floorMinY = floorTopY;
            grid.floorMaxY = ceilingBottomY;
            grid.originLocal = new Vector3(floorBounds.min.x - pad, floorTopY, floorBounds.min.z - pad);
            grid.width = Mathf.Max(1, Mathf.CeilToInt((floorBounds.size.x + pad * 2f) / waterCellSize));
            grid.depth = Mathf.Max(1, Mathf.CeilToInt((floorBounds.size.z + pad * 2f) / waterCellSize));

            grid.BakeWallsFromStructure();
            createdGrids.Add(grid);
        }

        // 3. Lier automatiquement lowerGrid et upperGrid entre chaque étage consécutif
        for (int i = 0; i < createdGrids.Count; i++)
        {
            createdGrids[i].lowerGrid = (i > 0) ? createdGrids[i - 1] : null;
            createdGrids[i].upperGrid = (i < createdGrids.Count - 1) ? createdGrids[i + 1] : null;

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(createdGrids[i]);
#endif
        }

        // Assigne aussi la grille du bas par défaut sur le manager si vide
        if (createdGrids.Count > 0 && waterGrid == null)
            waterGrid = createdGrids[0];

        Debug.Log($"[SubmarineBuilder] {floorGroups.Count} WaterGrid(s) généré(s) et lié(s) automatiquement.");
    }


    private bool IsSasOnPlane(WaterSas sas, int thinAxis, float planePos, out float dU, out float dV, out float halfU,
        out float halfV)
    {
        dU = dV = halfU = halfV = 0f;
        // Le sas est horizontal : on ne découpe que les sols et plafonds (thinAxis == 1)
        if (sas == null || thinAxis != 1) return false;

        Vector3 sasLocal = transform.InverseTransformPoint(sas.transform.position);
        if (Mathf.Abs(sasLocal.y - planePos) > planeTolerance + wallThickness)
            return false;

        Vector2 halfOpen = sas.GetOpeningSize() * 0.5f;
        dU = sasLocal.x;
        dV = sasLocal.z;
        halfU = halfOpen.x; // Taille sur X
        halfV = halfOpen.y; // Taille sur Z

        return true;
    }

    private void SetupVolumetricWater(SubmarineRoomBuilder[] rooms, WaterDoor[] doors, WaterSas[] sases)
    {
        // 1. Configurer un SubmarineRoomWater sur chaque salle
        List<SubmarineRoomWater> waterRooms = new List<SubmarineRoomWater>();
        foreach (var rb in rooms)
        {
            var rw = rb.GetComponent<SubmarineRoomWater>();
            if (rw == null) rw = rb.gameObject.AddComponent<SubmarineRoomWater>();

            rw.roomSize = rb.roomSize;

            // Supprime l'ancien Quad plat s'il existe (on utilise les grilles)
            Transform oldSurf = rb.transform.Find("WaterSurface");
            if (oldSurf != null)
                DestroyImmediate(oldSurf.gameObject);

            rw.visualGrid = GetWaterGridAtWorldPos(rb.transform.position);
            waterRooms.Add(rw);

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(rw);
#endif
        }

        // 2. Lier automatiquement les portes (HorizontalDoor)
        foreach (var door in doors)
        {
            var gap = door.GetComponent<WaterGap>();
            if (gap == null) gap = door.gameObject.AddComponent<WaterGap>();

            gap.gapType = WaterGap.GapType.HorizontalDoor;

            Vector3 offset = door.transform.forward * (wallThickness + 0.5f);
            gap.roomA = FindRoomWaterAt(door.transform.position + offset, waterRooms);
            gap.roomB = FindRoomWaterAt(door.transform.position - offset, waterRooms);

            // Lie les grilles visuelles pour les vagues devant la porte
            if (gap.roomA != null) gap.visualGridA = GetWaterGridAtWorldPos(gap.roomA.transform.position);
            if (gap.roomB != null) gap.visualGridB = GetWaterGridAtWorldPos(gap.roomB.transform.position);

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(gap);
#endif
        }

        // 3. Lier automatiquement les sas verticaux (VerticalHatch)
        foreach (var sas in sases)
        {
            var gap = sas.GetComponent<WaterGap>();
            if (gap == null) gap = sas.gameObject.AddComponent<WaterGap>();

            gap.gapType = WaterGap.GapType.VerticalHatch;

            gap.roomA = FindRoomWaterAt(sas.transform.position + Vector3.up * 0.5f, waterRooms);
            gap.roomB = FindRoomWaterAt(sas.transform.position + Vector3.down * 0.5f, waterRooms);

            if (gap.roomA != null) gap.visualGridA = GetWaterGridAtWorldPos(gap.roomA.transform.position);
            if (gap.roomB != null) gap.visualGridB = GetWaterGridAtWorldPos(gap.roomB.transform.position);

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(gap);
#endif
        }
        
        // 4. Lier les WaterGap des cloisons internes (SharedWall / SharedFloor)
        var internalHulls = GetComponentsInChildren<SubmarineHull>();
        foreach (var h in internalHulls)
        {
            if (h.isExterior || h.internalGap == null) continue;
            var gap = h.internalGap;

            Vector3 localNormal = (gap.gapType == WaterGap.GapType.VerticalHatch)
                ? Vector3.up
                : (h.GetComponent<BoxCollider>().size.x < h.GetComponent<BoxCollider>().size.z ? Vector3.right : Vector3.forward);

            Vector3 worldOffset = h.transform.parent.TransformDirection(localNormal) * (wallThickness + 0.5f);
            gap.roomA = FindRoomWaterAt(h.transform.position + worldOffset, waterRooms);
            gap.roomB = FindRoomWaterAt(h.transform.position - worldOffset, waterRooms);

            if (gap.roomA != null) gap.visualGridA = GetWaterGridAtWorldPos(gap.roomA.transform.position);
            if (gap.roomB != null) gap.visualGridB = GetWaterGridAtWorldPos(gap.roomB.transform.position);

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(gap);
#endif
        }

        Debug.Log(
            $"[SubmarineBuilder] Eau volumétrique configurée : {waterRooms.Count} salles, {doors.Length} portes, {sases.Length} sas.");
    }

    private SubmarineRoomWater FindRoomWaterAt(Vector3 worldPos, List<SubmarineRoomWater> waterRooms)
    {
        foreach (var rw in waterRooms)
        {
            Vector3 local = rw.transform.InverseTransformPoint(worldPos);
            Vector3 half = rw.roomSize * 0.5f;
            if (Mathf.Abs(local.x) <= half.x + 0.05f &&
                Mathf.Abs(local.y) <= half.y + 0.05f &&
                Mathf.Abs(local.z) <= half.z + 0.05f)
            {
                return rw;
            }
        }

        return null;
    }
    
    // Insère des coupes intermédiaires régulières pour qu'aucun segment ne dépasse maxSize.
    private List<float> SubdivideCuts(List<float> sortedCuts, float maxSize)
    {
        if (maxSize <= 0.1f || sortedCuts.Count < 2) return sortedCuts;

        List<float> result = new List<float> { sortedCuts[0] };

        for (int i = 0; i < sortedCuts.Count - 1; i++)
        {
            float a = sortedCuts[i];
            float b = sortedCuts[i + 1];
            float span = b - a;

            if (span > maxSize * 1.15f) // Petite marge pour éviter de couper un mur de 2.05m en deux morceaux de 1.02m
            {
                int steps = Mathf.CeilToInt(span / maxSize);
                for (int s = 1; s < steps; s++)
                {
                    result.Add(Mathf.Lerp(a, b, (float)s / steps));
                }
            }

            result.Add(b);
        }

        return result;
    }
    
    [ContextMenu("Afficher / Cacher les murs droits")]
    public void ToggleRightWalls()
    {
        hideRightWalls = !hideRightWalls;
        ApplyRightWallsVisibility();
    }

    public void ApplyRightWallsVisibility()
    {
        Transform mergedRoot = transform.Find("Merged_Structure");
        if (mergedRoot == null) return;

        // On parcourt tous les segments générés (murs extérieurs et cloisons partagées)
        foreach (Transform child in mergedRoot)
        {
            // Ignore les sols, plafonds et toits
            if (child.name.Contains("Floor") || child.name.Contains("Roof"))
                continue;

            // Détecte les murs situés sur le côté droit du sous-marin (axe X local > 0)
            // et orientés selon l'axe X (épaisseur fine sur X)
            BoxCollider col = child.GetComponent<BoxCollider>();
            if (col == null) continue;

            bool isXWall = col.size.x <= col.size.y && col.size.x <= col.size.z;
            bool isOnRightSide = child.localPosition.x > 0.01f;

            if (isXWall && isOnRightSide)
            {
                Transform visual = child.Find("Visual");
                if (visual != null && visual.TryGetComponent<MeshRenderer>(out var mr))
                {
                    mr.enabled = !hideRightWalls;
                }
            }
        }
    }
    
    [ContextMenu("Afficher / Cacher les gizmos des particules")]
    public void ToggleParticleGizmos()
    {
        hideParticleGizmos = !hideParticleGizmos;
        ApplyParticleGizmosVisibility();
    }

    public void ApplyParticleGizmosVisibility()
    {
        Transform mergedRoot = transform.Find("Merged_Structure");
        if (mergedRoot == null) return;

        var particles = mergedRoot.GetComponentsInChildren<ParticleSystem>(true);
        foreach (var ps in particles)
        {
            ps.gameObject.SetActive(!hideParticleGizmos);
        }
    }
    
    private void OnValidate()
    {
        ApplyRightWallsVisibility();
        if (!Application.isPlaying)
            ApplyParticleGizmosVisibility();    
    }
}