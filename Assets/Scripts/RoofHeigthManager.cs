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

        if (waterMaterial != null)
            waterMaterial.SetTexture("_RoofHeightMap", roofHeightRT);

        UpdateMatrices();
    }
    
    void UpdateMatrices()
    {
        if (cam == null || waterMaterial == null || submarineRoot == null) return;
        Matrix4x4 vp = GL.GetGPUProjectionMatrix(cam.projectionMatrix, true) * cam.worldToCameraMatrix;
        waterMaterial.SetMatrix("_RoofCamVP", vp);
        waterMaterial.SetMatrix("_SubWorldToLocal", submarineRoot.worldToLocalMatrix);
    }
}