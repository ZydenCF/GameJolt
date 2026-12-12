using System;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Clase base abstracta para todos los enemigos.
/// Provee: movimiento por Rigidbody, pathfinding por NavMesh (solo cálculo de rutas),
/// detección de suelo, máquina de estados, y utilidades compartidas.
/// Cada enemigo concreto define sus estados y comportamientos específicos.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public abstract class BaseEnemy : MonoBehaviour, IKnockbackable
{
    // ─── Configuración de movimiento ────────────────────────────────────
    [Header("Movimiento")]
    [SerializeField] private float moveSpeed = 3.5f;
    [SerializeField] private float rotationSpeed = 10f;
    [SerializeField] private float gravity = -20f;

    // ─── Configuración de detección de suelo ────────────────────────────
    [Header("Detección de suelo")]
    [SerializeField] private float groundCheckRadius = 0.3f;
    [SerializeField] private float groundCheckDistance = 0.2f;
    [SerializeField] private Vector3 groundCheckOffset = new Vector3(0f, 0.5f, 0f);
    [SerializeField] private LayerMask groundLayer;

    // ─── Configuración de Rigidbody ─────────────────────────────────────
    [Header("Rigidbody")]
    [Tooltip("Modo de detección de colisiones. ContinuousDynamic evita tunneling en estados de alta velocidad (saltos, embestidas).")]
    [SerializeField] private CollisionDetectionMode collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
    [Tooltip("Interpolación del Rigidbody. Interpolate suaviza el render entre FixedUpdates.")]
    [SerializeField] private RigidbodyInterpolation rigidbodyInterpolation = RigidbodyInterpolation.Interpolate;

    // ─── Configuración de pathfinding ───────────────────────────────────
    [Header("Pathfinding")]
    [SerializeField] private float pathRecalculateInterval = 0.5f;
    [SerializeField] private float waypointReachThreshold = 0.5f;

    // ─── Configuración de detección del jugador ─────────────────────────
    [Header("Detección del jugador")]
    [SerializeField] private float playerDetectionRange = 15f;

    // ─── Configuración de knockback ──────────────────────────────────────
    [Header("Knockback")]
    [Tooltip("Resistencia al knockback del jugador. 0 = sin resistencia, 1 = inmune.")]
    [SerializeField, Range(0f, 1f)] private float knockbackResistance = 0f;
    [Tooltip("Duración del estado de knockback en segundos.")]
    [SerializeField] private float knockbackDuration = 0.4f;

    // ─── Componentes cacheados ──────────────────────────────────────────
    private Rigidbody rb;
    private Animator animator;
    private EnemyHealth enemyHealth;
    private EnemyStateMachine stateMachine;
    private EnemyDeathDissolve deathDissolve;
    private Collider mainCollider;

    // ─── Estado de muerte ────────────────────────────────────────────────
    // Bloquea la state machine y movimiento durante la secuencia de muerte
    private bool isDying;

    // ─── Estado de knockback (compartido, instanciado en BaseEnemy) ──────
    private EnemyKnockbackState knockbackState;

    // ─── Pathfinding ────────────────────────────────────────────────────
    private NavMeshPath navMeshPath;
    private Vector3[] pathCorners = new Vector3[32]; // Buffer para evitar allocations
    private int pathCornersCount;
    private int currentPathIndex;
    private float pathRecalculateTimer;

    // ─── Estado de suelo ────────────────────────────────────────────────
    private bool isGrounded;
    private RaycastHit[] groundHits = new RaycastHit[1]; // Buffer NonAlloc

    // ─── Propiedades públicas de solo lectura ────────────────────────────
    public float MoveSpeed => moveSpeed;
    public float RotationSpeed => rotationSpeed;
    public float Gravity => gravity;
    public float PlayerDetectionRange => playerDetectionRange;
    public bool IsGrounded => isGrounded;
    public Rigidbody Rb => rb;
    public Animator Anim => animator;
    public EnemyHealth Health => enemyHealth;
    public EnemyStateMachine StateMachine => stateMachine;
    public LayerMask GroundLayer => groundLayer;

    /// <summary>Collider físico principal del enemigo (raíz), cacheado en Awake.</summary>
    public Collider MainCollider => mainCollider;

    /// <summary>
    /// Referencia al jugador obtenida dinámicamente desde GameManager.
    /// Puede ser null en escenas sin jugador.
    /// </summary>
    public Transform PlayerTransform =>
        GameManager.Instance != null ? GameManager.Instance.PlayerTransform : null;

    // ─── Eventos ────────────────────────────────────────────────────────
    /// <summary>Se dispara cuando el enemigo aterriza en el suelo.</summary>
    public event Action OnLanded;

    // ─── Estado del juego ────────────────────────────────────────────────
    // Cacheado para evitar leer el singleton cada frame en Update/FixedUpdate
    private bool isGameplayActive = true;

    // ═══════════════════════════════════════════════════════════════════
    // CICLO DE VIDA
    // ═══════════════════════════════════════════════════════════════════

    protected virtual void Awake()
    {
        rb = GetComponent<Rigidbody>();
        animator = GetComponentInChildren<Animator>();
        if (animator == null)
            Debug.LogWarning($"[BaseEnemy:{name}] No se encontró Animator en los hijos. Las animaciones se omitirán.", this);
        enemyHealth = GetComponent<EnemyHealth>();
        deathDissolve = GetComponent<EnemyDeathDissolve>();
        mainCollider = GetComponent<Collider>();

        // Configurar Rigidbody para control manual
        rb.useGravity = false;
        rb.constraints = RigidbodyConstraints.FreezeRotation;
        rb.collisionDetectionMode = collisionDetectionMode;
        rb.interpolation = rigidbodyInterpolation;

        navMeshPath = new NavMeshPath();
        stateMachine = new EnemyStateMachine(this);
        knockbackState = new EnemyKnockbackState();
    }

    protected virtual void Start()
    {
        // La referencia al jugador se obtiene dinámicamente desde GameManager.
        // PlayerTransform puede ser null en escenas sin jugador (menú, carga).
        // Los métodos de utilidad ya manejan este caso con null checks.

        // Cada enemigo concreto inicializa sus estados
        InitializeStates();
    }

    protected virtual void Update()
    {
        // No ejecutar lógica de estados fuera de gameplay (ej: durante tutoriales)
        // ni durante la secuencia de muerte
        if (!isGameplayActive || isDying)
            return;

        stateMachine.Update();
    }

    protected virtual void FixedUpdate()
    {
        // Durante la muerte, EnemyDeathDissolve maneja el movimiento manualmente.
        // No aplicar gravedad ni ground check para no interferir con la parábola.
        if (isDying)
            return;

        // Fuera de gameplay (tutoriales, pausas): congelar la física por completo.
        // Sin esto, ApplyGravity acumularía velocidad vertical y el motor de física
        // seguiría desplazando enemigos aéreos (ej: Stomper mid-salto), corrompiendo trayectorias.
        if (!isGameplayActive)
        {
            rb.linearVelocity = Vector3.zero;
            return;
        }

        UpdateGroundCheck();

        if (ShouldApplyGravity())
            ApplyGravity();

        stateMachine.FixedUpdate();
    }

    protected virtual void OnEnable()
    {
        if (enemyHealth != null)
            enemyHealth.OnDied += HandleDeath;

        GameManager.OnGameStateChanged += HandleGameStateChanged;

        // Sincronizar con el estado actual al activarse (cubre reactivaciones en mitad de tuto)
        if (GameManager.Instance != null)
            isGameplayActive = GameManager.Instance.CurrentGameState == GameManager.GameState.Gameplay;
    }

    protected virtual void OnDisable()
    {
        if (enemyHealth != null)
            enemyHealth.OnDied -= HandleDeath;

        GameManager.OnGameStateChanged -= HandleGameStateChanged;
    }

    // ═══════════════════════════════════════════════════════════════════
    // MÉTODOS ABSTRACTOS - Cada enemigo concreto debe implementar
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Inicializa y registra los estados del enemigo.
    /// Se llama en Start() después de obtener la referencia al jugador.
    /// </summary>
    protected abstract void InitializeStates();

    /// <summary>
    /// Lógica de muerte común para todos los enemigos.
    /// Orquesta: parar movimiento, deshabilitar collider, lanzar la secuencia de dissolve,
    /// y destruir el GameObject al completarse.
    /// Las clases derivadas pueden hacer override para añadir lógica extra (loot, sonido específico),
    /// llamando a base.HandleDeath() al inicio o al final según convenga.
    /// </summary>
    protected virtual void HandleDeath()
    {
        if (isDying)
            return;

        // Dar al estado actual la oportunidad de limpiar sus efectos (triggers encolados,
        // corrutinas, flags de ataque) antes de morir. BaseEnemy.HandleDeath no transiciona
        // de estado, así que sin esto el Exit del estado activo nunca corre durante la muerte.
        // Se envuelve en try/catch para que un Exit defectuoso no bloquee la secuencia de muerte.
        try
        {
            stateMachine.CurrentState?.Exit(this);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[BaseEnemy:{name}] Excepción en Exit del estado durante la muerte: {e.Message}", this);
        }

        isDying = true;

        // Parar movimiento físico
        StopHorizontalMovement();
        rb.linearVelocity = Vector3.zero;
        rb.isKinematic = true;

        // Deshabilitar collider para no chocar con el jugador ni recibir más hits
        if (mainCollider != null)
            mainCollider.enabled = false;

        // Si no hay componente de dissolve, destruir inmediatamente (fallback)
        if (deathDissolve == null)
        {
            Debug.LogWarning($"[BaseEnemy:{name}] No tiene EnemyDeathDissolve. Destruyendo inmediatamente.");
            Destroy(gameObject);
            return;
        }

        // Suscribirse al fin del dissolve para destruir
        deathDissolve.OnDissolveCompleted += HandleDissolveCompleted;

        // Lanzar la secuencia usando la dirección del último golpe
        Vector3 hitDirection = enemyHealth.LastDamageInfo.HitDirection;
        deathDissolve.StartDeathSequence(hitDirection);
    }

    /// <summary>
    /// Callback al completar el dissolve. Limpia la suscripción y destruye el GameObject.
    /// </summary>
    private void HandleDissolveCompleted()
    {
        if (deathDissolve != null)
            deathDissolve.OnDissolveCompleted -= HandleDissolveCompleted;

        Destroy(gameObject);
    }

    /// <summary>
    /// Transiciona al estado de persecución específico del enemigo concreto.
    /// Llamado por EnemyKnockbackState al recuperarse con el jugador en rango.
    /// </summary>
    public abstract void TransitionToChaseState();

    /// <summary>
    /// Transiciona al estado de patrulla específico del enemigo concreto.
    /// Llamado por EnemyKnockbackState al recuperarse con el jugador fuera de rango.
    /// </summary>
    public abstract void TransitionToPatrolState();

    // ═══════════════════════════════════════════════════════════════════
    // ESTADO DEL JUEGO
    // ═══════════════════════════════════════════════════════════════════

    private void HandleGameStateChanged(GameManager.GameState previousState, GameManager.GameState newState)
    {
        isGameplayActive = newState == GameManager.GameState.Gameplay;
    }

    // ═══════════════════════════════════════════════════════════════════
    // KNOCKBACK - Implementación de IKnockbackable
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Aplica knockback al enemigo respetando su resistencia configurada.
    /// Interrumpe el estado actual y entra en EnemyKnockbackState.
    /// No se aplica si el enemigo está muerto, o si el estado actual lo declara
    /// ininterrumpible vía <see cref="CanBeKnockedBackInCurrentState"/>.
    /// </summary>
    public void ApplyKnockback(Vector3 direction, float force)
    {
        if (!enemyHealth.IsAlive)
            return;

        // El estado actual puede declararse inmune (ej: Stomper mid-salto),
        // así no se aborta la animación/AoE de un ataque telegrafiado.
        if (!CanBeKnockedBackInCurrentState())
            return;

        // Calcular fuerza real aplicando la resistencia (0 = sin resistencia, 1 = inmune)
        float effectiveForce = force * (1f - knockbackResistance);

        // Si la fuerza efectiva es insignificante, no interrumpir la state machine
        if (effectiveForce < 0.1f)
            return;

        knockbackState.Setup(direction, effectiveForce, knockbackDuration);
        stateMachine.ChangeState(knockbackState);
    }

    /// <summary>
    /// Hook para que las subclases declaren que su estado actual no puede ser interrumpido
    /// por knockback (ej: Stomper durante un salto AoE telegrafiado).
    /// Por defecto retorna true (siempre interrumpible).
    /// </summary>
    protected virtual bool CanBeKnockedBackInCurrentState() => true;

    /// <summary>
    /// Hook para que las subclases desactiven la gravedad estándar cuando un estado
    /// controla la trayectoria vertical manualmente (ej: Stomper durante la parábola del salto).
    /// Por defecto retorna true.
    /// </summary>
    protected virtual bool ShouldApplyGravity() => true;

    // ═══════════════════════════════════════════════════════════════════
    // DETECCIÓN DE SUELO
    // ═══════════════════════════════════════════════════════════════════

    protected virtual void UpdateGroundCheck()
    {
        bool wasGrounded = isGrounded;

        Vector3 origin = transform.position + groundCheckOffset;
        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            groundCheckRadius,
            Vector3.down,
            groundHits,
            groundCheckDistance,
            groundLayer,
            QueryTriggerInteraction.Ignore
        );

        isGrounded = hitCount > 0;

        // Detectar aterrizaje
        if (!wasGrounded && isGrounded)
            OnLanded?.Invoke();
    }

    // ═══════════════════════════════════════════════════════════════════
    // GRAVEDAD
    // ═══════════════════════════════════════════════════════════════════

    protected virtual void ApplyGravity()
    {
        if (!isGrounded)
        {
            Vector3 velocity = rb.linearVelocity;
            velocity.y += gravity * Time.fixedDeltaTime;
            rb.linearVelocity = velocity;
        }
        else
        {
            // Mantener una pequeña velocidad negativa para pegarse al suelo
            if (rb.linearVelocity.y < 0f)
            {
                Vector3 velocity = rb.linearVelocity;
                velocity.y = -0.5f;
                rb.linearVelocity = velocity;
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════
    // MOVIMIENTO - Para ser usado por los estados
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Mueve al enemigo hacia una posición objetivo a la velocidad dada.
    /// Solo afecta los ejes XZ, preservando la velocidad Y (gravedad).
    /// </summary>
    public void MoveTowards(Vector3 targetPosition, float speed)
    {
        Vector3 direction = targetPosition - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.01f)
            return;

        direction.Normalize();

        // El movimiento base se combina con un ajuste de steering opcional (ej: fuerza de
        // separación entre enemigos del mismo tipo). Por defecto el hook devuelve Vector3.zero
        // y no altera el comportamiento de ningún enemigo.
        Vector3 horizontal = direction * speed + GetMovementSteering();

        Vector3 velocity = rb.linearVelocity;
        velocity.x = horizontal.x;
        velocity.z = horizontal.z;
        rb.linearVelocity = velocity;
    }

    /// <summary>
    /// Hook para que las subclases añadan un ajuste de steering horizontal al movimiento
    /// (ej: una fuerza de separación para no amontonarse con otros enemigos del mismo tipo).
    /// Debe devolver un vector en el plano XZ; la componente Y se ignora.
    /// Por defecto devuelve Vector3.zero (sin efecto sobre el movimiento).
    /// </summary>
    protected virtual Vector3 GetMovementSteering() => Vector3.zero;

    /// <summary>
    /// Detiene el movimiento horizontal del enemigo, preservando la velocidad Y.
    /// </summary>
    public void StopHorizontalMovement()
    {
        Vector3 velocity = rb.linearVelocity;
        velocity.x = 0f;
        velocity.z = 0f;
        rb.linearVelocity = velocity;
    }

    /// <summary>
    /// Rota al enemigo suavemente hacia la dirección objetivo.
    /// Solo rota en el eje Y.
    /// </summary>
    public void RotateTowards(Vector3 targetPosition, float speed)
    {
        Vector3 direction = targetPosition - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.01f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, speed * Time.deltaTime);
    }

    // ═══════════════════════════════════════════════════════════════════
    // PATHFINDING - NavMesh solo para cálculo de rutas
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Calcula una ruta desde la posición actual hacia el destino usando NavMesh.
    /// Retorna true si se encontró una ruta válida.
    /// </summary>
    public bool CalculatePathTo(Vector3 destination)
    {
        // Encontrar el punto más cercano en el NavMesh para origen y destino
        NavMeshHit startHit;
        NavMeshHit endHit;

        if (!NavMesh.SamplePosition(transform.position, out startHit, 2f, NavMesh.AllAreas))
            return false;

        if (!NavMesh.SamplePosition(destination, out endHit, 2f, NavMesh.AllAreas))
            return false;

        bool pathFound = NavMesh.CalculatePath(startHit.position, endHit.position, NavMesh.AllAreas, navMeshPath);

        if (pathFound && navMeshPath.status != NavMeshPathStatus.PathInvalid)
        {
            pathCornersCount = navMeshPath.GetCornersNonAlloc(pathCorners);
            currentPathIndex = 1; // Saltar el primer punto (posición actual)
            return pathCornersCount > 1;
        }

        return false;
    }

    /// <summary>
    /// Sigue la ruta calculada moviéndose hacia el siguiente waypoint.
    /// Retorna true si llegó al destino final.
    /// </summary>
    public bool FollowPath(float speed)
    {
        if (currentPathIndex >= pathCornersCount)
            return true;

        Vector3 targetWaypoint = pathCorners[currentPathIndex];

        MoveTowards(targetWaypoint, speed);
        RotateTowards(targetWaypoint, rotationSpeed);

        // Verificar si llegamos al waypoint actual (solo XZ)
        float distanceToWaypoint = Vector3.Distance(
            new Vector3(transform.position.x, 0f, transform.position.z),
            new Vector3(targetWaypoint.x, 0f, targetWaypoint.z)
        );

        if (distanceToWaypoint <= waypointReachThreshold)
        {
            currentPathIndex++;

            if (currentPathIndex >= pathCornersCount)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Genera un punto aleatorio válido en el NavMesh dentro del radio especificado.
    /// Retorna true si encontró un punto válido.
    /// </summary>
    public bool GetRandomNavMeshPoint(float radius, out Vector3 result)
    {
        for (int i = 0; i < 10; i++) // Intentos máximos para encontrar punto válido
        {
            Vector3 randomDirection = UnityEngine.Random.insideUnitSphere * radius;
            randomDirection += transform.position;

            NavMeshHit hit;
            if (NavMesh.SamplePosition(randomDirection, out hit, radius, NavMesh.AllAreas))
            {
                result = hit.position;
                return true;
            }
        }

        result = Vector3.zero;
        return false;
    }

    /// <summary>
    /// Busca el suelo bajo un punto XZ mediante un raycast vertical descendente.
    /// Útil para validar destinos de salto (ej: Stomper) y evitar aterrizajes en el aire.
    /// </summary>
    /// <param name="xzPoint">Punto cuyo XZ se usa como objetivo (Y ignorado).</param>
    /// <param name="startHeightAboveXZ">Altura sobre xzPoint desde la que se inicia el raycast.</param>
    /// <param name="maxDistance">Distancia máxima del raycast hacia abajo.</param>
    /// <param name="groundPoint">Punto de impacto si se encontró suelo.</param>
    /// <returns>true si se encontró suelo dentro del rango.</returns>
    public bool TryFindGroundUnder(Vector3 xzPoint, float startHeightAboveXZ, float maxDistance, out Vector3 groundPoint)
    {
        Vector3 origin = new Vector3(xzPoint.x, xzPoint.y + startHeightAboveXZ, xzPoint.z);

        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, maxDistance, groundLayer, QueryTriggerInteraction.Ignore))
        {
            groundPoint = hit.point;
            return true;
        }

        groundPoint = Vector3.zero;
        return false;
    }

    /// <summary>
    /// Verifica si el destino del path actual sigue siendo alcanzable.
    /// Útil para persecuciones donde el jugador se mueve.
    /// </summary>
    public bool CanReachPosition(Vector3 position)
    {
        NavMeshHit hit;
        if (!NavMesh.SamplePosition(position, out hit, 2f, NavMesh.AllAreas))
            return false;

        NavMeshPath tempPath = new NavMeshPath();
        NavMeshHit startHit;

        if (!NavMesh.SamplePosition(transform.position, out startHit, 2f, NavMesh.AllAreas))
            return false;

        NavMesh.CalculatePath(startHit.position, hit.position, NavMesh.AllAreas, tempPath);
        return tempPath.status == NavMeshPathStatus.PathComplete;
    }

    // ═══════════════════════════════════════════════════════════════════
    // UTILIDADES - Para ser usadas por los estados
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Retorna la distancia horizontal al jugador (ignora Y).
    /// Retorna float.MaxValue si no hay referencia al jugador.
    /// </summary>
    public float GetDistanceToPlayer()
    {
        Transform player = PlayerTransform;
        if (player == null)
            return float.MaxValue;

        Vector3 enemyPos = new Vector3(transform.position.x, 0f, transform.position.z);
        Vector3 playerPos = new Vector3(player.position.x, 0f, player.position.z);
        return Vector3.Distance(enemyPos, playerPos);
    }

    /// <summary>
    /// Retorna la dirección horizontal normalizada hacia el jugador.
    /// Retorna Vector3.zero si no hay referencia al jugador.
    /// </summary>
    public Vector3 GetDirectionToPlayer()
    {
        Transform player = PlayerTransform;
        if (player == null)
            return Vector3.zero;

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;
        return direction.normalized;
    }

    /// <summary>
    /// Verifica si el jugador está dentro del rango de detección.
    /// </summary>
    public bool IsPlayerInDetectionRange()
    {
        return GetDistanceToPlayer() <= playerDetectionRange;
    }

    /// <summary>
    /// Aplica daño al jugador si el target implementa IDamageable.
    /// El knockback NO se aplica aquí directamente: viaja por el pipeline canónico
    /// (PlayerHealth.OnDamaged → PlayerMotor.HandleDamage → ApplyKnockback) usando el
    /// flag DamageInfo.ApplyKnockback. Esto evita el doble-knockback y respeta los i-frames
    /// (si TakeDamage rechaza el daño por invulnerabilidad, OnDamaged no se dispara y no hay empuje).
    /// </summary>
    public void DealDamageToPlayer(DamageInfo damageInfo)
    {
        Transform player = PlayerTransform;
        if (player == null)
            return;

        IDamageable damageable = player.GetComponent<IDamageable>();
        if (damageable != null && damageable.IsAlive)
        {
            damageable.TakeDamage(damageInfo);
        }
    }

#if UNITY_EDITOR
    // ═══════════════════════════════════════════════════════════════════
    // DEBUG - Visualización en el editor
    // ═══════════════════════════════════════════════════════════════════

    protected virtual void OnDrawGizmosSelected()
    {
        // Rango de detección del jugador
        Gizmos.color = new Color(1f, 1f, 0f, 0.2f);
        Gizmos.DrawWireSphere(transform.position, playerDetectionRange);

        // Ground check
        Gizmos.color = isGrounded ? Color.green : Color.red;
        Vector3 groundCheckOrigin = transform.position + groundCheckOffset;
        Gizmos.DrawWireSphere(groundCheckOrigin + Vector3.down * groundCheckDistance, groundCheckRadius);

        // Ruta de pathfinding actual
        if (pathCornersCount > 1)
        {
            Gizmos.color = Color.cyan;
            for (int i = 0; i < pathCornersCount - 1; i++)
            {
                Gizmos.DrawLine(pathCorners[i], pathCorners[i + 1]);
                Gizmos.DrawWireSphere(pathCorners[i], 0.15f);
            }
            Gizmos.DrawWireSphere(pathCorners[pathCornersCount - 1], 0.15f);
        }
    }
#endif
}