using System;
using UnityEngine;

/// <summary>
/// Sistema de vida del jugador.
/// Añade i-frames (invulnerabilidad temporal) después de recibir daño.
/// Coordina con PlayerController para el estado de knockback.
/// </summary>
public class PlayerHealth : BaseHealth
{
    [Header("Invulnerabilidad")]
    [Tooltip("Duración de los i-frames después de recibir daño.")]
    [SerializeField] private float invulnerabilityDuration = 1.5f;

    [Header("Feedback Visual")]
    [Tooltip("Renderer del jugador para el efecto de daño.")]
    [SerializeField] private Renderer playerRenderer;

    [Tooltip("Color durante el estado de daño/knockback.")]
    [SerializeField] private Color damageColor = Color.red;

    [Header("Parpadeo de Invulnerabilidad")]
    [Tooltip("Si está activo, el jugador parpadea durante la invulnerabilidad.")]
    [SerializeField] private bool blinkDuringInvulnerability = true;

    [Tooltip("Velocidad del parpadeo (veces por segundo).")]
    [SerializeField] private float blinkRate = 10f;

    /// <summary>Se dispara al iniciar el período de invulnerabilidad.</summary>
    public event Action OnInvulnerabilityStarted;

    /// <summary>Se dispara al terminar el período de invulnerabilidad.</summary>
    public event Action OnInvulnerabilityEnded;

    private bool isInvulnerable;
    private float invulnerabilityTimer;

    private PlayerController playerController;

    private Material playerMaterial;
    private Color originalColor;
    private bool isShowingDamageVisual;

    public bool IsInvulnerable => isInvulnerable;

    protected override void Awake()
    {
        base.Awake();
        maxHealth = 3;
        currentHealth = maxHealth;

        playerController = GetComponent<PlayerController>();

        CacheRendererMaterial();
    }

    private void CacheRendererMaterial()
    {
        if (playerRenderer != null)
        {
            playerMaterial = playerRenderer.material;
            originalColor = playerMaterial.color;
        }
    }

    private void Update()
    {
        UpdateInvulnerability();
        UpdateBlink();
    }

    /// <summary>
    /// Sobrescribe TakeDamage para verificar i-frames antes de aplicar daño.
    /// </summary>
    public override void TakeDamage(DamageInfo damageInfo)
    {
        if (isDead)
            return;

        if (isInvulnerable)
            return;

        // Congelado por un sistema externo (ej: pilotando el TorchProjectile):
        // el jugador no puede reaccionar, no debe recibir daño.
        // La muerte por vacío no pasa por aquí (DeathZone usa HandleVoidFall).
        if (playerController != null && playerController.IsExternallyFrozen)
            return;

        if (damageInfo.Amount <= 0)
            return;

        ApplyDamage(damageInfo);
        StartInvulnerability(invulnerabilityDuration);
    }

    private void StartInvulnerability(float duration)
    {
        isInvulnerable = true;
        invulnerabilityTimer = duration;

        OnInvulnerabilityStarted?.Invoke();
    }

    private void UpdateInvulnerability()
    {
        if (!isInvulnerable)
            return;

        invulnerabilityTimer -= Time.deltaTime;

        if (invulnerabilityTimer <= 0f)
        {
            EndInvulnerability();
        }
    }

    private void EndInvulnerability()
    {
        isInvulnerable = false;

        // Asegurar que el renderer esté visible al terminar
        if (playerRenderer != null)
        {
            playerRenderer.enabled = true;
        }

        OnInvulnerabilityEnded?.Invoke();
    }

    private void UpdateBlink()
    {
        if (!blinkDuringInvulnerability || !isInvulnerable || playerRenderer == null)
            return;

        if (isShowingDamageVisual)
            return;

        // Parpadeo usando seno para alternar visibilidad
        bool visible = Mathf.Sin(Time.time * blinkRate * Mathf.PI * 2f) > 0f;
        playerRenderer.enabled = visible;
    }

    /// <summary>
    /// Aplica invulnerabilidad temporal con duración personalizada.
    /// Usado por LevelManager para el respawn.
    /// </summary>
    public void SetTemporaryInvulnerability(float duration)
    {
        StartInvulnerability(duration);
    }

    /// <summary>
    /// Cambia el color del material al color de daño.
    /// Llamado por PlayerMotor al entrar en estado de knockback.
    /// </summary>
    public void ShowDamageVisual()
    {
        isShowingDamageVisual = true;

        if (playerRenderer != null)
        {
            playerRenderer.enabled = true;
        }

        if (playerMaterial != null)
        {
            playerMaterial.color = damageColor;
        }
    }

    /// <summary>
    /// Restaura el color original del material.
    /// Llamado por PlayerMotor al salir del estado de knockback.
    /// </summary>
    public void HideDamageVisual()
    {
        isShowingDamageVisual = false;

        if (playerMaterial != null)
        {
            playerMaterial.color = originalColor;
        }
    }

    /// <summary>
    /// Resetea la vida y cancela cualquier invulnerabilidad activa.
    /// </summary>
    public override void ResetHealth()
    {
        base.ResetHealth();
        isInvulnerable = false;
        invulnerabilityTimer = 0f;
        isShowingDamageVisual = false;
        HideDamageVisual();

        if (playerRenderer != null)
        {
            playerRenderer.enabled = true;
        }
    }

    private void OnDestroy()
    {
        // Limpiar el material instanciado para evitar memory leaks
        if (playerMaterial != null)
        {
            Destroy(playerMaterial);
        }
    }
}