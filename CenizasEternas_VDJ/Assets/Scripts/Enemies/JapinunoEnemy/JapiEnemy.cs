using UnityEngine;

/// <summary>
/// Enemigo Japiñuño: volador que orbita SIEMPRE alrededor de su punto de referencia.
/// NO persigue al jugador: solo ejecuta un ataque en picada (dive/swoop, detección por
/// SphereCast) cuando el jugador entra al radio de ataque medido desde ese punto central.
/// Tras cada picada regresa a su órbita a velocidad constante (retorno fluido).
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class JapiEnemy : BaseFlyingEnemy
{
    // ─── Configuración de ataque en picada ────────────────────────────
    [Header("Japi - Dive Attack")]
    [Tooltip("Velocidad del dive hacia el jugador.")]
    [SerializeField] private float diveSpeed = 18f;
    [Tooltip("Radio del SphereCast durante el dive para detectar al jugador.")]
    [SerializeField] private float diveHitRadius = 1f;
    [Tooltip("Distancia máxima que recorre el dive antes de abortar.")]
    [SerializeField] private float diveMaxDistance = 20f;
    [Tooltip("Duración máxima del dive en segundos (safety net).")]
    [SerializeField] private float diveMaxDuration = 1.5f;
    [Tooltip("Cooldown entre dives mientras orbita al jugador.")]
    [SerializeField] private float diveCooldown = 3f;
    [SerializeField] private int diveDamage = 1;
    [SerializeField] private float diveKnockbackForce = 6f;
    [SerializeField] private LayerMask diveTargetLayer;
    [Tooltip("Capas de geometría (muros/suelo) que detienen el dive para no atravesar el mundo.")]
    [SerializeField] private LayerMask diveObstacleLayer;
    [Tooltip("Radio del OverlapSphere de cortesía al final del dive, por si el jugador esquivó por poco.")]
    [SerializeField] private float diveEndpointForgivenessRadius = 1.5f;

    [Header("Japi - Territorio de ataque")]
    [Tooltip("Radio alrededor del PUNTO DE REFERENCIA DE VUELO (orbitCenter) dentro del cual el Japi " +
             "ataca al jugador. El Japi ya NO persigue: si el jugador está fuera de este radio, solo " +
             "orbita su punto central. Se mide en horizontal (XZ) desde el orbitCenter.")]
    [SerializeField] private float attackRadius = 12f;

    [Header("Japi - Retorno")]
    [Tooltip("Velocidad de vuelo al regresar al punto de órbita original.")]
    [SerializeField] private float returnSpeed = 6f;
    [Tooltip("Distancia a la que se considera que llegó al punto de retorno.")]
    [SerializeField] private float returnArrivalThreshold = 2f;

    // ─── Audio ──────────────────────────────────────────────────────────
    [Header("Japi - Audio (Opcional)")]
    [Tooltip("Emisor de sonido para efectos. Asignar si se desea audio.")]
    [SerializeField] private SFXEmitter sfxEmitter;

    [Tooltip("Loop de aleteo mientras vuela.")]
    [SerializeField] private AudioEventSO flapSound;

    [Tooltip("Sonido del ataque en picada (dive).")]
    [SerializeField] private AudioEventSO attackSound;

    [Tooltip("Sonido al morir. AudioSource temporal para sobrevivir a la destrucción del enemigo.")]
    [SerializeField] private AudioEventSO deathSound;

    // ─── Estados ──────────────────────────────────────────────────────
    private JapiOrbitState orbitState;
    private JapiDiveAttackState diveAttackState;
    private JapiReturnState returnState;

    // ─── Animator ──────────────────────────────────────────────────────────
    // El Animator se obtiene en BaseEnemy.Awake (GetComponentInChildren) y se accede
    // por la propiedad heredada `Anim`. No declarar campo local para evitar shadowing.
    private static readonly int DivingHash = Animator.StringToHash("IsDiving");
    private static readonly int AttackHash = Animator.StringToHash("Attack");

    // ─── Estado runtime del dive ────────────────────────────────────────
    /// <summary>
    /// True mientras el Japi ejecuta un dive. Mientras sea true, el knockback no puede
    /// interrumpir el ataque telegrafiado (ver CanBeKnockedBackInCurrentState).
    /// </summary>
    public bool IsDiving { get; private set; }

    /// <summary>Time.time a partir del cual se permite el próximo dive.</summary>
    public float NextDiveAllowedTime { get; set; }

    // ─── Propiedades de acceso para los estados ───────────────────────
    public float DiveSpeed => diveSpeed;
    public float DiveHitRadius => diveHitRadius;
    public float DiveMaxDistance => diveMaxDistance;
    public float DiveMaxDuration => diveMaxDuration;
    public float DiveCooldown => diveCooldown;
    public int DiveDamage => diveDamage;
    public float DiveKnockbackForce => diveKnockbackForce;
    public LayerMask DiveTargetLayer => diveTargetLayer;
    public LayerMask DiveObstacleLayer => diveObstacleLayer;
    public float DiveEndpointForgivenessRadius => diveEndpointForgivenessRadius;
    public float AttackRadius => attackRadius;
    public float ReturnSpeed => returnSpeed;
    public float ReturnArrivalThreshold => returnArrivalThreshold;

    // ─── Helpers compartidos por los estados ────────────────────────────

    /// <summary>
    /// Único punto que cambia el flag IsDiving y el bool del Animator a la vez,
    /// para que nunca se desincronicen. El Animator usa IsDiving para Idle→Dive: mientras
    /// sea true se reproduce la picada; al ponerse false se vuelve a Idle (salvo que justo
    /// se haya disparado el trigger Attack del golpe, que tiene prioridad).
    /// </summary>
    public void SetDiving(bool diving)
    {
        IsDiving = diving;
        if (Anim != null)
        {
            Anim.SetBool(DivingHash, diving);
            // Al iniciar una picada, limpiar cualquier trigger de ataque obsoleto para que
            // el Dive no salte de inmediato a Attack por un trigger sin consumir del ciclo previo.
            if (diving)
                Anim.ResetTrigger(AttackHash);
        }
    }

    /// <summary>
    /// Dispara la animación de golpe (Attack) en el punto de impacto del dive.
    /// Trigger one-shot: el Animator hace Dive → Attack → (al terminar) → Idle.
    /// Se invoca al concluir la picada (impacto, muro, distancia o tiempo).
    /// </summary>
    public void TriggerAttackAnimation()
    {
        if (Anim != null)
            Anim.SetTrigger(AttackHash);
    }

    /// <summary>
    /// Cero total de velocidad. Los voladores no tienen gravedad que drene residuos,
    /// así que conviene limpiar defensivamente al entrar a cada estado.
    /// </summary>
    public void ResetVelocity()
    {
        Rb.linearVelocity = Vector3.zero;
        Rb.angularVelocity = Vector3.zero;
    }

    // ─── Métodos de Audio ────────────────────────────────────────
    // El loop de aleteo se mantiene mientras el Japi vive (arranca en Start) y se corta
    // al morir; los estados de movimiento no lo reinician para evitar glitches de reinicio.

    /// <summary>Inicia el loop de aleteo. Llamado al spawnear.</summary>
    public void StartFlapSound()
    {
        if (sfxEmitter != null && flapSound != null)
            sfxEmitter.PlayLoop(flapSound);
    }

    /// <summary>Detiene el loop de aleteo. Llamado al morir.</summary>
    public void StopFlapSound()
    {
        if (sfxEmitter != null)
            sfxEmitter.StopLoop();
    }

    /// <summary>Sonido one-shot del ataque en picada.</summary>
    public void PlayAttackSound()
    {
        if (sfxEmitter != null && attackSound != null)
            sfxEmitter.Play(attackSound);
    }

    // ─── Acceso a estados para transiciones ───────────────────────────
    public JapiOrbitState OrbitState => orbitState;
    public JapiDiveAttackState DiveAttackState => diveAttackState;
    public JapiReturnState ReturnState => returnState;

    // ═══════════════════════════════════════════════════════════════════
    // TERRITORIO DE ATAQUE (radio alrededor del punto de referencia)
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// True si el jugador está dentro del radio de ataque medido desde el PUNTO DE
    /// REFERENCIA DE VUELO (orbitCenter), NO desde el Japi. El Japi ya no persigue:
    /// solo ataca cuando el jugador invade el radio de su punto central.
    /// Se mide en el plano horizontal (XZ) para que la altura de vuelo no afecte el rango.
    /// </summary>
    public bool IsPlayerInAttackRadius()
    {
        Transform player = PlayerTransform;
        if (player == null)
            return false;

        Vector3 center = OrbitCenter != null ? OrbitCenter.position : GetSavedOrbitCenterPosition();

        float dx = player.position.x - center.x;
        float dz = player.position.z - center.z;
        return (dx * dx + dz * dz) <= attackRadius * attackRadius;
    }

    // ═══════════════════════════════════════════════════════════════════
    // IMPLEMENTACIÓN DE ABSTRACT
    // ═══════════════════════════════════════════════════════════════════


    protected override void InitializeStates()
    {
        orbitState = new JapiOrbitState();
        diveAttackState = new JapiDiveAttackState();
        returnState = new JapiReturnState();

        StateMachine.Initialize(orbitState);
    }

    protected override void Start()
    {
        base.Start();

        // El Japi siempre está volando: el aleteo es un loop continuo mientras vive.
        StartFlapSound();
    }

    // ─── Hooks de BaseEnemy ─────────────────────────────────────────────

    /// <summary>
    /// El dive es un ataque telegrafiado ininterrumpible: un golpe ligero del jugador
    /// mid-picada no debe cancelar el ataque ni dejar el bool IsDiving colgado.
    /// </summary>
    protected override bool CanBeKnockedBackInCurrentState() => !IsDiving;

    /// <summary>
    /// Limpia el estado de dive al morir para que el cadáver no quede congelado en la
    /// animación de picada durante el dissolve. (BaseEnemy.HandleDeath ya invoca el Exit
    /// del estado actual, pero esto es defensa adicional.)
    /// </summary>
    protected override void HandleDeath()
    {
        SetDiving(false);

        // Audio de muerte: cortar el loop de aleteo y reproducir el sonido con un
        // AudioSource temporal (PlayAtPoint), que sobrevive a la destrucción del enemigo.
        StopFlapSound();
        if (deathSound != null)
            deathSound.PlayAtPoint(transform.position);

        base.HandleDeath();
    }

    /// <summary>
    /// El Japi ya NO persigue. Tras recuperarse de un knockback con el jugador cerca,
    /// vuelve a su punto de referencia a velocidad constante vía ReturnState y reanuda la
    /// órbita (ReturnState cae a OrbitState si aún no hay un centro de órbita guardado).
    /// </summary>
    public override void TransitionToChaseState()
    {
        StateMachine.ChangeState(returnState);
    }

    public override void TransitionToPatrolState()
    {
        StateMachine.ChangeState(orbitState);
    }

#if UNITY_EDITOR
    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();

        // Radio de ataque: territorio alrededor del punto de referencia de vuelo.
        // Si el jugador entra aquí, el Japi pica; fuera de él, solo orbita (no persigue).
        Vector3 territoryCenter = OrbitCenter != null ? OrbitCenter.position : transform.position;
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.25f);
        Gizmos.DrawWireSphere(territoryCenter, attackRadius);

        // Radio de detección del SphereCast del dive
        Gizmos.color = new Color(1f, 0.3f, 0f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, diveHitRadius);

        // Indicar dirección de dive (hacia adelante)
        Gizmos.color = new Color(1f, 0f, 0f, 0.6f);
        Gizmos.DrawRay(transform.position, transform.forward * 3f);
    }
#endif
}