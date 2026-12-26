using UnityEngine;

[CreateAssetMenu(fileName = "NouvelObjet", menuName = "Inventaire/Objet")]
public class ItemData : ScriptableObject
{
    public string itemName;
    public Sprite icon;
    public int maxStack = 64;
    [TextArea] public string description;
}