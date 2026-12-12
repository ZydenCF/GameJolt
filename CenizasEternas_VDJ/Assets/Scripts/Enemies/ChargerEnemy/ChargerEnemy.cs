using UnityEngine;
using UnityEngine.VFX;

/// <summary>
/// Enemigo Charger: un embestidor veloz que patrulla aleatoriamente,
/// detecta al jugador con un SphereCast forward, y lo embiste a alta velocidad.
/// 
/// Flujo de embestida:
///   PatrolState → detecta jugador → ChargeState
///   ChargeState (fase recta) → ChargeState (fase corrección) →
///     impacto jugador → RecoveryState → PatrolState
///     impacto pared   → WallStunnedState → PatrolState
///     timer agotado   → ReorientState → ChargeState (reintento)
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class ChargerEnemy : BaseEnemy
{
    // ─── Configuración de patrulla ──────────────────────────────────────
    [Header("Charger - Patrulla")]
    [SerializeField] private float patrolRadius = 8f;
    [SerializeField] private float patrolWaitTime = 2f;
    [SerializeField] private float patrolSpeed = 2.5f;

    // ─── Configuración de detección ─────────────────────────────────────
    [Header("Charger - Detección")]
    [Tooltip("Distancia del SphereCast forward para detectar al jugador.")]
    [SerializeField] private float detectionRayDistance = 20f;
    [Tooltip("Radio del SphereCast de detección. Más ancho = más fácil detectar.")]
    [SerializeField] private float detectionRayRadius = 0.5f;
    [SerializeField] private LayerMask detectionLayer;

    // ─── Configuración de carga ─────────────────────────────────────────
    [Header("Charger - Carga")]
    [SerializeField] private float chargeSpeed = 14f;
    [Tooltip("Duración de la animación de anticipación antes de arrancar la embestida.")]
    [SerializeField] private float anticipationDuration = 0.45f;
    [Tooltip("Tiempo inicial en que el Charger va completamente recto sin corregir rumbo.")]
    [SerializeField] private float straightPhaseDuration = 0.3f;
    [Tooltip("Tiempo máximo de corrección de rumbo antes de considerarse embestida fallida.")]
    [SerializeField] private float correctionPhaseDuration = 1.2f;
    [Tooltip("Velocidad de giro durante la fase de corrección. Menor = más derrape.")]
    [SerializeField] private float chargeTurnSpeed = 2f;
    [Tooltip("Radio del SphereCast frontal para detectar impacto con jugador durante la carga.")]
    [SerializeField] private float chargeHitRadius = 0.8f;
    [Tooltip("Distancia del SphereCast frontal de impacto.")]
    [SerializeField] private float chargeHitDistance = 1.2f;
    [SerializeField] private int chargeDamage = 2;
    [SerializeField] private float chargeKnockbackForce = 15f;
    [SerializeField] private LayerMask chargeTargetLayer;

    [Header("Charger - VFX (Opcional)")]
    [Tooltip("VisualEffect de 'Enemy Dash', ya colocado como hijo de este enemigo (mismo patrón que PlayerPickupVFX: no se instancia, ya vive en la jerarquía y solo se reproduce/detiene por código). Se reproduce al entrar en el estado de carga/ataque.")]
    [SerializeField] private VisualEffect chargeEffect;

    // ─── Configuración de detección de pared ────────────────────────────
    [Header("Charger - Detección de pared")]
    [Tooltip("Radio del SphereCast para detectar paredes.")]
    [SerializeField] private float wallCheckRadius = 0.5f;
    [Tooltip("Distancia del SphereCast para detectar paredes.")]
    [SerializeField] private float wallCheckDistance = 1f;
    [Tooltip("Mínimo Dot(-forward, normalMuro) para considerar un impacto 'de frente' que aturde. " +
             "Contactos rasantes por debajo de este umbral no aturden.")]
    [SerializeField, Range(0f, 1f)] private float wallStunHeadOnThreshold = 0.5f;
    [SerializeField] private LayerMask wallLayer;

    // ─── Configuración de cooldown / validación ─────────────────────────
    [Header("Charger - Cooldown / Anti-spam")]
    [Tooltip("Tiempo mínimo entre embestidas consecutivas tras un golpe o stun.")]
    [SerializeField] private float chargeCooldown = 1.5f;
    [Tooltip("Embestidas fallidas consecutivas antes de desistir y volver a patrullar.")]
    [SerializeField] private int maxFailedChargeAttempts = 2;

    // ─── Configuración de stun ──────────────────────────────────────────
    [Header("Charger - Stun")]
    [SerializeField] private float wallStunDuration = 3f;

    // ─── Configuración de recovery ──────────────────────────────────────
    [Header("Charger - Recovery")]
    [Tooltip("Pausa tras golpear al jugador antes de volver a patrullar.")]
    [SerializeField] private float recoveryDuration = 1f;

    // ─── Configuración de reorientación ─────────────────────────────────
    [Header("Charger - Reorientación")]
    [Tooltip("Tiempo que tarda en girar hacia el jugador antes de reintentar la embestida.")]
    [SerializeField] private float reorientDuration = 0.6f;
    [Tooltip("Velocidad de giro durante la reorientación. Más alto = gira más rápido.")]
    [SerializeField] private float reorientTurnSpeed = 8f;

    // ─── Configuración anti-atasque ─────────────────────────────────────
    [Header("Charger - Anti-atasque")]
    [Tooltip("Cada cuánto (s) se mide si el Charger avanzó mientras patrulla. Si no progresa, descarta el destino y elige otro punto.")]
    [SerializeField] private float stuckCheckInterval = 0.5f;
    [Tooltip("Distancia mínima que debe avanzar en cada intervalo para NO considerarse atascado contra una pared. " +
             "Debe ser bastante menor que patrolSpeed * stuckCheckInterval.")]
    [SerializeField] private float minProgressPerCheck = 0.2f;

    // ─── Audio ───────────────────────────────────────────────────────────
    [Header("Charger - Audio (Opcional)")]
    [Tooltip("Emisor de sonido para efectos. Asignar si se desea audio.")]
    [SerializeField] private SFXEmitter sfxEmitter;

    [Tooltip("Loop de pasos al caminar (patrulla) y correr (embestida).")]
    [SerializeField] private AudioEventSO moveSound;

    [Tooltip("Sonido de anticipación justo antes de arrancar la embestida.")]
    [SerializeField] private AudioEventSO anticipationSound;

    [Tooltip("Sonido al morir. AudioSource temporal para sobrevivir a la destrucción del enemigo.")]
    [SerializeField] private AudioEventSO deathSound;

    // ─── Animator ────────────────────────────────────────────────────────
    // El Animator se obtiene automáticamente desde BaseEnemy.Awake (vía GetComponentInChildren)
    // y se accede mediante la propiedad heredada `Anim`. No declarar campo local para evitar shadowing.

    // ─── Estados ────────────────────────────────────────────────────────
    private ChargerPatrolState patrolState;
    private ChargerChargeState chargeState;
    private ChargerWallStunnedState wallStunnedState;
    private ChargerRecoveryState recoveryState;
    private ChargerReorientState reorientState;

    // ─── Estado runtime: cooldown y contador de fallos ──────────────────
    /// <summary>Time.time a partir del cual se permite la próxima embestida.</summary>
    public float NextChargeAllowedTime { get; set; }
    /// <summary>Embestidas fallidas consecutivas (sin impactar jugador ni pared).</summary>
    private int failedChargeAttempts;

    public void IncrementFailedCharges() => failedChargeAttempts++;
    public void ResetFailedCharges() => failedChargeAttempts = 0;
    public bool HasExhaustedChargeAttempts => failedChargeAttempts >= maxFailedChargeAttempts;
    public void ArmChargeCooldown() => NextChargeAllowedTime = Time.time + chargeCooldown;
    public bool IsChargeCooldownReady => Time.time >= NextChargeAllowedTime;


    // ─── Animator Hashes ─────────────────────────────────────────
    private static readonly int SpeedHash =
        Animator.StringToHash("Speed");

    private static readonly int ChargeHash =
        Animator.StringToHash("Charge");

    private static readonly int StopChargeHash =
        Animator.StringToHash("StopCharge");


    // ─── Propiedades: Patrulla ───────────────────────────────────────────
    public float PatrolRadius => patrolRadius;
    public float PatrolWaitTime => patrolWaitTime;
    public float PatrolSpeed => patrolSpeed;

    // ─── Propiedades: Detección ──────────────────────────────────────────
    public float DetectionRayDistance => detectionRayDistance;
    public float DetectionRayRadius => detectionRayRadius;
    public LayerMask DetectionLayer => detectionLayer;

    // ─── Propiedades: Carga ──────────────────────────────────────────────
    public float ChargeSpeed => chargeSpeed;
    public float AnticipationDuration => anticipationDuration;
    public float StraightPhaseDuration => straightPhaseDuration;
    public float CorrectionPhaseDuration => correctionPhaseDuration;
    public float ChargeTurnSpeed => chargeTurnSpeed;
    public float ChargeHitRadius => chargeHitRadius;
    public float ChargeHitDistance => chargeHitDistance;
    public int ChargeDamage => chargeDamage;
    public float ChargeKnockbackForce => chargeKnockbackForce;
    public LayerMask ChargeTargetLayer => chargeTargetLayer;

    // ─── Propiedades: Pared ──────────────────────────────────────────────
    public float WallCheckRadius => wallCheckRadius;
    public float WallCheckDistance => wallCheckDistance;
    public float WallStunHeadOnThreshold => wallStunHeadOnThreshold;
    public LayerMask WallLayer => wallLayer;

    // ─── Propiedades: Cooldown ───────────────────────────────────────────
    public float ChargeCooldown => chargeCooldown;
    public int MaxFailedChargeAttempts => maxFailedChargeAttempts;

    // ─── Propiedades: Stun / Recovery ───────────────────────────────────
    public float WallStunDuration => wallStunDuration;
    public float RecoveryDuration => recoveryDuration;

    // ─── Propiedades: Reorientación ──────────────────────────────────────
    public float ReorientDuration => reorientDuration;
    public float ReorientTurnSpeed => reorientTurnSpeed;

    // ─── Propiedades: Anti-atasque ───────────────────────────────────────
    public float StuckCheckInterval => stuckCheckInterval;
    public float MinProgressPerCheck => minProgressPerCheck;

    // ─── Acceso a estados para transiciones ─────────────────────────────
    public ChargerPatrolState PatrolState => patrolState;
    public ChargerChargeState ChargeState => chargeState;
    public ChargerWallStunnedState WallStunnedState => wallStunnedState;
    public ChargerRecoveryState RecoveryState => recoveryState;
    public ChargerReorientState ReorientState => reorientState;

    protected override void InitializeStates()
    {
        patrolState = new ChargerPatrolState();
        chargeState = new ChargerChargeState();
        wallStunnedState = new ChargerWallStunnedState();
        recoveryState = new ChargerRecoveryState();
        reorientState = new ChargerReorientState();

        StateMachine.Initialize(patrolState);
    }

    // ─── Métodos de Animación ────────────────────────────────────
    // Usan la propiedad `Anim` heredada de BaseEnemy (auto-asignada en BaseEnemy.Awake).
    // Los triggers resetean el opuesto antes de setearse para que no queden encolados
    // en re-entradas rápidas (Patrol→Charge→Reorient→Charge).

    public void PlayIdleAnimation()
    {
        if (Anim == null) return;
        Anim.SetFloat(SpeedHash, 0f);
    }

    public void PlayWalkAnimation()
    {
        if (Anim == null) return;
        Anim.SetFloat(SpeedHash, 0.5f);
    }

    public void PlayRunAnimation()
    {
        if (Anim == null) return;
        Anim.SetFloat(SpeedHash, 1f);
    }

    public void PlayChargeAnimation()
    {
        if (Anim == null) return;
        Anim.ResetTrigger(StopChargeHash);
        Anim.ResetTrigger(ChargeHash);
        Anim.SetTrigger(ChargeHash);
    }

    public void PlayStopChargeAnimation()
    {
        if (Anim == null) return;
        Anim.ResetTrigger(ChargeHash);
        Anim.ResetTrigger(StopChargeHash);
        Anim.SetTrigger(StopChargeHash);
    }

    /// <summary>
    /// Limpia ambos triggers de carga sin disparar ninguno. Se llama al volver a Patrol
    /// para que no quede un trigger encolado que se consuma en el estado equivocado.
    /// </summary>
    public void ResetChargeTriggers()
    {
        if (Anim == null) return;
        Anim.ResetTrigger(ChargeHash);
        Anim.ResetTrigger(StopChargeHash);
    }

    // ─── Métodos de Audio ────────────────────────────────────────
    // Los estados llaman a estos métodos; los AudioEventSO y el SFXEmitter
    // viven en el enemigo para mantener la configuración centralizada.

    /// <summary>Inicia el loop de movimiento (caminar en patrulla, correr en embestida).</summary>
    public void StartMoveSound()
    {
        if (sfxEmitter != null && moveSound != null)
            sfxEmitter.PlayLoop(moveSound);
    }

    /// <summary>Detiene el loop de movimiento (al esperar en patrulla, al terminar la carga o al morir).</summary>
    public void StopMoveSound()
    {
        if (sfxEmitter != null)
            sfxEmitter.StopLoop();
    }

    /// <summary>Sonido one-shot de anticipación al iniciar el windup de la embestida.</summary>
    public void PlayAnticipationSound()
    {
        if (sfxEmitter != null && anticipationSound != null)
            sfxEmitter.Play(anticipationSound);
    }

    // ─── Métodos de VFX ───────────────────────────────────────────
    // Igual que los métodos de audio de arriba: los estados llaman a estos
    // hooks en vez de tocar el VisualEffect directamente.

    /// <summary>Reproduce el VFX de embestida (ej: Enemy Dash). Llamar al entrar en ChargerChargeState.</summary>
    public void PlayChargeEffect()
    {
        if (chargeEffect == null)
            return;

        // Empieza inactivo en la jerarquía; Play() no hace nada sobre un
        // VisualEffect cuyo GameObject está desactivado, así que lo activamos primero.
        chargeEffect.gameObject.SetActive(true);
        chargeEffect.Play();
    }

    /// <summary>Detiene el VFX de embestida. Llamar al salir de ChargerChargeState (impacto, pared, timeout).</summary>
    public void StopChargeEffect()
    {
        if (chargeEffect == null)
            return;

        chargeEffect.Stop();
        chargeEffect.gameObject.SetActive(false);
    }

    // ─── Hooks de BaseEnemy ─────────────────────────────────────────────

    /// <summary>
    /// La embestida y su reorientación son ataques telegrafiados ininterrumpibles:
    /// un golpe ligero del jugador no debe abortar la carga ni dejar la corrutina/timer colgando.
    /// </summary>
    protected override bool CanBeKnockedBackInCurrentState()
    {
        IEnemyState current = StateMachine?.CurrentState;
        return !(current is ChargerChargeState || current is ChargerReorientState);
    }

    /// <summary>
    /// Limpia triggers encolados y corrutinas al morir (BaseEnemy.HandleDeath ya invoca
    /// el Exit del estado actual, pero esto es defensa adicional contra triggers encolados).
    /// </summary>
    protected override void HandleDeath()
    {
        StopAllCoroutines();

        if (Anim != null)
        {
            Anim.ResetTrigger(ChargeHash);
            Anim.ResetTrigger(StopChargeHash);
            Anim.SetFloat(SpeedHash, 0f);
        }

        // Audio de muerte: cortar el loop de movimiento y reproducir el sonido con un
        // AudioSource temporal (PlayAtPoint), que sobrevive a la destrucción del enemigo.
        StopMoveSound();
        if (deathSound != null)
            deathSound.PlayAtPoint(transform.position);

        base.HandleDeath();
    }

    public override void TransitionToChaseState()
    {
        // El Charger no tiene ChaseState — vuelve a patrullar y re-detecta.
        StateMachine.ChangeState(patrolState);
    }

    public override void TransitionToPatrolState()
    {
        StateMachine.ChangeState(patrolState);
    }

#if UNITY_EDITOR
    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();

        Vector3 rayOrigin = transform.position + Vector3.up * 0.5f;

        // SphereCast de detección (forward)
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(rayOrigin, rayOrigin + transform.forward * detectionRayDistance);
        Gizmos.DrawWireSphere(rayOrigin + transform.forward * detectionRayDistance, detectionRayRadius);

        // Radio de impacto durante carga
        Gizmos.color = new Color(1f, 0f, 0f, 0.4f);
        Gizmos.DrawWireSphere(rayOrigin + transform.forward * chargeHitDistance, chargeHitRadius);

        // Check de pared
        Gizmos.color = new Color(0f, 0f, 1f, 0.3f);
        Gizmos.DrawWireSphere(rayOrigin + transform.forward * wallCheckDistance, wallCheckRadius);
    }
#endif
}