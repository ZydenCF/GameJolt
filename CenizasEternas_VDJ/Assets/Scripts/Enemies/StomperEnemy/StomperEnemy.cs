using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Enemigo Stomper: un aplastador pesado que patrulla aleatoriamente,
/// persigue al jugador cuando lo detecta, y ataca con salto parabólico (AoE al aterrizar)
/// o golpe melee si está demasiado cerca.
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class StomperEnemy : BaseEnemy
{
    // ─── Configuración de patrulla ──────────────────────────────────────
    [Header("Stomper - Patrulla")]
    [SerializeField] private float patrolRadius = 8f;
    [SerializeField] private float patrolWaitTime = 2f;
    [SerializeField] private float patrolSpeed = 2f;

    // ─── Configuración de persecución ────────────────────────────────────
    [Header("Stomper - Persecución")]
    [SerializeField] private float chaseSpeed = 4.5f;
    [SerializeField] private float chasePathRecalculateInterval = 0.3f;
    [Tooltip("Fallos consecutivos de pathfinding antes de volver a patrullar.")]
    [SerializeField] private int chaseMaxPathFailures = 3;

    // ─── Configuración de salto ─────────────────────────────────────────
    [Header("Stomper - Salto de ataque")]
    [SerializeField] private float jumpAttackMinRange = 4f;
    [SerializeField] private float jumpAttackMaxRange = 12f;
    [SerializeField] private float jumpHeight = 6f;
    [SerializeField] private float jumpDuration = 0.8f;
    [Tooltip("Radio del OverlapSphere al aterrizar para dañar al jugador.")]
    [SerializeField] private float stompDamageRadius = 3f;
    [SerializeField] private int stompDamage = 2;
    [SerializeField] private float stompKnockbackForce = 12f;
    [SerializeField] private LayerMask stompTargetLayer;

    [Header("Stomper - VFX (Opcional)")]
    [Tooltip("GameObject 'GroundSlam' (contiene varios ParticleSystem hijos: Heat, Rocks, Dust), ya colocado como hijo de este enemigo. Empieza inactivo en la jerarquía. Se activa y reproduce todos sus ParticleSystem al aterrizar el stomp.")]
    [SerializeField] private GameObject groundSlamEffect;

    [Tooltip("Segundos que queda activo GroundSlam después de reproducirse, antes de desactivarse solo automáticamente.")]
    [SerializeField] private float groundSlamEffectDuration = 2f;

    // ─── Validación del destino del salto ───────────────────────────────
    [Header("Stomper - Validación del salto")]
    [Tooltip("Radio para muestrear el NavMesh cerca del jugador y encontrar un punto alcanzable.")]
    [SerializeField] private float jumpTargetSampleRadius = 1.5f;
    [Tooltip("Altura sobre el XZ del jugador desde la que se lanza el raycast para encontrar suelo real.")]
    [SerializeField] private float jumpRaycastStartHeight = 5f;
    [Tooltip("Distancia máxima del raycast vertical buscando suelo bajo el jugador.")]
    [SerializeField] private float jumpRaycastMaxDistance = 20f;
    [Tooltip("Diferencia de altura máxima permitida hacia arriba entre despegue y aterrizaje. Si excede, se aborta el salto.")]
    [SerializeField] private float jumpMaxRiseClamp = 4f;
    [Tooltip("Diferencia de altura máxima permitida hacia abajo entre despegue y aterrizaje. Si excede, se aborta el salto.")]
    [SerializeField] private float jumpMaxDropClamp = 8f;
    [Tooltip("Margen vertical para snap al suelo al aterrizar.")]
    [SerializeField] private float landingSnapStartHeight = 1f;
    [Tooltip("Distancia máxima del raycast de snap al suelo en el aterrizaje.")]
    [SerializeField] private float landingSnapMaxDistance = 5f;

    // ─── Cooldowns ──────────────────────────────────────────────────────
    [Header("Stomper - Cooldowns")]
    [Tooltip("Tiempo mínimo entre saltos consecutivos para evitar spam.")]
    [SerializeField] private float jumpAttackCooldown = 2f;
    [Tooltip("Tiempo mínimo entre ataques (de cualquier tipo) para evitar oscilación Melee↔Chase↔Melee.")]
    [SerializeField] private float attackChainCooldown = 0.5f;

    // ─── Configuración de melee ─────────────────────────────────────────
    [Header("Stomper - Melee")]
    [SerializeField] private float meleeRange = 3f;
    [SerializeField] private float meleeDamageRadius = 2.5f;
    [SerializeField] private int meleeDamage = 1;
    [SerializeField] private float meleeKnockbackForce = 8f;
    [Tooltip("Tiempo de la animación de melee antes de activar el daño.")]
    [SerializeField] private float meleeWindupTime = 0.4f;
    [Tooltip("Duración total de la animación de melee.")]
    [SerializeField] private float meleeTotalTime = 0.8f;
    [SerializeField] private LayerMask meleeTargetLayer;

    // ─── Separación entre Stompers ──────────────────────────────────────
    [Header("Stomper - Separación")]
    [Tooltip("Si está activo, los Stompers se atraviesan entre sí (sin colisión física) y se " +
             "aplica una fuerza de separación suave para que no se amontonen al caminar.")]
    [SerializeField] private bool avoidOtherStompers = true;
    [Tooltip("Distancia a partir de la cual otro Stomper empieza a empujar la separación.")]
    [SerializeField] private float separationRadius = 2.5f;
    [Tooltip("Intensidad máxima de la fuerza de separación sumada a la velocidad de caminar.")]
    [SerializeField] private float separationStrength = 2f;

    // ─── Audio ───────────────────────────────────────────────────────────
    [Header("Stomper - Audio (Opcional)")]
    [Tooltip("Emisor de sonido para efectos. Asignar si se desea audio.")]
    [SerializeField] private SFXEmitter sfxEmitter;

    [Tooltip("Loop de pasos mientras corre (estado de persecución).")]
    [SerializeField] private AudioEventSO runSound;

    [Tooltip("Sonido al despegar en el salto de ataque.")]
    [SerializeField] private AudioEventSO jumpSound;

    [Tooltip("Sonido al aterrizar el stomp.")]
    [SerializeField] private AudioEventSO landSound;

    [Tooltip("Sonido al morir. Se reproduce con AudioSource temporal para sobrevivir a la destrucción del enemigo.")]
    [SerializeField] private AudioEventSO deathSound;

    // ─── Animator ────────────────────────────────────────────────────────
    // El Animator se obtiene automáticamente desde BaseEnemy.Awake (vía GetComponentInChildren)
    // y se accede mediante la propiedad heredada `Anim`. No declarar campo local para evitar shadowing.

    // ─── Registro de Stompers activos ───────────────────────────────────
    /// <summary>
    /// Todos los Stompers vivos en la escena. Se usa para (1) ignorar la colisión física
    /// entre Stompers y (2) calcular la fuerza de separación. Es estática porque el alcance
    /// pedido es solo Stomper↔Stomper: los demás tipos de enemigo no se ven afectados.
    /// </summary>
    private static readonly List<StomperEnemy> ActiveStompers = new List<StomperEnemy>();

    /// <summary>Corutina activa que apaga GroundSlam tras groundSlamEffectDuration. Null si no hay ninguna corriendo.</summary>
    private Coroutine groundSlamDeactivateRoutine;

    // ─── Estados ────────────────────────────────────────────────────────
    private StomperPatrolState patrolState;
    private StomperChaseState chaseState;
    private StomperJumpAttackState jumpAttackState;
    private StomperMeleeSwipeState meleeSwipeState;

    // ─── Estado de ataque aéreo (controla gravedad y knockback) ─────────
    /// <summary>
    /// True mientras el Stomper está ejecutando la parábola del salto.
    /// Mientras sea true: gravedad estándar desactivada (el estado controla Y manualmente)
    /// y knockback no puede interrumpir el ataque (evita perder AoE y animación).
    /// </summary>
    public bool IsAirborneAttacking { get; set; }

    // Refleja el último SetFloat(SpeedHash, ...) real disparado por los
    // estados (Play*Animation), no la velocidad física -- así no se confunde
    // con el empujón de separación entre Stompers ni con ningún otro
    // movimiento que no sea "el Stomper decidió caminar/correr".
    private bool isActivelyMoving;

    /// <summary>
    /// True solo mientras el Stomper está caminando/corriendo activamente
    /// (PlayWalkAnimation/PlayRunAnimation). False durante idle, melee, el
    /// salto de ataque, o al morir. Pensado para VFX que solo deben verse
    /// mientras camina de verdad (ej: humo/polvo de pasos).
    /// </summary>
    public bool IsActivelyMoving => isActivelyMoving;

    // ─── Cooldowns runtime ──────────────────────────────────────────────
    /// <summary>Time.time del último aterrizaje del salto. Inicializado para no bloquear el primer salto.</summary>
    public float LastJumpEndTime { get; private set; }
    /// <summary>Time.time del último ataque completado (salto o melee).</summary>
    public float LastAttackEndTime { get; private set; }

    public void MarkJumpCompleted() => LastJumpEndTime = Time.time;
    public void MarkAttackCompleted() => LastAttackEndTime = Time.time;

    // ─── Animator Hashes ─────────────────────────────────────────
    private static readonly int SpeedHash =
        Animator.StringToHash("Speed");

    private static readonly int MeleeHash =
        Animator.StringToHash("Melee");

    private static readonly int StompStartHash =
        Animator.StringToHash("StompStart");

    private static readonly int StompEndHash =
        Animator.StringToHash("StompEnd");

    // ─── Propiedades de acceso para los estados ─────────────────────────
    public float PatrolRadius => patrolRadius;
    public float PatrolWaitTime => patrolWaitTime;
    public float PatrolSpeed => patrolSpeed;

    public float ChaseSpeed => chaseSpeed;
    public float ChasePathRecalculateInterval => chasePathRecalculateInterval;
    public int ChaseMaxPathFailures => chaseMaxPathFailures;

    public float JumpAttackMinRange => jumpAttackMinRange;
    public float JumpAttackMaxRange => jumpAttackMaxRange;
    public float JumpHeight => jumpHeight;
    public float JumpDuration => jumpDuration;
    public float StompDamageRadius => stompDamageRadius;
    public int StompDamage => stompDamage;
    public float StompKnockbackForce => stompKnockbackForce;
    public LayerMask StompTargetLayer => stompTargetLayer;

    public float JumpTargetSampleRadius => jumpTargetSampleRadius;
    public float JumpRaycastStartHeight => jumpRaycastStartHeight;
    public float JumpRaycastMaxDistance => jumpRaycastMaxDistance;
    public float JumpMaxRiseClamp => jumpMaxRiseClamp;
    public float JumpMaxDropClamp => jumpMaxDropClamp;
    public float LandingSnapStartHeight => landingSnapStartHeight;
    public float LandingSnapMaxDistance => landingSnapMaxDistance;

    public float JumpAttackCooldown => jumpAttackCooldown;
    public float AttackChainCooldown => attackChainCooldown;

    public float MeleeRange => meleeRange;
    public float MeleeDamageRadius => meleeDamageRadius;
    public int MeleeDamage => meleeDamage;
    public float MeleeKnockbackForce => meleeKnockbackForce;
    public float MeleeWindupTime => meleeWindupTime;
    public float MeleeTotalTime => meleeTotalTime;
    public LayerMask MeleeTargetLayer => meleeTargetLayer;

    // ─── Métodos de Animación ────────────────────────────────────
    // Todos usan la propiedad `Anim` heredada de BaseEnemy (auto-asignada en BaseEnemy.Awake).
    // Los triggers se resetean antes de setearse para evitar que queden encolados
    // en re-entradas rápidas del mismo estado (animaciones repetidas no deseadas).

    public void PlayIdleAnimation()
    {
        if (Anim == null) return;
        Anim.SetFloat(SpeedHash, 0f);
        isActivelyMoving = false;
    }

    public void PlayWalkAnimation()
    {
        if (Anim == null) return;
        Anim.SetFloat(SpeedHash, 0.5f);
        isActivelyMoving = true;
    }

    public void PlayRunAnimation()
    {
        if (Anim == null) return;
        Anim.SetFloat(SpeedHash, 1f);
        isActivelyMoving = true;
    }

    public void PlayMeleeAnimation()
    {
        if (Anim == null) return;
        Anim.ResetTrigger(MeleeHash);
        Anim.SetTrigger(MeleeHash);
        isActivelyMoving = false;
    }

    public void PlayStompStartAnimation()
    {
        if (Anim == null) return;
        Anim.ResetTrigger(StompStartHash);
        Anim.SetTrigger(StompStartHash);
        isActivelyMoving = false;
    }

    public void PlayStompEndAnimation()
    {
        if (Anim == null) return;
        Anim.ResetTrigger(StompEndHash);
        Anim.SetTrigger(StompEndHash);
    }

    // ─── Métodos de Audio ────────────────────────────────────────
    // Los estados llaman a estos métodos; los AudioEventSO y el SFXEmitter
    // viven en el enemigo para mantener la configuración centralizada.

    /// <summary>Inicia el loop de pasos de carrera. Llamado al entrar a Chase.</summary>
    public void StartRunSound()
    {
        if (sfxEmitter != null && runSound != null)
            sfxEmitter.PlayLoop(runSound);
    }

    /// <summary>Detiene el loop de carrera. Llamado al salir de Chase y al morir.</summary>
    public void StopRunSound()
    {
        if (sfxEmitter != null)
            sfxEmitter.StopLoop();
    }

    /// <summary>Sonido one-shot al despegar en el salto de ataque.</summary>
    public void PlayJumpSound()
    {
        if (sfxEmitter != null && jumpSound != null)
            sfxEmitter.Play(jumpSound);
    }

    /// <summary>Sonido one-shot al aterrizar el stomp.</summary>
    public void PlayLandSound()
    {
        if (sfxEmitter != null && landSound != null)
            sfxEmitter.Play(landSound);
    }

    /// <summary>VFX de un solo disparo al aterrizar el stomp (ej: GroundSlam, levanta piedras). Llamar junto a PlayLandSound().</summary>
    public void PlayGroundSlamEffect()
    {
        if (groundSlamEffect == null)
            return;

        // Empieza inactivo en la jerarquía; los ParticleSystem hijos no reproducen
        // nada mientras el GameObject esté desactivado, así que lo activamos primero.
        groundSlamEffect.SetActive(true);

        // GroundSlam es un contenedor con varios ParticleSystem hijos (Heat, Rocks,
        // Dust en vez de un único VisualEffect), así que hay que reproducirlos todos.
        ParticleSystem[] particleSystems = groundSlamEffect.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            particleSystems[i].Play();
        }

        // Reiniciar el temporizador de apagado si ya había uno corriendo (ej: el
        // Stomper vuelve a aterrizar antes de que se apagara el anterior stomp).
        if (groundSlamDeactivateRoutine != null)
            StopCoroutine(groundSlamDeactivateRoutine);

        groundSlamDeactivateRoutine = StartCoroutine(DeactivateGroundSlamAfterDelay());
    }

    private IEnumerator DeactivateGroundSlamAfterDelay()
    {
        yield return new WaitForSeconds(groundSlamEffectDuration);

        if (groundSlamEffect != null)
            groundSlamEffect.SetActive(false);

        groundSlamDeactivateRoutine = null;
    }

    // ─── Acceso a estados para transiciones ─────────────────────────────
    public StomperPatrolState PatrolState => patrolState;
    public StomperChaseState ChaseState => chaseState;
    public StomperJumpAttackState JumpAttackState => jumpAttackState;
    public StomperMeleeSwipeState MeleeSwipeState => meleeSwipeState;

    protected override void Awake()
    {
        base.Awake();

        // Inicializar los timers de cooldown de manera que el primer salto/ataque
        // no esté bloqueado al spawnear.
        LastJumpEndTime = -jumpAttackCooldown;
        LastAttackEndTime = -attackChainCooldown;
    }

    protected override void InitializeStates()
    {
        patrolState = new StomperPatrolState();
        chaseState = new StomperChaseState();
        jumpAttackState = new StomperJumpAttackState();
        meleeSwipeState = new StomperMeleeSwipeState();

        StateMachine.Initialize(patrolState);
    }

    // ─── Separación / colisión entre Stompers ───────────────────────────

    protected override void OnEnable()
    {
        base.OnEnable();

        // Ignorar la colisión física con todos los Stompers ya activos para que se atraviesen
        // sin empujarse. Physics.IgnoreCollision es simétrico, así que basta con setearlo en
        // una dirección. Después, registrarse para que los próximos Stompers también lo hagan.
        Collider myCollider = MainCollider;
        if (myCollider != null)
        {
            for (int i = 0; i < ActiveStompers.Count; i++)
            {
                StomperEnemy other = ActiveStompers[i];
                if (other == null) continue;

                Collider otherCollider = other.MainCollider;
                if (otherCollider != null)
                    Physics.IgnoreCollision(myCollider, otherCollider, true);
            }
        }

        if (!ActiveStompers.Contains(this))
            ActiveStompers.Add(this);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        ActiveStompers.Remove(this);
    }

    /// <summary>
    /// Fuerza de separación horizontal (estilo boids) para que este Stomper no se amontone
    /// con otros Stompers cercanos mientras camina. Solo actúa en el suelo y fuera del salto
    /// de ataque; el salto controla su propia trayectoria.
    /// </summary>
    protected override Vector3 GetMovementSteering()
    {
        if (!avoidOtherStompers || IsAirborneAttacking || !IsGrounded)
            return Vector3.zero;

        Vector3 separation = Vector3.zero;
        Vector3 myPosition = transform.position;
        float radiusSqr = separationRadius * separationRadius;

        for (int i = 0; i < ActiveStompers.Count; i++)
        {
            StomperEnemy other = ActiveStompers[i];
            if (other == null || other == this)
                continue;

            Vector3 offset = myPosition - other.transform.position;
            offset.y = 0f;

            float distanceSqr = offset.sqrMagnitude;
            if (distanceSqr > radiusSqr || distanceSqr < 0.0001f)
                continue;

            float distance = Mathf.Sqrt(distanceSqr);
            // Peso lineal: cuanto más cerca está el otro Stomper, más fuerte el empuje.
            separation += (offset / distance) * (1f - distance / separationRadius);
        }

        // Acotar la magnitud para que, por muchos vecinos que se acumulen, la separación
        // nunca domine al movimiento de caminar.
        return Vector3.ClampMagnitude(separation, 1f) * separationStrength;
    }

    // ─── Hooks de BaseEnemy ─────────────────────────────────────────────

    /// <summary>
    /// Durante el salto AoE, la gravedad estándar se desactiva: el estado controla
    /// la posición vertical manualmente vía la parábola.
    /// </summary>
    protected override bool ShouldApplyGravity() => !IsAirborneAttacking;

    /// <summary>
    /// El salto AoE es un ataque telegrafiado ininterrumpible: si el jugador pega un golpe
    /// mid-parábola, el knockback se ignora para no perder ni el daño ni la animación.
    /// </summary>
    protected override bool CanBeKnockedBackInCurrentState() => !IsAirborneAttacking;

    /// <summary>
    /// Limpia los triggers encolados del Animator para que no se disparen durante el dissolve.
    /// </summary>
    protected override void HandleDeath()
    {
        if (Anim != null)
        {
            Anim.ResetTrigger(MeleeHash);
            Anim.ResetTrigger(StompStartHash);
            Anim.ResetTrigger(StompEndHash);
            Anim.SetFloat(SpeedHash, 0f);
        }

        isActivelyMoving = false;

        // Limpiar el flag aéreo: si muere mid-salto, queremos que la gravedad pueda actuar
        // sobre el cadáver y que el knockback (si aún se procesa) no quede bloqueado.
        IsAirborneAttacking = false;

        // Audio de muerte: cortar el loop de carrera y reproducir el sonido con un
        // AudioSource temporal (PlayAtPoint), que sobrevive a la destrucción del enemigo
        // al final de la secuencia de dissolve.
        StopRunSound();
        if (deathSound != null)
            deathSound.PlayAtPoint(transform.position);

        base.HandleDeath();
    }

    public override void TransitionToChaseState()
    {
        StateMachine.ChangeState(chaseState);
    }

    public override void TransitionToPatrolState()
    {
        StateMachine.ChangeState(patrolState);
    }

#if UNITY_EDITOR
    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();

        // Rango de melee
        Gizmos.color = new Color(1f, 0f, 0f, 0.3f);
        Gizmos.DrawWireSphere(transform.position, meleeRange);

        // Rango mínimo de salto
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.2f);
        Gizmos.DrawWireSphere(transform.position, jumpAttackMinRange);

        // Rango máximo de salto
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.1f);
        Gizmos.DrawWireSphere(transform.position, jumpAttackMaxRange);

        // Radio de daño del stomp
        Gizmos.color = new Color(1f, 0f, 0f, 0.15f);
        Gizmos.DrawWireSphere(transform.position, stompDamageRadius);
    }
#endif
}