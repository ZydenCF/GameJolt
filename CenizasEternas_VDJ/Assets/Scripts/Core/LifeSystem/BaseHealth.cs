using System;
using UnityEngine;

/// <summary>
/// Clase base abstracta para el sistema de vida.
/// Maneja la l�gica com�n de vida, da�o y muerte.
/// Las clases derivadas implementan comportamientos espec�ficos.
/// </summary>
public abstract class BaseHealth : MonoBehaviour, IDamageable
{
    [Header("Configuraci�n de Vida")]
    [SerializeField] protected int maxHealth = 3;

    /// <summary>Se dispara al recibir da�o. Par�metro: informaci�n del da�o recibido.</summary>
    public event Action<DamageInfo> OnDamaged;

    /// <summary>Se dispara al morir.</summary>
    public event Action OnDied;

    /// <summary>Se dispara al cambiar la vida. Par�metros: (vidaActual, vidaM�xima).</summary>
    public event Action<int, int> OnHealthChanged;

    /// <summary>Se dispara al curarse. Par�metro: cantidad curada.</summary>
    public event Action<int> OnHealed;

    protected int currentHealth;
    protected bool isDead;

    // Último DamageInfo recibido, cacheado para que la lógica de muerte
    // pueda consultar la dirección del golpe que mató a la entidad.
    private DamageInfo lastDamageInfo;

    public int CurrentHealth => currentHealth;
    public int MaxHealth => maxHealth;
    public bool IsAlive => !isDead;

    /// <summary>
    /// Información del último daño recibido. Útil para que la lógica de muerte
    /// pueda reaccionar a la dirección del golpe (ej: salir volando hacia atrás).
    /// </summary>
    public DamageInfo LastDamageInfo => lastDamageInfo;

    protected virtual void Awake()
    {
        currentHealth = maxHealth;
    }

    /// <summary>
    /// Aplica da�o a la entidad.
    /// Las clases derivadas pueden sobrescribir para a�adir l�gica adicional (ej: i-frames).
    /// </summary>
    public virtual void TakeDamage(DamageInfo damageInfo)
    {
        if (isDead)
            return;

        if (damageInfo.Amount <= 0)
            return;

        ApplyDamage(damageInfo);
    }

    /// <summary>
    /// L�gica interna de aplicaci�n de da�o.
    /// Separada de TakeDamage para permitir que las clases derivadas
    /// validen condiciones (i-frames) antes de llamar a este m�todo.
    /// </summary>
    protected void ApplyDamage(DamageInfo damageInfo)
    {
        // Cachear el último daño recibido para que sistemas externos (ej: muerte) puedan consultarlo
        lastDamageInfo = damageInfo;

        currentHealth -= damageInfo.Amount;
        currentHealth = Mathf.Max(currentHealth, 0);
        OnDamaged?.Invoke(damageInfo);
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        if (currentHealth <= 0)
        {
            isDead = true;
            Die();
        }
    }

    /// <summary>
    /// L�gica de muerte. Cada entidad define qu� sucede al morir.
    /// </summary>
    protected virtual void Die()
    {
        OnDied?.Invoke();
    }

    /// <summary>
    /// Restaura vida a la entidad.
    /// </summary>
    /// <param name="amount">Cantidad de vida a restaurar.</param>
    public virtual void Heal(int amount)
    {
        if (isDead || amount <= 0)
            return;

        int previousHealth = currentHealth;
        currentHealth += amount;
        currentHealth = Mathf.Min(currentHealth, maxHealth);

        int actualHealed = currentHealth - previousHealth;

        if (actualHealed > 0)
        {
            OnHealed?.Invoke(actualHealed);
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }
    }

    /// <summary>
    /// Resetea la vida al m�ximo. �til para respawn o reinicio de nivel.
    /// </summary>
    public virtual void ResetHealth()
    {
        currentHealth = maxHealth;
        isDead = false;

        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    /// <summary>
    /// Mata instant�neamente a la entidad, ignorando cualquier protecci�n.
    /// �til para ca�das al vac�o o triggers de muerte instant�nea.
    /// </summary>
    public void Kill()
    {
        if (isDead)
            return;

        currentHealth = 0;
        isDead = true;

        OnHealthChanged?.Invoke(currentHealth, maxHealth);
        Die();
    }
}