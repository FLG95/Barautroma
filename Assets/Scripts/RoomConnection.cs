using UnityEngine;

public class RoomConnection : MonoBehaviour
{
    public SubmarineRoom roomA;
    public SubmarineRoom roomB;

    [Header("État de la porte")]
    public bool isOpen = false;
    public float doorFlowRate = 10f; // Vitesse de passage de l'eau par le sas

    [Header("Effet visuel (optionnel)")]
    public ParticleSystem cascadeAtoB; // Particules qui coulent de A vers B
    public ParticleSystem cascadeBtoA; // Particules qui coulent de B vers A

    void Update()
    {
        if (!isOpen || roomA == null || roomB == null)
        {
            StopCascades();
            return;
        }

        // On compare le niveau (hauteur relative) des deux salles
        float levelDiff = roomA.floodLevel - roomB.floodLevel;

        if (Mathf.Abs(levelDiff) > 0.005f)
        {
            // Quantité d'eau à transférer cette frame
            float transfer = levelDiff * doorFlowRate * Time.deltaTime;

            // On applique le transfert sans jamais vider en dessous de 0 ni déborder
            roomA.currentWater -= transfer;
            roomB.currentWater += transfer;

            // Gestion visuelle de la cascade qui coule dans le sas
            UpdateCascades(levelDiff);
        }
        else
        {
            StopCascades();
        }
    }

    private void UpdateCascades(float diff)
    {
        if (diff > 0.05f)
        {
            if (cascadeAtoB && !cascadeAtoB.isPlaying) cascadeAtoB.Play();
            if (cascadeBtoA && cascadeBtoA.isPlaying) cascadeBtoA.Stop();
        }
        else if (diff < -0.05f)
        {
            if (cascadeBtoA && !cascadeBtoA.isPlaying) cascadeBtoA.Play();
            if (cascadeAtoB && cascadeAtoB.isPlaying) cascadeAtoB.Stop();
        }
        else
        {
            StopCascades();
        }
    }

    private void StopCascades()
    {
        if (cascadeAtoB && cascadeAtoB.isPlaying) cascadeAtoB.Stop();
        if (cascadeBtoA && cascadeBtoA.isPlaying) cascadeBtoA.Stop();
    }
}