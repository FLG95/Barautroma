using UnityEngine;
using UnityEngine.Events;

public class HealthAndOxygen : MonoBehaviour, IDamageable
{
    [Header("Configuration Santé")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float currentHealth;
    [SerializeField] private bool destroyOnDeath = true;

    [Header("Configuration Oxygène")]
    [SerializeField] private bool usesOxygen = true;
    [SerializeField] private float maxOxygen = 100f;
    [SerializeField] private float currentOxygen;
    [SerializeField] private float oxygenDrainRate = 10f;    // Perte par seconde sous l'eau/espace
    [SerializeField] private float oxygenRegenRate = 15f;   // Gain par seconde à l'air libre
    [SerializeField] private float suffocationDamage = 10f; // Dégâts par seconde quand O2 = 0

    [Header("Événements (pour UI, Sons, Animations)")]
    public UnityEvent<float, float> OnHealthChanged; // (actuel, max)
    public UnityEvent<float, float> OnOxygenChanged; // (actuel, max)
    public UnityEvent OnDeath;

    private bool isDepletingOxygen = false;
    private bool isDead = false;

    // Propriétés publiques en lecture seule
    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;
    public float CurrentOxygen => currentOxygen;
    public float MaxOxygen => maxOxygen;
    public bool IsDead => isDead;

    private void Awake()
    {
        currentHealth = maxHealth;
        currentOxygen = maxOxygen;
    }

    private void Start()
    {
        // Initialise l'UI au lancement
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
        if (usesOxygen) OnOxygenChanged?.Invoke(currentOxygen, maxOxygen);
    }

    private void Update()
    {
        if (isDead || !usesOxygen) return;
        HandleOxygen();
    }

    private void HandleOxygen()
    {
        if (isDepletingOxygen)
        {
            if (currentOxygen > 0)
            {
                currentOxygen = Mathf.Max(0, currentOxygen - oxygenDrainRate * Time.deltaTime);
                OnOxygenChanged?.Invoke(currentOxygen, maxOxygen);
            }
            else
            {
                // Asphyxie : inflige des dégâts continus
                TakeDamage(suffocationDamage * Time.deltaTime);
            }
        }
        else if (currentOxygen < maxOxygen)
        {
            currentOxygen = Mathf.Min(maxOxygen, currentOxygen + oxygenRegenRate * Time.deltaTime);
            OnOxygenChanged?.Invoke(currentOxygen, maxOxygen);
        }
    }

    // --- Méthodes Publiques ---

    public void TakeDamage(float amount, Vector3 hitPoint = default)
    {
        if (isDead || amount <= 0) return;

        currentHealth = Mathf.Clamp(currentHealth - amount, 0, maxHealth);
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        if (currentHealth <= 0)
        {
            Die();
        }
    }

    public void Heal(float amount)
    {
        if (isDead || amount <= 0) return;

        currentHealth = Mathf.Clamp(currentHealth + amount, 0, maxHealth);
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    public void RefillOxygen(float amount)
    {
        if (isDead || !usesOxygen || amount <= 0) return;

        currentOxygen = Mathf.Clamp(currentOxygen + amount, 0, maxOxygen);
        OnOxygenChanged?.Invoke(currentOxygen, maxOxygen);
    }

    // À appeler quand le joueur entre/sort d'une zone sans oxygène (eau, espace, gaz)
    public void SetOxygenDepletion(bool depleting)
    {
        isDepletingOxygen = depleting;
    }

    private void Die()
    {
        isDead = true;
        OnDeath?.Invoke();

        if (destroyOnDeath)
        {
            Destroy(gameObject);
        }
    }
}