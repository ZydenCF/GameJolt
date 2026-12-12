using System;
using UnityEngine;

/// <summary>
/// Enemigo Apallimay: permanece inmóvil en su punto de spawn.
/// Al detectar al jugador en su rango, entra en cámara lenta y activa
/// el modo telekinesis del jugador para que lo agarre antes de llegar.
/// Si el jugador lo agarra → comportamiento normal de IGrabbable (muere al impactar).
/// Si no lo agarra a tiempo → se inserta en el hold del jugador sin consumir magia,
/// bloquea el modo telekinesis y obliga al jugador a spamear un botón para recuperarlo.
/// Muere al colisionar con cualquier cosa después de ser lanzado (excepto el jugador).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(Collider))]
[RequireComponent(typeof(EnemyHealth))]
public class ApallimayEnemy : MonoBehaviour, IGrabbable, IDamageable, ICustomHoldSettings
{
    // ─── Configuración de detección ──────────────────────────────────────
    [Header("Detección")]
    [Tooltip("Radio de detección del jugador para activar el ataque.")]
    [SerializeField] private float detectionRange = 12f;

    [Tooltip("Layer del jugador para detección.")]
    [SerializeField] private LayerMask playerLayer;

    [Tooltip("VFX (Detection Ring) que señala el rango de ataque, ya colocado como hijo de este enemigo. Visible mientras está en Idle; se desactiva apenas salta a atacar.")]
    [SerializeField] private GameObject detectionRingEffect;

    // ─── Configuración de vuelo parabólico ───────────────────────────────
    [Header("Vuelo hacia el jugador")]
    [Tooltip("Altura máxima de la curva parabólica durante el vuelo.")]
    [SerializeField] private float parabolaHeight = 4f;

    [Tooltip("Duración total del vuelo desde spawn hasta hold point.")]
    [SerializeField] private float flightDuration = 1.5f;

    [Tooltip("Distancia al hold point en la que se considera que el jugador no lo agarró a tiempo.")]
    [SerializeField] private float captureRange = 2f;

    // ─── Configuración de hold personalizado ──────────────────────────────
    [Header("Hold personalizado")]
    [Tooltip("Multiplicador de escala propio mientras está en hold, en vez del genérico de TelekinesisSystem. Apallimay es más grande que el resto de los objetos agarrables; con un valor menos agresivo se sigue viendo grande y da la sensación de que hace pesado al jugador.")]
    [SerializeField] private float holdScaleMultiplier = 0.4f;

    // ─── Configuración de cámara lenta ───────────────────────────────────
    [Header("Cámara lenta")]
    [Tooltip("Si está activo, usa el efecto de cámara lenta al detectar al jugador.")]
    [SerializeField] private bool useSlowMotion = true;

    [Tooltip("Escala de tiempo durante el efecto de cámara lenta (0-1).")]
    [SerializeField, Range(0.1f, 0.9f)] private float slowMotionScale = 0.4f;

    [Tooltip("Duración del efecto de cámara lenta en segundos de tiempo real.")]
    [SerializeField] private float slowMotionDuration = 1.5f;

    // ─── Configuración de hold forzado ───────────────────────────────────
    [Header("Hold forzado (ataque exitoso)")]
    [Tooltip("Referencia al MashProgressBar del UI para que el jugador recupere el telekinesis.")]
    [SerializeField] private MashProgressBar mashProgressBar;

    // ─── Audio (Opcional) ──────────────────────────────────────────────────
    [Header("Audio (Opcional)")]
    [Tooltip("Emisor de sonido para efectos. Asignar si se desea audio.")]
    [SerializeField] private SFXEmitter sfxEmitter;

    [Tooltip("Loop de llanto de niño mientras está inactivo (idle).")]
    [SerializeField] private AudioEventSO idleSound;

    [Tooltip("Sonido de ataque al subirse/adherirse al jugador.")]
    [SerializeField] private AudioEventSO attackSound;

    [Tooltip("Sonido al morir. AudioSource temporal para sobrevivir a la desactivación.")]
    [SerializeField] private AudioEventSO deathSound;

    // ─── Eventos ─────────────────────────────────────────────────────────
    /// <summary>Se dispara cuando el Apallimay es lanzado y debe morir al impactar.</summary>
    public event Action OnLaunched;

    // ─── Referencias cacheadas ────────────────────────────────────────────
    private Rigidbody rb;
    private Collider col;
    private EnemyHealth enemyHealth;
    private TelekinesisSystem telekinesisSystem;
    private PlayerController playerController;
    private InputManager inputManager;

    // ─── Estado de IGrabbable ─────────────────────────────────────────────
    private Vector3 originalScale;
    private bool isGrabbed;

    // ─── Estado interno ───────────────────────────────────────────────────
    private ApallimayState currentState = ApallimayState.Idle;

    // Ver ICustomHoldSettings.UseAlternateHoldPoint. Se decide en OnGrab()
    // (según si currentState ya es AttachedToPlayer, es decir, si el agarre
    // vino de un ataque exitoso vs uno manual del jugador) y se puede
    // desactivar más tarde en HandleMashCompleted().
    private bool useHeadHoldPoint;

    // Vuelo parabólico
    private Vector3 flightOrigin;
    private float flightTimer;

    // Cámara lenta
    private float slowMotionTimer;

    // Hold forzado
    private bool isForceHeld;

    // Buffer pre-allocado para detección sin GC
    private readonly Collider[] detectionBuffer = new Collider[1];

    // ─── Estado del juego ─────────────────────────────────────────────────
    private bool isGameplayActive = true;

    // ─── Enum de estados ──────────────────────────────────────────────────
    private enum ApallimayState
    {
        Idle,           // Quieto en su punto, esperando
        Launching,      // Volando en parábola hacia el hold del jugador
        HeldByPlayer,   // El jugador lo agarró voluntariamente
        AttachedToPlayer, // Ataque exitoso — en hold forzado sin magia
        Dead
    }

    // ─── Propiedades de IGrabbable ────────────────────────────────────────
    public bool IsGrabbed => isGrabbed;
    public Transform Transform => transform;
    public Rigidbody Rigidbody => rb;
    public Vector3 OriginalScale => originalScale;

    // ─── Propiedades de ICustomHoldSettings ────────────────────────────────
    // Apallimay pide su propia escala de hold (más grande que el genérico) y
    // el hold point alternativo (cabeza del jugador en vez de la mano) --
    // pero SOLO mientras está atacando/atado por el mash. Si el jugador lo
    // agarra manualmente, o rompe su control completando el mash, usa la
    // mano genérica (ver OnGrab y HandleMashCompleted).
    public float? HoldScaleMultiplierOverride => holdScaleMultiplier;
    // [Cambio] Antes siempre usaba la cabeza: public bool UseAlternateHoldPoint => true;
    public bool UseAlternateHoldPoint => useHeadHoldPoint;

    // ─── Propiedades de IDamageable ───────────────────────────────────────
    public int CurrentHealth => enemyHealth.CurrentHealth;
    public int MaxHealth => enemyHealth.MaxHealth;
    public bool IsAlive => enemyHealth.IsAlive;

    // ─── Ciclo de vida ────────────────────────────────────────────────────

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        enemyHealth = GetComponent<EnemyHealth>();
        originalScale = transform.localScale;

        // Kinematic en idle — no queremos que gravedad lo mueva de su punto
        rb.isKinematic = true;
    }

    private void Start()
    {
        // Llanto de niño en loop mientras espera en idle. Se corta al atacar o morir.
        PlayIdleSound();
    }

    // ─── Audio ────────────────────────────────────────────────────────────

    private void PlayIdleSound()
    {
        if (sfxEmitter != null && idleSound != null)
            sfxEmitter.PlayLoop(idleSound);
    }

    private void StopIdleSound()
    {
        if (sfxEmitter != null)
            sfxEmitter.StopLoop();
    }

    private void PlayAttackSound()
    {
        // [Cambio] Antes sonaba una sola vez al engancharse (Play):
        // if (sfxEmitter != null && attackSound != null)
        //     sfxEmitter.Play(attackSound);
        // Ahora suena en loop mientras dura el ataque, hasta que el jugador se
        // libera (StopAttackSound, llamado desde OnThrow/OnDrop/HandleDeath).
        if (sfxEmitter != null && attackSound != null)
            sfxEmitter.PlayLoop(attackSound);
    }

    private void StopAttackSound()
    {
        if (sfxEmitter != null)
            sfxEmitter.StopLoop();
    }

    private void OnEnable()
    {
        enemyHealth.OnDied += HandleDeath;

        if (mashProgressBar != null)
            mashProgressBar.OnFilled += HandleMashCompleted;

        GameManager.OnGameStateChanged += HandleGameStateChanged;

        // Sincronizar con el estado actual al activarse
        if (GameManager.Instance != null)
            isGameplayActive = GameManager.Instance.CurrentGameState == GameManager.GameState.Gameplay;
    }

    private void OnDisable()
    {
        enemyHealth.OnDied -= HandleDeath;

        if (mashProgressBar != null)
            mashProgressBar.OnFilled -= HandleMashCompleted;

        GameManager.OnGameStateChanged -= HandleGameStateChanged;

        // Limpiar cámara lenta si fue desactivado a mitad del efecto
        if (useSlowMotion && Time.timeScale != 1f)
            RestoreTimeScale();
    }

    private void HandleGameStateChanged(GameManager.GameState previousState, GameManager.GameState newState)
    {
        isGameplayActive = newState == GameManager.GameState.Gameplay;
    }

    private void Update()
    {
        // No ejecutar lógica fuera de gameplay (ej: durante tutoriales)
        if (!isGameplayActive)
            return;

        switch (currentState)
        {
            case ApallimayState.Idle:
                UpdateIdle();
                break;

            case ApallimayState.Launching:
                UpdateLaunching();
                break;

            case ApallimayState.AttachedToPlayer:
                UpdateAttachedToPlayer();
                break;
        }
    }

    // ─── Estados ──────────────────────────────────────────────────────────

    private void UpdateIdle()
    {
        // Si el jugador ya lo agarró antes de que lo detectáramos, transicionar directo
        if (isGrabbed)
        {
            StopIdleSound();
            currentState = ApallimayState.HeldByPlayer;
            return;
        }

        int hitCount = Physics.OverlapSphereNonAlloc(
            transform.position,
            detectionRange,
            detectionBuffer,
            playerLayer,
            QueryTriggerInteraction.Ignore
        );

        if (hitCount == 0)
            return;

        // Jugador detectado — cachear referencias
        GameObject playerGO = detectionBuffer[0].gameObject;
        playerController = playerGO.GetComponentInParent<PlayerController>();
        telekinesisSystem = playerGO.GetComponentInParent<TelekinesisSystem>();
        inputManager = InputManager.Instance;

        if (playerController == null || telekinesisSystem == null)
            return;

        EnterLaunching();
    }

    private void EnterLaunching()
    {
        // Sale de idle: cortar el llanto en cualquier ruta de salida.
        StopIdleSound();

        // Si ya fue agarrado voluntariamente, no iniciar el vuelo
        if (isGrabbed)
        {
            currentState = ApallimayState.HeldByPlayer;
            return;
        }

        currentState = ApallimayState.Launching;
        flightOrigin = transform.position;
        flightTimer = 0f;

        // El anillo de detección solo tiene sentido mientras espera en Idle;
        // una vez que salta a atacar, ya no señaliza nada útil.
        if (detectionRingEffect != null)
            detectionRingEffect.SetActive(false);

        // Deshabilitar el ActionMap de "Game" (Pause) durante el ataque
        inputManager.SetActionMapEnabled("Game", false);

        // Activar cámara lenta
        if (useSlowMotion)
        {
            Time.timeScale = slowMotionScale;
            // fixedDeltaTime debe escalar con timeScale para física consistente
            Time.fixedDeltaTime = 0.02f * Time.timeScale;
            slowMotionTimer = 0f;
        }

        // Forzar el modo telekinesis en el jugador
        playerController.ForceAiming(true);

        // Activar física para el vuelo
        rb.isKinematic = false;
    }

    private void UpdateLaunching()
    {
        // Actualizar cámara lenta con tiempo real (unscaled)
        if (useSlowMotion && Time.timeScale != 1f)
        {
            slowMotionTimer += Time.unscaledDeltaTime;
            if (slowMotionTimer >= slowMotionDuration)
                RestoreTimeScale();
        }

        // Si el jugador ya lo agarró voluntariamente, pasar a HeldByPlayer
        if (isGrabbed)
        {
            currentState = ApallimayState.HeldByPlayer;
            RestoreTimeScale();
            RestorePlayerControls();
            return;
        }

        // Mover en parábola usando tiempo real para no verse afectado por slowmo
        flightTimer += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(flightTimer / flightDuration);

        // Apuntar al mismo hold point donde va a terminar posándose (cabeza,
        // vía AlternateHoldPoint); fallback al genérico si no está asignado.
        // [Cambio] Antes apuntaba siempre a telekinesisSystem.HoldPoint (la mano):
        // Vector3 holdPos = telekinesisSystem.HoldPoint.position;
        Transform holdTarget = telekinesisSystem.AlternateHoldPoint != null
            ? telekinesisSystem.AlternateHoldPoint
            : telekinesisSystem.HoldPoint;
        Vector3 holdPos = holdTarget.position;
        Vector3 newPosition = EvaluateParabola(flightOrigin, holdPos, parabolaHeight, t);
        rb.MovePosition(newPosition);

        // Verificar si está dentro del rango de captura forzada
        float distanceToHold = Vector3.Distance(transform.position, holdPos);
        if (distanceToHold <= captureRange || t >= 1f)
        {
            EnterAttachedToPlayer();
        }
    }

    private void EnterAttachedToPlayer()
    {
        currentState = ApallimayState.AttachedToPlayer;
        isForceHeld = true;

        // Ataque exitoso: se sube al jugador.
        PlayAttackSound();

        // Restaurar tiempo y controles del jugador
        RestoreTimeScale();
        RestorePlayerControls();

        // Desactivar modo telekinesis — el enemigo lo bloqueó
        playerController.ForceAiming(false);

        // Bloquear el toggle manual para que el input solo sirva para spamear la barra
        playerController.SetTelekinesisToggleBlocked(true);

        // Insertar al Apallimay en el hold del TelekinesisSystem sin consumir magia
        telekinesisSystem.ForceGrab(this);

        // Mostrar la barra de mash para que el jugador pueda recuperar el telekinesis
        if (mashProgressBar != null)
            mashProgressBar.Show();

        // Suscribirse al input de telekinesis para el spameo
        if (inputManager != null)
            inputManager.OnTelekinesisTogglePressed += HandleTelekinesisSpam;
    }

    private void UpdateAttachedToPlayer()
    {
        // El hold lo maneja TelekinesisSystem.
        // Aquí solo vigilamos si el jugador logra activar telekinesis (via MashProgressBar).
        // El flujo continúa en HandleMashCompleted.
    }

    // ─── IGrabbable ───────────────────────────────────────────────────────

    /// <summary>
    /// Llamado por TelekinesisSystem cuando el jugador lo agarra voluntariamente
    /// durante la fase de vuelo (ataque fallido del Apallimay).
    /// </summary>
    public void OnGrab()
    {
        isGrabbed = true;
        rb.isKinematic = true;
        rb.linearVelocity = Vector3.zero;
        col.enabled = false;

        // EnterAttachedToPlayer setea currentState ANTES de llamar a
        // ForceGrab (que dispara este OnGrab), así que si ya es
        // AttachedToPlayer acá, este agarre viene de un ataque exitoso ->
        // cabeza. Si no (Idle, Launching, etc.), es el jugador agarrándolo
        // manualmente -> mano genérica.
        useHeadHoldPoint = currentState == ApallimayState.AttachedToPlayer;

        // Cubre el caso de agarrarlo directo desde Idle (antes de que llegue a
        // lanzarse): EnterLaunching todavía no corrió, así que el anillo seguiría
        // activo si no lo apagamos acá también.
        if (detectionRingEffect != null)
            detectionRingEffect.SetActive(false);
    }

    /// <summary>
    /// Llamado cuando el jugador lanza al Apallimay.
    /// Reactiva física, aplica fuerza y activa la detección de impacto mortal.
    /// </summary>
    public void OnThrow(Vector3 direction, float force)
    {
        isGrabbed = false;
        isForceHeld = false;

        // El jugador se liberó del ataque (lo lanzó): cortar el loop de ataque.
        StopAttackSound();

        rb.isKinematic = false;
        col.enabled = true;

        if (direction.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(direction);

        rb.AddForce(direction * force, ForceMode.Impulse);

        OnLaunched?.Invoke();

        if (inputManager != null)
            inputManager.OnTelekinesisTogglePressed -= HandleTelekinesisSpam;

        if (playerController != null)
            playerController.SetTelekinesisToggleBlocked(false);

        if (mashProgressBar != null)
            mashProgressBar.Hide();

        currentState = ApallimayState.Dead;
    }

    /// <summary>
    /// Llamado si el jugador sale del modo apuntado sin lanzar.
    /// El Apallimay cae, pero sigue vivo (solo muere al impactar algo tras ser lanzado).
    /// Si el Apallimay fue force-held, esto no debería ocurrir por flujo normal,
    /// pero se maneja de forma segura.
    /// </summary>
    public void OnDrop()
    {
        isGrabbed = false;
        isForceHeld = false;

        // Por si esto llegó a ocurrir estando force-held (no debería, ver el
        // comentario de arriba, pero cortamos el loop igual por seguridad).
        StopAttackSound();

        rb.isKinematic = false;
        col.enabled = true;

        if (inputManager != null)
            inputManager.OnTelekinesisTogglePressed -= HandleTelekinesisSpam;

        if (playerController != null)
            playerController.SetTelekinesisToggleBlocked(false);

        if (mashProgressBar != null)
            mashProgressBar.Hide();

        // Al caerse sin ser lanzado, muere por diseño
        enemyHealth.Kill();
    }

    // ─── IDamageable (delegado a EnemyHealth) ─────────────────────────────

    public void TakeDamage(DamageInfo damageInfo)
    {
        enemyHealth.TakeDamage(damageInfo);
    }

    // ─── Colisión post-lanzamiento ────────────────────────────────────────

    private void OnCollisionEnter(Collision collision)
    {
        // Solo matar al impactar si fue lanzado (estado Dead tras OnThrow)
        if (currentState != ApallimayState.Dead)
            return;

        // No morir al tocar al jugador
        if (((1 << collision.gameObject.layer) & playerLayer) != 0)
            return;

        enemyHealth.Kill();
    }

    // ─── Handlers ─────────────────────────────────────────────────────────

    private void HandleTelekinesisSpam()
    {
        // Cada press del botón de telekinesis suma progreso a la barra
        if (mashProgressBar != null)
            mashProgressBar.RegisterMash();
    }

    private void HandleMashCompleted()
    {
        if (inputManager != null)
            inputManager.OnTelekinesisTogglePressed -= HandleTelekinesisSpam;

        // El jugador rompió el control: pasar del hold de la cabeza al de la
        // mano genérica, y forzar a TelekinesisSystem a recalcularlo ya (no
        // espera a un nuevo agarre, porque el Apallimay sigue en el mismo hold).
        useHeadHoldPoint = false;
        if (telekinesisSystem != null)
            telekinesisSystem.RefreshActiveHoldPoint();

        // Desbloquear el toggle para que el jugador pueda lanzar normalmente
        playerController.SetTelekinesisToggleBlocked(false);
        playerController.ForceAiming(true);
    }

    private void HandleDeath()
    {
        currentState = ApallimayState.Dead;

        RestoreTimeScale();
        RestorePlayerControls();

        if (playerController != null)
            playerController.SetTelekinesisToggleBlocked(false);

        if (mashProgressBar != null)
            mashProgressBar.Hide();

        if (inputManager != null)
            inputManager.OnTelekinesisTogglePressed -= HandleTelekinesisSpam;

        // Audio de muerte: cortar el llanto y reproducir el sonido con un AudioSource
        // temporal (PlayAtPoint), que sobrevive a la desactivación del GameObject.
        StopIdleSound();
        StopAttackSound();
        if (deathSound != null)
            deathSound.PlayAtPoint(transform.position);

        // TODO: animación de muerte, partículas, loot
        gameObject.SetActive(false);
    }

    // ─── Utilidades ───────────────────────────────────────────────────────

    /// <summary>
    /// Evalúa un punto en una parábola entre origen y destino con altura dada.
    /// t va de 0 a 1.
    /// </summary>
    private Vector3 EvaluateParabola(Vector3 origin, Vector3 destination, float height, float t)
    {
        // Lerp lineal en XZ + curva cuadrática en Y para la parábola
        Vector3 linearPoint = Vector3.Lerp(origin, destination, t);
        float parabolaY = height * 4f * t * (1f - t); // Curva que pasa por 0 en t=0 y t=1
        return new Vector3(linearPoint.x, linearPoint.y + parabolaY, linearPoint.z);
    }

    private void RestoreTimeScale()
    {
        Time.timeScale = 1f;
        Time.fixedDeltaTime = 0.02f;
    }

    private void RestorePlayerControls()
    {
        // Reactivar el ActionMap de "Game" (Pause)
        if (inputManager != null)
            inputManager.SetActionMapEnabled("Game", true);
    }

    // ─── Debug ────────────────────────────────────────────────────────────

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        // Rango de detección
        Gizmos.color = new Color(0.8f, 0f, 0.8f, 0.2f);
        Gizmos.DrawWireSphere(transform.position, detectionRange);

        // Rango de captura forzada
        Gizmos.color = new Color(1f, 0f, 0f, 0.3f);
        Gizmos.DrawWireSphere(transform.position, captureRange);
    }
#endif
}