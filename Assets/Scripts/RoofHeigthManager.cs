using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Camera))]
public class RoofHeightManager : MonoBehaviour
{
    public Transform submarineRoot;
    public RenderTexture roofHeightRT;
    public Material waterMaterial;
    public Material captureMaterial; // Le matériau Custom/RoofHeightCapture

    [Tooltip("Tous les MeshRenderer qui composent le toit du sous-marin")]
    public MeshRenderer[] roofRenderers;

    private Camera cam;

    void Start()
    {
        cam = GetComponent<Camera>();
        cam.targetTexture = roofHeightRT;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(-9999f, 0, 0, 1);
        cam.enabled = false;

        CaptureRoofOnce();
    }

    void LateUpdate()
    {
        UpdateMatrices();
    }

    public void CaptureRoofOnce()
    {
        AutoFillRoofRenderers();
        if (cam == null || roofHeightRT == null || captureMaterial == null || submarineRoot == null)
        {
            Debug.LogError("Il manque une référence dans RoofHeightManager !");
            return;
        }

        int roofLayer = LayerMask.NameToLayer("SubmarineRoof");
        if (roofLayer == -1)
        {
            Debug.LogError("La layer 'SubmarineRoof' n'existe pas ! Vérifie son orthographe dans Tags & Layers.");
            return;
        }        int[] originalLayers = new int[roofRenderers.Length];
        Material[][] originalMaterials = new Material[roofRenderers.Length][];

        // 1. On sauvegarde les layers et matériaux d'origine, puis on applique SubmarineRoof + captureMaterial
        for (int i = 0; i < roofRenderers.Length; i++)
        {
            if (roofRenderers[i] == null) continue;

            originalLayers[i] = roofRenderers[i].gameObject.layer;
            roofRenderers[i].gameObject.layer = roofLayer;

            originalMaterials[i] = roofRenderers[i].sharedMaterials;
            Material[] temp = new Material[originalMaterials[i].Length];
            for (int j = 0; j < temp.Length; j++) temp[j] = captureMaterial;
            roofRenderers[i].sharedMaterials = temp;
        }

        // 2. Rendu de la hauteur locale
        Shader.SetGlobalMatrix("_SubWorldToLocal", submarineRoot.worldToLocalMatrix);
        cam.Render();

        // 3. On remet immédiatement les layers (Submarine) et matériaux d'origine
        for (int i = 0; i < roofRenderers.Length; i++)
        {
            if (roofRenderers[i] == null) continue;
            roofRenderers[i].gameObject.layer = originalLayers[i];
            roofRenderers[i].sharedMaterials = originalMaterials[i];
        }

        // On lie la texture APRÈS le rendu
        Shader.SetGlobalTexture("_RoofHeightMap", roofHeightRT);
        if (waterMaterial != null)
            waterMaterial.SetTexture("_RoofHeightMap", roofHeightRT);

        UpdateMatrices();
    }
    
    void UpdateMatrices()
    {
        if (cam == null || submarineRoot == null) return;
        Matrix4x4 vp = GL.GetGPUProjectionMatrix(cam.projectionMatrix, false) * cam.worldToCameraMatrix;
        Shader.SetGlobalMatrix("_RoofCamVP", vp);
        Shader.SetGlobalMatrix("_SubWorldToLocal", submarineRoot.worldToLocalMatrix);
    }
    
    [ContextMenu("Auto-remplir Roof Renderers depuis Merged_Structure")]
    public void AutoFillRoofRenderers()
    {
        List<MeshRenderer> found = new List<MeshRenderer>();

        // 1. Segments de toit dans Merged_Structure
        Transform mergedRoot = submarineRoot.Find("Compartments/Merged_Structure");
        if (mergedRoot == null)
        {
            Debug.LogWarning("Merged_Structure introuvable !");
        }
        else
        {
            foreach (Transform seg in mergedRoot)
            {
                if (seg.name.StartsWith("Hull_Roof"))
                {
                    MeshRenderer mr = seg.GetComponentInChildren<MeshRenderer>();
                    if (mr != null && !found.Contains(mr))
                        found.Add(mr);
                }
            }
        }

        // 2. Tous les sas horizontaux (WaterDoor avec IsSas == true)
        WaterDoor[] doors = submarineRoot.GetComponentsInChildren<WaterDoor>(true);
        foreach (WaterDoor door in doors)
        {
            if (door != null && door.IsSas)
            {
                MeshRenderer mr = door.GetComponentInChildren<MeshRenderer>();
                if (mr != null && !found.Contains(mr))
                    found.Add(mr);
            }
        }

        roofRenderers = found.ToArray();
        Debug.Log($"[RoofHeightManager] {roofRenderers.Length} renderers trouvés automatiquement (toit + sas).");
    }
}