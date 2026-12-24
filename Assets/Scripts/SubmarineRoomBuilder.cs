using System;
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

    [Header("Brèches")]
    public GameObject breachPrefab;

    [Header("Debug / Éditeur")]
    public bool showGizmos = true;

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
    }

    [ContextMenu("Supprimer la génération")]
    public void ClearRoom()
    {
        DestroyChildIfExists("WaterPlane");
        DestroyChildIfExists("FullLocalY");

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