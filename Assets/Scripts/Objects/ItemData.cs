using UnityEngine;

[CreateAssetMenu(fileName = "NouvelObjet", menuName = "Inventaire/Objet")]
public class ItemData : ScriptableObject
{
    public string itemName;
    public Sprite icon;
    public int maxStack = 64;
    [TextArea] public string description;

    [Header("Affichage en main")]
    public GameObject handPrefab; // Modèle 3D à afficher dans la main
    public Vector3 handPositionOffset;
    public Vector3 handRotationOffset;

    [Header("Utilisation")]
    public bool consumeOnUse = false;
    
    [Header("Visée")]
    public bool aimAtCenterScreen = false;

    // Retourne true si l'objet a bien été utilisé
    public virtual bool Use(PlayerMovement player)
    {
        return true;
    }
}