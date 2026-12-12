using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sistema de combate melee del jugador.
/// Maneja el combo de 3 golpes con ventana de input configurable,
/// cooldown post-combo y la restricción de un solo golpe aéreo.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class PlayerCombat : MonoBehaviour
{
    [Header("Combo")]
    [Tooltip("Duración de cada golpe del combo en segundos.")]
    [SerializeField] private float attackDuration = 0.4f;

    [Tooltip("Ventana de tiempo después de cada golpe para continuar el combo.")]
    [SerializeField] private float comboWindowDuration = 0.5f;

    [Tooltip("Cooldown después del segundo golpe antes de poder atacar de nuevo.")]
    [SerializeField] private float comboFinisherCooldown = 1.2f;

    [Header("Ataque Aéreo")]
    [Tooltip("Duración del ataque aéreo en segundos.")]
    [SerializeField] private float airAttackDuration = 0.5f;

    [Header("Hitbox")]
    [Tooltip("Centro del hitbox de ataque relativo al jugador.")]
    [SerializeField] private Vector3 hitboxOffset = new Vector3(0f, 1f, 1f);

    [Tooltip("Radio del hitbox de ataque.")]
    [SerializeField] private float hitboxRadius = 1.5f;

    [Tooltip("Layers que reciben daño.")]
    [SerializeField] private LayerMask damageableLayers;

    [Header("Daño")]
    [Tooltip("Daño plano aplicado en cada golpe del combo y en el ataque aéreo.")]
    [SerializeField] private int meleeDamage = 10;

    [Tooltip("Fuerza de knockback aplicada al enemigo golpeado.")]
    [SerializeField] private float knockbackForce = 5f;

    /// <summary>Se dispara cuando inicia un ataque en suelo.</summary>
    public event Action OnAttackStarted;

    /// <summary>Se dispara cuando termina un ataque en suelo (o el combo completo).</summary>
    public event Action OnAttackFinished;

    /// <summary>Se dispara cuando inicia un ataque aéreo.</summary>
    public event Action OnAirAttackStarted;

    /// <summary>Se dispara cuando termina un ataque aéreo.</summary>
    public event Action OnAirAttackFinished;

    /// <summary>Se dispara al conectar un golpe. Parámetro: número del golpe en el combo (1-2).</summary>
    public event Action<int> OnHitConnected;

    private PlayerMotor motor;

    // Estado del combo
    private int currentComboStep;
    private float attackTimer;
    private float comboWindowTimer;
    private float cooldownTimer;
    private bool isAttacking;
    private bool isInComboWindow;
    private bool isInCooldown;
    private bool comboInputBuffered;

    // Estado del ataque aéreo
    private bool hasUsedAirAttack;
    private bool isAirAttacking;
    private float airAttackTimer;

    // Cache para evitar allocations en hit detection
    private Collider[] hitResults = new Collider[10];

    // Evita golpear el mismo IDamageable múltiples veces por swing
    // (un enemigo puede tener varios colliders dentro del layer)
    private readonly HashSet<IDamageable> hitThisSwing = new HashSet<IDamageable>();

    public int CurrentComboStep => currentComboStep;
    public bool IsAttacking => isAttacking || isAirAttacking;

    private void Awake()
    {
        motor = GetComponent<PlayerMotor>();
    }

    private void Update()
    {
        UpdateCooldown();
        UpdateAttack();
        UpdateComboWindow();
        UpdateAirAttack();
    }

    // ─── Ataque en suelo (Combo) ─────────────────────────────────

    /// <summary>
    /// Intenta ejecutar un ataque en suelo.
    /// Si está en ventana de combo, avanza al siguiente golpe.
    /// Retorna true si el ataque se inició.
    /// </summary>
    public bool TryAttack()
    {
        if (isInCooldown || isAirAttacking)
            return false;

        // Si estamos atacando, buffear el input para la ventana de combo
        if (isAttacking)
        {
            comboInputBuffered = true;
            return false;
        }

        // Si estamos en ventana de combo, avanzar al siguiente golpe
        if (isInComboWindow)
        {
            ExecuteNextComboStep();
            return true;
        }

        // Iniciar combo desde el primer golpe
        if (!isAttacking)
        {
            StartCombo();
            return true;
        }

        return false;
    }

    private void StartCombo()
    {
        currentComboStep = 1;
        isAttacking = true;
        isInComboWindow = false;
        comboInputBuffered = false;
        attackTimer = attackDuration;

        PerformHitDetection();
        OnAttackStarted?.Invoke();
    }

    private void ExecuteNextComboStep()
    {
        currentComboStep++;
        isAttacking = true;
        isInComboWindow = false;
        comboInputBuffered = false;
        attackTimer = attackDuration;

        PerformHitDetection();
        OnAttackStarted?.Invoke();
    }

    private void UpdateAttack()
    {
        if (!isAttacking)
            return;

        attackTimer -= Time.deltaTime;

        if (attackTimer > 0f)
            return;

        isAttacking = false;

        // Si completó el segundo golpe, entrar en cooldown
        if (currentComboStep >= 2)
        {
            EndCombo();
            return;
        }

        // Entrar en ventana de combo
        isInComboWindow = true;
        comboWindowTimer = comboWindowDuration;

        // Si hubo input buffereado durante el golpe, ejecutar inmediatamente
        if (comboInputBuffered)
        {
            comboInputBuffered = false;
            ExecuteNextComboStep();
        }
    }

    private void UpdateComboWindow()
    {
        if (!isInComboWindow)
            return;

        comboWindowTimer -= Time.deltaTime;

        if (comboWindowTimer > 0f)
            return;

        // La ventana expiró sin input, resetear combo
        ResetCombo();
    }

    private void EndCombo()
    {
        currentComboStep = 0;
        isAttacking = false;
        isInComboWindow = false;
        comboInputBuffered = false;
        isInCooldown = true;
        cooldownTimer = comboFinisherCooldown;

        OnAttackFinished?.Invoke();
    }

    private void ResetCombo()
    {
        currentComboStep = 0;
        isAttacking = false;
        isInComboWindow = false;
        comboInputBuffered = false;

        OnAttackFinished?.Invoke();
    }

    private void UpdateCooldown()
    {
        if (!isInCooldown)
            return;

        cooldownTimer -= Time.deltaTime;

        if (cooldownTimer <= 0f)
        {
            isInCooldown = false;
        }
    }

    // ─── Ataque aéreo ────────────────────────────────────────────

    /// <summary>
    /// Intenta ejecutar un ataque aéreo.
    /// Solo se permite uno por salto.
    /// Retorna true si el ataque se inició.
    /// </summary>
    public bool TryAirAttack()
    {
        if (hasUsedAirAttack || isAirAttacking || isAttacking)
            return false;

        hasUsedAirAttack = true;
        isAirAttacking = true;
        airAttackTimer = airAttackDuration;

        // Cancelar la caída durante el ataque aéreo
        motor.StopAllVelocity();

        PerformHitDetection();
        OnAirAttackStarted?.Invoke();

        return true;
    }

    private void UpdateAirAttack()
    {
        if (!isAirAttacking)
            return;

        airAttackTimer -= Time.deltaTime;

        if (airAttackTimer > 0f)
            return;

        isAirAttacking = false;
        OnAirAttackFinished?.Invoke();
    }

    /// <summary>
    /// Resetea el ataque aéreo. Llamado por PlayerController al aterrizar.
    /// </summary>
    public void ResetAirAttack()
    {
        hasUsedAirAttack = false;
        isAirAttacking = false;
    }

    // ─── Detección de golpe ──────────────────────────────────────

    private void PerformHitDetection()
    {
        Vector3 hitboxCenter = transform.position
                             + transform.forward * hitboxOffset.z
                             + transform.up * hitboxOffset.y
                             + transform.right * hitboxOffset.x;

        int hitCount = Physics.OverlapSphereNonAlloc(
            hitboxCenter,
            hitboxRadius,
            hitResults,
            damageableLayers,
            QueryTriggerInteraction.Ignore
        );

        hitThisSwing.Clear();

        for (int i = 0; i < hitCount; i++)
        {
            // Buscamos IDamageable en el objeto o en su padre, por si el collider
            // está en un child object separado del root del enemigo.
            IDamageable damageable = hitResults[i].GetComponentInParent<IDamageable>();
            if (damageable == null || !damageable.IsAlive)
                continue;

            // Evitar golpear el mismo enemigo más de una vez por swing
            if (!hitThisSwing.Add(damageable))
                continue;

            // Dirección del golpe: del jugador hacia el enemigo (para knockback)
            Vector3 hitDirection = hitResults[i].transform.position - transform.position;
            hitDirection.y = 0f;

            DamageInfo damageInfo = new DamageInfo(
                meleeDamage,
                hitDirection,
                knockbackForce,
                applyKnockback: true,
                source: gameObject
            );

            damageable.TakeDamage(damageInfo);

            // Aplicar knockback si el objetivo lo soporta
            IKnockbackable knockbackable = hitResults[i].GetComponentInParent<IKnockbackable>();
            knockbackable?.ApplyKnockback(hitDirection, knockbackForce);

            int comboStep = isAirAttacking ? 0 : currentComboStep;
            OnHitConnected?.Invoke(comboStep);
        }
    }

    // ─── Debug ───────────────────────────────────────────────────

    private void OnDrawGizmosSelected()
    {
        // Visualizar el hitbox de ataque en el editor
        Gizmos.color = Color.red;
        Vector3 hitboxCenter = transform.position
                             + transform.forward * hitboxOffset.z
                             + transform.up * hitboxOffset.y
                             + transform.right * hitboxOffset.x;
        Gizmos.DrawWireSphere(hitboxCenter, hitboxRadius);
    }
}