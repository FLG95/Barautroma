using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[ExecuteInEditMode]
public class SubmarineBuilderManager : MonoBehaviour
{
    [Header("Paramètres")] public float wallThickness = 0.25f;
    public float planeTolerance = 0.05f;
    public float minSegmentSize = 0.05f;
    public float maxHullSegmentSize = 2.0f; // Taille cible des dalles de coque (0 = désactivé)

    [Header("Matériaux (optionnel, repris sinon depuis les salles)")]
    public Material sharedWallMaterial;

    public Material sharedFloorMaterial;
    public Material breachFogMaterial;

    [Header("Simulation d'eau (Auto-génération par étage)")]
    public Material waterMaterial;
    
    [Header("Debug / Éditeur")] public bool hideRightWalls = false;
    public float waterCellSize = 0.5f;
    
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
    }

    [ContextMenu("Générer toutes les salles + Découper murs et sols communs")]
    public void BuildAllAndMerge()
    {
        SubmarineRoomBuilder[] rooms = GetComponentsInChildren<SubmarineRoomBuilder>();
        
        // 1. Générer le trigger de chaque salle
        foreach (var room in rooms)
        {
            room.BuildRoom();
            Transform hullRoot = room.transform.Find("Hull_Colliders");
            Transform visualRoot = room.transform.Find("Room_Visuals");
            if (hullRoot != null) ClearChildren(hullRoot);
            if (visualRoot != null) ClearChildren(visualRoot);
        }
        
        WaterDoor[] doors = GetComponentsInChildren<WaterDoor>();
        Debug.Log($"[SubmarineBuilder] Portes trouvées : {doors.Length}");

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

            AddFace(allFaces, room, 0, min.x, new Vector2(min.y, min.z), new Vector2(max.y, max.z),
                false, false, room.wallMaterial);
            AddFace(allFaces, room, 0, max.x, new Vector2(min.y, min.z), new Vector2(max.y, max.z),
                false, false, room.wallMaterial);
            AddFace(allFaces, room, 1, min.y, new Vector2(min.x, min.z), new Vector2(max.x, max.z), true,
                false, room.floorMaterial);
            AddFace(allFaces, room, 1, max.y, new Vector2(min.x, min.z), new Vector2(max.x, max.z), true,
                true, room.ceilingMaterial);
            AddFace(allFaces, room, 2, min.z, new Vector2(min.x, min.y), new Vector2(max.x, max.y),
                false, false, room.wallMaterial);
            AddFace(allFaces, room, 2, max.z, new Vector2(min.x, min.y), new Vector2(max.x, max.y),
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
        Debug.Log($"[SubmarineBuilder] Segments partagés: {sharedCount}, extérieurs: {exteriorCount}, portes découpées: {doorCutCount}");

        // 5. Générer 1 WaterGrid par salle + lier le système volumétrique
        SetupVolumetricWater(rooms, doors);
    }

    private bool IsDoorOnPlane(WaterDoor door, int thinAxis, float planePos, out float dU, out float dV,
        out float halfU, out float halfV)
    {
        dU = dV = halfU = halfV = 0f;
        if (door == null) return false;

        // Recalcule IsSas et la taille depuis le Visual AVANT de tester IsSas
        Vector2 halfOpen = door.GetOpeningSize() * 0.5f;

        // Un sas (porte horizontale) ne découpe que les sols/plafonds (thinAxis == 1)
        // Une porte verticale ne découpe que les murs (thinAxis != 1)
        if (door.IsSas != (thinAxis == 1)) return false;

        Vector3 doorLocal = transform.InverseTransformPoint(door.transform.position);
        float doorPlanePos = thinAxis == 0 ? doorLocal.x : (thinAxis == 1 ? doorLocal.y : doorLocal.z);

        if (Mathf.Abs(doorPlanePos - planePos) > planeTolerance + wallThickness)
            return false;

        if (thinAxis == 0) // Mur gauche/droite (X)
        {
            dU = doorLocal.y;
            dV = doorLocal.z;
            halfU = halfOpen.y;
            halfV = halfOpen.x;
        }
        else if (thinAxis == 1) // Sol/Plafond (Y) -> Sas horizontal
        {
            dU = doorLocal.x;
            dV = doorLocal.z;
            halfU = halfOpen.x;
            halfV = halfOpen.y;
        }
        else // Mur avant/arrière (Z)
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
        hull.fogMaterial = breachFogMaterial;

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

            hull.internalGap = gap;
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

    private void AddFace(List<RoomFace> list, SubmarineRoomBuilder room,
        int thinAxis, float planePos, Vector2 minUV, Vector2 maxUV, bool isFloorOrCeiling, bool isRoof, Material mat)
    {

        list.Add(new RoomFace
        {
            room = room,
            thinAxis = thinAxis,
            planePos = planePos,
            minUV = minUV,
            maxUV = maxUV,
            isFloorOrCeiling = isFloorOrCeiling,
            isRoof = isRoof,
            material = mat,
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

        // Sécurité : détruit toute porte ou sas restant dans la hiérarchie du sous-marin
        foreach (var door in GetComponentsInChildren<WaterDoor>(true))
        {
            if (door != null)
                DestroyImmediate(door.gameObject);
        }

        Transform mergedRoot = transform.Find("Merged_Structure");
        if (mergedRoot != null)
        {
            DestroyImmediate(mergedRoot.gameObject);
        }
    }

    public SubmarineWaterGrid GetWaterGridAtWorldPos(Vector3 worldPos)
    {
        var waterRooms = GetComponentsInChildren<SubmarineRoomWater>();
        foreach (var rw in waterRooms)
        {
            Vector3 local = rw.transform.InverseTransformPoint(worldPos);
            Vector3 half = rw.roomSize * 0.5f;
            if (Mathf.Abs(local.x) <= half.x + 0.05f &&
                Mathf.Abs(local.y) <= half.y + 0.05f &&
                Mathf.Abs(local.z) <= half.z + 0.05f)
            {
                return rw.visualGrid;
            }
        }

        return null;
    }

    private void SetupVolumetricWater(SubmarineRoomBuilder[] rooms, WaterDoor[] doors)
    {
        List<SubmarineRoomWater> waterRooms = new List<SubmarineRoomWater>();

        foreach (var rb in rooms)
        {
            // 1. Recréer la grille locale de CETTE salle
            Transform oldGrid = rb.transform.Find("WaterGrid");
            if (oldGrid != null) DestroyImmediate(oldGrid.gameObject);

            GameObject gridGO = new GameObject("WaterGrid");
            gridGO.transform.SetParent(rb.transform, false);
            gridGO.transform.localPosition = Vector3.zero;
            gridGO.transform.localRotation = Quaternion.identity;
            
            var mr = gridGO.AddComponent<MeshRenderer>();
            if (waterMaterial != null) mr.sharedMaterial = waterMaterial;
            gridGO.AddComponent<MeshFilter>();

            var grid = gridGO.AddComponent<SubmarineWaterGrid>();
            float offset = wallThickness * 0.5f + 0.01f; // 0.1 au dessus du sol 0.1 en dessous du toit
            grid.InitializeForRoom(rb.roomSize, waterCellSize, offset, offset);
            
            // 2. Relier SubmarineRoomWater à la grille de sa salle
            var rw = rb.GetComponent<SubmarineRoomWater>();
            if (rw == null) rw = rb.gameObject.AddComponent<SubmarineRoomWater>();
            rw.roomSize = rb.roomSize;

            Transform oldSurf = rb.transform.Find("WaterSurface");
            if (oldSurf != null) DestroyImmediate(oldSurf.gameObject);

            rw.visualGrid = grid;
            waterRooms.Add(rw);

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(rw);
            UnityEditor.EditorUtility.SetDirty(grid);
#endif
        }

        // 3. Lier les portes (verticales et horizontales)
        foreach (var door in doors)
        {
            var gap = door.GetComponent<WaterGap>();
            if (gap == null) gap = door.gameObject.AddComponent<WaterGap>();

            if (door.IsSas)
            {
                gap.gapType = WaterGap.GapType.VerticalHatch;
                gap.roomA = FindRoomWaterAt(door.transform.position + Vector3.up * 0.5f, waterRooms);
                gap.roomB = FindRoomWaterAt(door.transform.position + Vector3.down * 0.5f, waterRooms);
            }
            else
            {
                gap.gapType = WaterGap.GapType.HorizontalDoor;
                Vector3 offset = door.transform.forward * (wallThickness + 0.5f);
                gap.roomA = FindRoomWaterAt(door.transform.position + offset, waterRooms);
                gap.roomB = FindRoomWaterAt(door.transform.position - offset, waterRooms);
            }

            gap.visualGridA = gap.roomA != null ? gap.roomA.visualGrid : null;
            gap.visualGridB = gap.roomB != null ? gap.roomB.visualGrid : null;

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
                : (h.GetComponent<BoxCollider>().size.x < h.GetComponent<BoxCollider>().size.z
                    ? Vector3.right
                    : Vector3.forward);

            Vector3 worldOffset = h.transform.parent.TransformDirection(localNormal) * (wallThickness + 0.5f);
            gap.roomA = FindRoomWaterAt(h.transform.position + worldOffset, waterRooms);
            gap.roomB = FindRoomWaterAt(h.transform.position - worldOffset, waterRooms);

            gap.visualGridA = gap.roomA != null ? gap.roomA.visualGrid : null;
            gap.visualGridB = gap.roomB != null ? gap.roomB.visualGrid : null;

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(gap);
#endif
        }

        Debug.Log($"[SubmarineBuilder] Eau par salle configurée : {waterRooms.Count} grilles, {doors.Length} portes.");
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
        if (sortedCuts.Count < 2) return sortedCuts;

        float step = Mathf.Max(0.05f, waterCellSize);
        List<float> result = new List<float> { sortedCuts[0] };

        for (int i = 0; i < sortedCuts.Count - 1; i++)
        {
            float a = sortedCuts[i];
            float b = sortedCuts[i + 1];
            float span = b - a;

            // Découpe le segment [a, b] en morceaux égaux proches de waterCellSize
            int count = Mathf.Max(1, Mathf.RoundToInt(span / step));
            for (int k = 1; k < count; k++)
            {
                result.Add(Mathf.Lerp(a, b, (float)k / count));
            }

            if (b > result[result.Count - 1] + 0.001f)
                result.Add(b);
        }

        return result;
    }
    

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

    private void OnValidate()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this == null) return;

            ApplyRightWallsVisibility();

            foreach (var room in GetComponentsInChildren<SubmarineRoomBuilder>())
            {
                room.AlignDoorsToGrid(false);
            }
        };
#endif
    }
}