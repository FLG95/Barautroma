using UnityEngine;

public class HullBreach : MonoBehaviour
{
    public SubmarineWaterGrid waterGrid;
    
    [Header("Paramètres de la fuite")]
    public float leakRate = 4f; // Volume d'eau qui entre par seconde (m³/s)
    public float repairHealth = 100f;

    [Header("Effets")]
    public ParticleSystem waterJetEffect;

    private SubmarineRoom targetRoom;
    private bool isClosed = false;
    
    
    public void Initialize(SubmarineRoom room)
    {
        targetRoom = room;

        if (targetRoom != null && !targetRoom.activeBreaches.Contains(this))
        {
            targetRoom.activeBreaches.Add(this);
        }

        if (waterJetEffect != null) waterJetEffect.Play();
    }
    private void Start()
    {
        if (waterGrid == null)
        {
            var manager = GetComponentInParent<SubmarineBuilderManager>();
            if (manager != null)
                waterGrid = manager.GetComponentInChildren<SubmarineWaterGrid>();
        }
    }

    // Appelé par l'outil de soudure du joueur (ex: Raycast quand il maintient clic gauche)
    public void Repair(float repairSpeed)
    {
        if (isClosed) return;

        repairHealth -= repairSpeed * Time.deltaTime;

        if (repairHealth <= 0f)
        {
            CloseBreach();
        }
    }

    private void CloseBreach()
    {
        isClosed = true;

        if (targetRoom != null)
        {
            targetRoom.activeBreaches.Remove(this);
        }

        // Tu peux remplacer par une plaque de métal soudée à la place de Destroy
        Destroy(gameObject);
    }

    // Sécurité : si la brèche est détruite autrement, on la retire de la salle
    private void OnDestroy()
    {
        if (targetRoom != null)
        {
            targetRoom.activeBreaches.Remove(this);
        }
    }
}