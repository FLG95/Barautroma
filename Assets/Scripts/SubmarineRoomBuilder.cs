using UnityEngine;

[ExecuteInEditMode]
public class SubmarineRoomBuilder : MonoBehaviour
{
    [Header("Dimensions intérieures de la salle")]
    public Vector3 roomSize = new Vector3(4f, 3f, 6f);

    [Header("Type de chaque face")]
    public WallType leftWall = WallType.ExteriorHull;
    public WallType rightWall = WallType.ExteriorHull;
    public WallType frontWall = WallType.ExteriorHull;
    public WallType backWall = WallType.ExteriorHull;
    public WallType floor = WallType.ExteriorHull;
    public WallType ceiling = WallType.ExteriorHull;

    public enum WallType
    {
        None,
        ExteriorHull, // Donne sur l'océan -> peut avoir une brèche
        InteriorWall  // Cloison interne entre deux salles -> pas de brèche
    }

    [Header("Visuels (Cubes)")]
    public bool generateVisuals = true;
    public Material wallMaterial;
    public Material floorMaterial;
    public Material ceilingMaterial;

    [Header("Eau")]
    public Material waterMaterial;
    public float waterHeightMargin = 0.02f;

    [Header("Références simulation")]
    public SubmarineRoom roomScript;
    public GameObject breachPrefab;

    [Header("Debug / Éditeur")]
    public bool showGizmos = true;

    [ContextMenu("Générer / Mettre à jour l'intérieur de la salle")]
    public void BuildRoom()
    {
        // 1. Trigger intérieur de la salle
        BoxCollider roomTrigger = GetComponent<BoxCollider>();
        if (roomTrigger == null) roomTrigger = gameObject.AddComponent<BoxCollider>();
        roomTrigger.isTrigger = true;
        roomTrigger.center = Vector3.zero;
        roomTrigger.size = roomSize;

        // 2. Calcul automatique du volume pour la simulation d'eau
        if (roomScript == null) roomScript = GetComponent<SubmarineRoom>();
        if (roomScript != null)
        {
            roomScript.volume = roomSize.x * roomSize.y * roomSize.z;
        }

        // 3. WaterPlane (sol) et FullLocalY (plafond)
        Transform waterPlane = GetOrCreateChild("WaterPlane");
        waterPlane.localPosition = new Vector3(0f, -roomSize.y * 0.5f + waterHeightMargin, 0f);
        waterPlane.localRotation = Quaternion.identity;
        waterPlane.localScale = new Vector3(roomSize.x / 10f, 1f, roomSize.z / 10f);

        if (!waterPlane.TryGetComponent<MeshFilter>(out var mf))
        {
            mf = waterPlane.gameObject.AddComponent<MeshFilter>();
            GameObject tempPlane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            mf.sharedMesh = tempPlane.GetComponent<MeshFilter>().sharedMesh;
            DestroyImmediate(tempPlane);
        }

        if (!waterPlane.TryGetComponent<MeshRenderer>(out var mr))
        {
            mr = waterPlane.gameObject.AddComponent<MeshRenderer>();
        }
        if (waterMaterial != null)
        {
            mr.sharedMaterial = waterMaterial;
        }

        if (waterPlane.TryGetComponent<Collider>(out var waterCol))
        {
            DestroyImmediate(waterCol);
        }

        Transform fullY = GetOrCreateChild("FullLocalY");
        fullY.localPosition = new Vector3(0f, roomSize.y * 0.5f - waterHeightMargin, 0f);

        if (roomScript != null)
        {
            roomScript.SetWaterReferences(waterPlane, fullY);
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(roomScript);
#endif
        }
    }

    [ContextMenu("Supprimer la génération")]
    public void ClearRoom()
    {
        DestroyChildIfExists("WaterPlane");
        DestroyChildIfExists("FullLocalY");

        if (roomScript == null) roomScript = GetComponent<SubmarineRoom>();
        if (roomScript != null)
        {
            roomScript.SetWaterReferences(null, null);
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(roomScript);
#endif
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

    private Transform GetOrCreateChild(string childName)
    {
        Transform t = transform.Find(childName);
        if (t == null)
        {
            GameObject go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            t = go.transform;
        }
        return t;
    }

    private void OnDrawGizmos()
    {
        if (!showGizmos) return;

        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0f, 0.7f, 1f, 0.25f);
        Gizmos.DrawCube(Vector3.zero, roomSize);
        Gizmos.color = new Color(0f, 0.7f, 1f, 1f);
        Gizmos.DrawWireCube(Vector3.zero, roomSize);
    }
}