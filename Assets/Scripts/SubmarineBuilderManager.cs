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

    [Header("Matériaux (optionnel, repris sinon depuis les salles)")]
    public Material sharedWallMaterial;
    public Material sharedFloorMaterial;

    private struct RoomFace
    {
        public SubmarineRoomBuilder room;
        public SubmarineRoomBuilder.WallType type;
        public int thinAxis;       // 0 = X (Left/Right), 1 = Y (Floor/Ceiling), 2 = Z (Front/Back)
        public float planePos;     // Position sur l'axe fin (en local du manager)
        public Vector2 minUV;      // Bornes sur les 2 autres axes
        public Vector2 maxUV;
        public bool isFloorOrCeiling;
        public bool isRoof;
        public Material material;
        public GameObject breachPrefab;
        public SubmarineRoom roomScript;
    }

    [ContextMenu("Générer toutes les salles + Découper murs et sols communs")]
    public void BuildAllAndMerge()
    {
        SubmarineRoomBuilder[] rooms = GetComponentsInChildren<SubmarineRoomBuilder>();
        WaterDoor[] doors = GetComponentsInChildren<WaterDoor>();

        // 1. Générer l'intérieur de chaque salle (Trigger, volume, eau)
        foreach (var room in rooms)
        {
            room.BuildRoom();
            // On vide les murs/visuels individuels : le manager va générer la géométrie fusionnée proprement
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

            AddFace(allFaces, room, room.leftWall,  0, min.x, new Vector2(min.y, min.z), new Vector2(max.y, max.z), false, false, room.wallMaterial);
            AddFace(allFaces, room, room.rightWall, 0, max.x, new Vector2(min.y, min.z), new Vector2(max.y, max.z), false, false, room.wallMaterial);
            AddFace(allFaces, room, room.floor,     1, min.y, new Vector2(min.x, min.z), new Vector2(max.x, max.z), true,  false, room.floorMaterial);
            AddFace(allFaces, room, room.ceiling,   1, max.y, new Vector2(min.x, min.z), new Vector2(max.x, max.z), true,  true,  room.ceilingMaterial);
            AddFace(allFaces, room, room.backWall,  2, min.z, new Vector2(min.x, min.y), new Vector2(max.x, max.y), false, false, room.wallMaterial);
            AddFace(allFaces, room, room.frontWall, 2, max.z, new Vector2(min.x, min.y), new Vector2(max.x, max.y), false, false, room.wallMaterial);
        }

        // 3. Regrouper les faces qui sont sur le même plan (même axe fin et même coordonnée)
        List<List<RoomFace>> planes = GroupByPlane(allFaces);

        int sharedCount = 0;
        int exteriorCount = 0;
        int doorCutCount = 0;

        // 4. Pour chaque plan, découper en une grille exacte (sans aucun trou ni chevauchement)
        foreach (var planeFaces in planes)
        {
            int thinAxis = planeFaces[0].thinAxis;
            float planePos = planeFaces.Average(f => f.planePos);

            List<float> uCuts = new List<float>();
            List<float> vCuts = new List<float>();

            // Lignes de découpe des faces de salles
            foreach (var f in planeFaces)
            {
                uCuts.Add(f.minUV.x);
                uCuts.Add(f.maxUV.x);
                vCuts.Add(f.minUV.y);
                vCuts.Add(f.maxUV.y);
            }

            // Lignes de découpe des portes (WaterDoor) situées sur ce plan
            foreach (var door in doors)
            {
                if (IsDoorOnPlane(door, thinAxis, planePos, out float dU, out float dV, out float halfU, out float halfV))
                {
                    uCuts.Add(dU - halfU);
                    uCuts.Add(dU + halfU);
                    vCuts.Add(dV - halfV);
                    vCuts.Add(dV + halfV);
                }
            }

            uCuts = DeduplicateSorted(uCuts, minSegmentSize);
            vCuts = DeduplicateSorted(vCuts, minSegmentSize);

            for (int iu = 0; iu < uCuts.Count - 1; iu++)
            {
                for (int iv = 0; iv < vCuts.Count - 1; iv++)
                {
                    float u0 = uCuts[iu], u1 = uCuts[iu + 1];
                    float v0 = vCuts[iv], v1 = vCuts[iv + 1];
                    Vector2 cellCenter = new Vector2((u0 + u1) * 0.5f, (v0 + v1) * 0.5f);

                    // Trouver quelles faces couvrent cette cellule
                    List<RoomFace> covering = planeFaces.Where(f =>
                        cellCenter.x >= f.minUV.x - 0.001f && cellCenter.x <= f.maxUV.x + 0.001f &&
                        cellCenter.y >= f.minUV.y - 0.001f && cellCenter.y <= f.maxUV.y + 0.001f
                    ).ToList();

                    if (covering.Count == 0) continue;

                    // Si cette cellule tombe dans l'ouverture d'une WaterDoor : on ne génère ni mur ni collider
                    bool isDoorOpening = false;
                    foreach (var door in doors)
                    {
                        if (IsDoorOnPlane(door, thinAxis, planePos, out float dU, out float dV, out float halfU, out float halfV))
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

                    // Calcul de la position et de la taille 3D en local du manager
                    Vector3 pos = Vector3.zero;
                    Vector3 size = Vector3.zero;
                    SetAxisValues(ref pos, thinAxis, planePos, (u0 + u1) * 0.5f, (v0 + v1) * 0.5f);
                    SetAxisValues(ref size, thinAxis, wallThickness, u1 - u0, v1 - v0);

                    // Détection fiable intérieur vs extérieur
                    Vector3 offset = Vector3.zero;
                    if (thinAxis == 0) offset.x = wallThickness * 0.6f;
                    else if (thinAxis == 1) offset.y = wallThickness * 0.6f;
                    else offset.z = wallThickness * 0.6f;

                    bool sideAInside = IsInsideAnyOtherRoom(pos + offset, refFace.room, rooms);
                    bool sideBInside = IsInsideAnyOtherRoom(pos - offset, refFace.room, rooms);

                    bool isShared = (sideAInside && sideBInside) || covering.Select(c => c.room).Distinct().Count() >= 2;

                    CreateSegment(mergedRoot, pos, size, isShared, refFace);

                    if (isShared) sharedCount++;
                    else exteriorCount++;
                }
            }
        }

        Debug.Log($"[SubmarineBuilder] {rooms.Length} salles | {sharedCount} segments communs | {exteriorCount} segments extérieurs | {doorCutCount} ouvertures de porte découpées.");
    }

    private bool IsDoorOnPlane(WaterDoor door, int thinAxis, float planePos, out float dU, out float dV, out float halfU, out float halfV)
    {
        dU = dV = halfU = halfV = 0f;
        if (door == null || thinAxis == 1) return false; // On ignore les plafonds/sols (écoutilles verticales)

        Vector3 doorLocal = transform.InverseTransformPoint(door.transform.position);
        float doorPlanePos = thinAxis == 0 ? doorLocal.x : doorLocal.z;

        if (Mathf.Abs(doorPlanePos - planePos) > planeTolerance + wallThickness)
            return false;

        Vector2 halfOpen = door.openingSize * 0.5f;

        if (thinAxis == 0)
        {
            // Mur X : u = Y (hauteur), v = Z (largeur)
            dU = doorLocal.y;
            dV = doorLocal.z;
            halfU = halfOpen.y;
            halfV = halfOpen.x;
        }
        else
        {
            // Mur Z : u = X (largeur), v = Y (hauteur)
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

        // SubmarineHull sur tout ce qui donne sur l'extérieur (sol, mur, toit),
        // mais PAS sur les murs et sols intérieurs partagés (SharedWall / SharedFloor)
        if (!isShared)
        {
            SubmarineHull hull = go.AddComponent<SubmarineHull>();
            hull.room = refFace.roomScript;
            hull.breachPrefab = refFace.breachPrefab;
        }

        // Cube visuel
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
                ? (refFace.isFloorOrCeiling ? (sharedFloorMaterial ?? refFace.material) : (sharedWallMaterial ?? refFace.material))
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
            breachPrefab = room.breachPrefab,
            roomScript = room.roomScript != null ? room.roomScript : room.GetComponent<SubmarineRoom>()
        });
    }

    private bool IsInsideAnyOtherRoom(Vector3 localPoint, SubmarineRoomBuilder ignoreRoom, SubmarineRoomBuilder[] allRooms)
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
        if (thinAxis == 0)      { v.x = thinVal; v.y = uVal;    v.z = vVal; }
        else if (thinAxis == 1) { v.y = thinVal; v.x = uVal;    v.z = vVal; }
        else                    { v.z = thinVal; v.x = uVal;    v.y = vVal; }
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
    }
}