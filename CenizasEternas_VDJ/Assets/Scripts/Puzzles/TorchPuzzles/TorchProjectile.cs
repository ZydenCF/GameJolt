using UnityEngine;

/// <summary>
/// Proyectil de antorcha para el puzzle de telekinesis.
/// Implementa IGrabbable para ser agarrado por TelekinesisSystem.
///
/// Ciclo de vida:
///   Idle    → En reposo, esperando ser agarrado.
///   Held    → En el hold point del jugador, esperando ser lanzado.
///   Flying  → Misil guiado: se mueve hacia adelante, el mouse curva su dirección.
///             Drena magia por segundo — si se agota, el intento falla.
///   Dead    → Impactó geometría, se agotó la magia o el puzzle se resolvió.
///             TorchFirePuzzle lo respawnea en su pose inicial vía ResetToSpawn().
///
/// Al entrar en Flying:
///   - Notifica a CameraController para seguirlo (EnterProjectileFollow).
///   - Notifica a PlayerController para inmovilizar al jugador y salir de aiming.
///
/// Al entrar en Dead:
///   - Notifica retorno de cámara (ExitProjectileFollow).
///   - Notifica a PlayerController para restaurar movilidad.
///
/// El collider sólido del root (layer "UseTelekinetik") es detectado por el
/// raycast de TelekinesisSystem para el grab.
///
/// El child "HitTrigger" (TorchProjectileHitRelay, SphereCollider trigger)
/// detecta colisiones con PuzzleTorch y geometría.
///
/// SETUP:
/// - Asignar cameraController desde el Inspector.
/// - El root debe estar en la layer "UseTelekinetik" (la que detecta TelekinesisSystem).
/// - El child HitTrigger debe tener TorchProjectileHitRelay + SphereCollider (trigger).
/// - Asignar parentPuzzle desde el Inspector.
/// - El tag "TorchProjectile" debe estar creado en Project Settings → Tags.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class TorchProjectile : MonoBehaviour, IGrabbable
{
    // ─── Estados del proyectil ────────────────────────────────────

    private enum ProjectileState { Idle, Held, Flying, Dead }

    // ─── Inspector ────────────────────────────────────────────────

    [Header("Movimiento en vuelo")]
    [Tooltip("Velocidad constante de vuelo (m/s).")]
    [SerializeField] private float flySpeed = 20f;

    [Tooltip("Sensibilidad del mouse para curvar el proyectil durante el vuelo (grados por unidad de delta del mouse, misma convención que CameraController).")]
    [SerializeField] private float mouseSensitivity = 0.1f;

    [Tooltip("Límite máximo de ángulo de giro por segundo (evita giros imposibles).")]
    [SerializeField] private float maxSteeringAngle = 90f;

    [Header("Cámara del proyectil")]
    [Tooltip("Distancia de la cámara detrás del proyectil durante el vuelo.")]
    [SerializeField] private float cameraFollowDistance = 4f;

    [Tooltip("Offset vertical de la cámara sobre el proyectil.")]
    [SerializeField] private float cameraHeightOffset = 0.5f;

    [Tooltip("Velocidad de transición de la cámara al entrar/salir del modo proyectil.")]
    [SerializeField] private float cameraTransitionSpeed = 5f;

    [Header("Colisión")]
    [Tooltip("Layers que se consideran geometría (fallo del puzzle).")]
    [SerializeField] private LayerMask geometryLayers;

    [Header("Magia")]
    [Tooltip("Costo de magia por segundo mientras el proyectil está en vuelo. Si la magia se agota, el intento falla.")]
    [SerializeField] private float flyMagicDrainRate = 10f;

    [Header("Referencias")]
    [Tooltip("CameraController de la escena.")]
    [SerializeField] private CameraController cameraController;

    [Tooltip("Puzzle padre que gestiona el estado global.")]
    [SerializeField] private TorchFirePuzzle parentPuzzle;

    [Tooltip("Child con TorchProjectileHitRelay para detectar impactos.")]
    [SerializeField] private TorchProjectileHitRelay hitRelay;

    // ─── IGrabbable — escala original ────────────────────────────

    private Vector3 originalScale;

    // Pose inicial en la escena, usada para respawnear tras un fallo
    private Vector3 spawnPosition;
    private Quaternion spawnRotation;

    // ─── Estado interno ───────────────────────────────────────────

    private ProjectileState state = ProjectileState.Idle;

    // Dirección actual de vuelo (normalizada)
    private Vector3 currentForward;

    // Referencia al PlayerController para inmovilizar al jugador
    private PlayerController playerController;

    // Rigidbody kinematic: usamos MovePosition en FixedUpdate
    private Rigidbody rb;

    // ─── IGrabbable — propiedades ─────────────────────────────────

    // Flying también cuenta como "agarrado": sin esto, TryGrab podría
    // re-agarrar el proyectil en pleno vuelo (la cámara lo mira de frente
    // y su collider está en la layer agarrable).
    public bool IsGrabbed => state == ProjectileState.Held || state == ProjectileState.Flying;
    public Transform Transform => transform;
    public Rigidbody Rigidbody => rb;
    public Vector3 OriginalScale => originalScale;

    /// <summary>Indica si el proyectil está en vuelo guiado. PuzzleTorch solo cuenta impactos en vuelo.</summary>
    public bool IsFlying => state == ProjectileState.Flying;

    // ─── Unity ───────────────────────────────────────────────────

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        originalScale = transform.localScale;

        // Cachear pose inicial para el respawn tras cada fallo
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;

        // Cachear tag del proyectil para que PuzzleTorch lo detecte
        gameObject.tag = "TorchProjectile";
    }

    private void Start()
    {
        // Fallback: buscar la cámara si no fue asignada en el Inspector.
        // Permite que el prefab TorchFirePuzzle sea drop-in sin cableado de escena.
        if (cameraController == null)
            cameraController = FindFirstObjectByType<CameraController>();

        // Si el jugador cae al vacío / muere durante el vuelo, abortar el intento:
        // sin esto, el focus del respawn (DeathZone → StartFocusAtPose) secuestra
        // la cámara y, al completar su retorno, el follow del proyectil (aún vivo)
        // la recaptura con un latigazo hacia el proyectil lejano. Mismo patrón de
        // suscripción que CameraController.
        if (LevelManager.Instance != null)
            LevelManager.Instance.OnPlayerRespawned += HandlePlayerRespawned;
    }

    private void OnDestroy()
    {
        if (LevelManager.Instance != null)
            LevelManager.Instance.OnPlayerRespawned -= HandlePlayerRespawned;
    }

    /// <summary>
    /// El respawn del jugador terminó (caída al vacío, hazard o muerte).
    /// Si el proyectil seguía en vuelo, el intento se da por fallado: se corta
    /// el vuelo, se devuelve la cámara y la movilidad al jugador respawneado.
    /// </summary>
    private void HandlePlayerRespawned()
    {
        if (state != ProjectileState.Flying)
            return;

        HandleFlightFailed();
    }

    private void OnEnable()
    {
        if (hitRelay != null)
            hitRelay.OnHitDetected += HandleHit;
    }

    private void OnDisable()
    {
        if (hitRelay != null)
            hitRelay.OnHitDetected -= HandleHit;
    }

    private void FixedUpdate()
    {
        if (state != ProjectileState.Flying)
            return;

        // Avanzar en la dirección actual
        Vector3 nextPosition = rb.position + flySpeed * Time.fixedDeltaTime * currentForward;
        rb.MovePosition(nextPosition);

        // Orientar vía el rigidbody, nunca transform directo: con Interpolate
        // activado, cada escritura de transform resetea el buffer de interpolación
        // y la pose renderizada (que la cámara sigue) da tirones.
        if (currentForward.sqrMagnitude > 0.001f)
            rb.MoveRotation(Quaternion.LookRotation(currentForward, Vector3.up));
    }

    private void Update()
    {
        if (state != ProjectileState.Flying)
            return;

        // Drain continuo de magia durante el vuelo — si se agota, el intento falla
        if (!MagicSystem.Instance.TryDrain(flyMagicDrainRate))
        {
            HandleFlightFailed();
            return;
        }

        // Curvar dirección con el input del mouse
        ApplySteering();
    }

    // ─── IGrabbable — implementación ─────────────────────────────

    /// <summary>
    /// Llamado por TelekinesisSystem al agarrar el proyectil.
    /// Pasa a estado Held, physics ya era kinematic.
    /// </summary>
    public void OnGrab()
    {
        state = ProjectileState.Held;

        // Restaurar física kinematic — puede venir de un OnDrop previo
        // que activó la gravedad, y el hold necesita física desactivada
        rb.isKinematic = true;
        rb.useGravity = false;

        // Cachear referencia al PlayerController al ser agarrado
        // TelekinesisSystem vive en el mismo GO que PlayerController
        TelekinesisSystem telekinesisSystem = FindFirstObjectByType<TelekinesisSystem>();
        if (telekinesisSystem != null)
            playerController = telekinesisSystem.GetComponent<PlayerController>();

        // Suscribirse al evento de solve para saber cuándo entrar en Dead.
        // Remover antes de agregar evita una doble suscripción si algún
        // flujo previo no llegó a desuscribirse.
        if (parentPuzzle != null)
        {
            parentPuzzle.OnPuzzleSolvedEvent -= OnPuzzleSolved;
            parentPuzzle.OnPuzzleSolvedEvent += OnPuzzleSolved;
        }
    }

    /// <summary>
    /// Llamado por TelekinesisSystem al lanzar el proyectil.
    /// Inicia el modo Flying: activa cámara del proyectil e inmoviliza al jugador.
    /// La dirección inicial es la que calcula TelekinesisSystem (hacia el crosshair).
    /// </summary>
    public void OnThrow(Vector3 direction, float force)
    {
        if (state != ProjectileState.Held)
            return;

        // Iniciar dirección de vuelo con la dirección del lanzamiento, limitada
        // al mismo envelope de pitch del steering: un lanzamiento casi vertical
        // (apuntar al suelo desde una cornisa) entraría fuera de ±MaxPitchAngle
        // y el primer frame de steering lo corregiría de golpe (snap visible).
        currentForward = ClampElevation(direction.normalized, MaxPitchAngle);

        // Restaurar la escala YA: TelekinesisSystem sigue lerpeando localScale
        // del objeto lanzado (~0.1 s, UpdateReleaseLerp) y cada escritura de
        // transform sobre el rigidbody interpolado en vuelo resetea la
        // interpolación (pops de pose que la cámara amplifica). Con la escala
        // ya en su valor original, ese release lerp converge y se corta solo
        // en su primer frame.
        transform.localScale = originalScale;

        // Orientar el proyectil hacia donde va (rb.rotation fija la pose base
        // de la física; escribir transform.rotation rompería la interpolación)
        if (currentForward.sqrMagnitude > 0.001f)
            rb.rotation = Quaternion.LookRotation(currentForward, Vector3.up);

        state = ProjectileState.Flying;

        // Inmovilizar al jugador y salir del modo apuntado, para que el input
        // de ataque no pueda disparar otro TryGrab desde la cámara del proyectil
        if (playerController != null)
        {
            playerController.SetGameplayActive(false);
            playerController.ExitAiming();
        }

        // Pasar la cámara al proyectil
        if (cameraController != null)
            cameraController.EnterProjectileFollow(transform, cameraFollowDistance, cameraHeightOffset, cameraTransitionSpeed);
    }

    /// <summary>
    /// Llamado por TelekinesisSystem al soltar sin lanzar (salir de aiming con objeto).
    /// El proyectil simplemente cae — vuelve a Idle.
    /// </summary>
    public void OnDrop()
    {
        state = ProjectileState.Idle;
        rb.useGravity = true;
        rb.isKinematic = false;

        // Desuscribirse del puzzle al soltar sin lanzar
        if (parentPuzzle != null)
        {
            parentPuzzle.OnPuzzleSolvedEvent -= OnPuzzleSolved;

            // Pedir al puzzle que lo devuelva a su pose inicial tras el delay:
            // el drop (magia agotada durante el hold) puede dejarlo caer a un
            // barranco o zona inalcanzable y el puzzle quedaría irresoluble.
            parentPuzzle.OnProjectileDropped();
        }
    }

    // ─── Vuelo guiado ─────────────────────────────────────────────

    // Límite de elevación del forward: mantenerse lejos de la vertical, donde
    // LookRotation con up mundial se degenera y el eje de pitch se invierte.
    private const float MaxPitchAngle = 75f;

    /// <summary>
    /// Devuelve la dirección con su elevación (ángulo sobre el plano horizontal)
    /// limitada a ±maxAngle grados, preservando el rumbo horizontal.
    /// </summary>
    private static Vector3 ClampElevation(Vector3 dir, float maxAngle)
    {
        float elevation = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
        if (Mathf.Abs(elevation) <= maxAngle)
            return dir;

        Vector3 flat = new Vector3(dir.x, 0f, dir.z);
        if (flat.sqrMagnitude < 0.000001f)
            flat = Vector3.forward; // dirección vertical exacta: rumbo indefinido
        else
            flat.Normalize();

        float clampedRad = Mathf.Sign(elevation) * maxAngle * Mathf.Deg2Rad;
        return Mathf.Cos(clampedRad) * flat + Mathf.Sin(clampedRad) * Vector3.up;
    }

    /// <summary>
    /// Aplica el giro del mouse a la dirección actual de vuelo.
    /// El delta del mouse se convierte directamente en grados de giro (misma
    /// convención que CameraController), limitado por maxSteeringAngle.
    /// Solo modifica currentForward — la pose se aplica en FixedUpdate.
    /// </summary>
    private void ApplySteering()
    {
        // Obtener delta del mouse directamente del InputManager
        Vector2 lookInput = InputManager.Instance.LookInput;

        if (lookInput.sqrMagnitude < 0.001f)
            return;

        // Grados de giro pedidos este frame: yaw con X del mouse, pitch con Y
        float yawDelta = lookInput.x * mouseSensitivity;
        float pitchDelta = -lookInput.y * mouseSensitivity;

        // Limitar la velocidad de giro a maxSteeringAngle grados por segundo
        float maxAngleThisFrame = maxSteeringAngle * Time.deltaTime;
        yawDelta = Mathf.Clamp(yawDelta, -maxAngleThisFrame, maxAngleThisFrame);
        pitchDelta = Mathf.Clamp(pitchDelta, -maxAngleThisFrame, maxAngleThisFrame);

        // Limitar el pitch acumulado para no cruzar la vertical.
        // elevation > 0 = forward hacia arriba; pitchDelta > 0 = girar hacia abajo.
        float elevation = Mathf.Asin(Mathf.Clamp(currentForward.y, -1f, 1f)) * Mathf.Rad2Deg;
        pitchDelta = Mathf.Clamp(pitchDelta, elevation - MaxPitchAngle, elevation + MaxPitchAngle);

        // Eje derecho derivado de currentForward (transform.right va un frame
        // desfasado respecto a la pose que aplica FixedUpdate)
        Vector3 right = Vector3.Cross(Vector3.up, currentForward);
        if (right.sqrMagnitude < 0.000001f)
            right = Vector3.right; // forward vertical exacto: eje degenerado
        right.Normalize();

        // Aplicar el giro directamente, SIN un segundo suavizado. El antiguo
        // Slerp por steeringSpeed atenuaba el giro efectivo a una fracción
        // dependiente del framerate; para compensarlo la sensibilidad se infló
        // en escena hasta 1000, lo que saturaba el clamp de arriba y convertía
        // el steering en bang-bang de ±maxSteeringAngle siguiendo el ruido del
        // mouse — el origen del movimiento errático de la cámara.
        currentForward = Quaternion.AngleAxis(pitchDelta, right)
                         * Quaternion.AngleAxis(yawDelta, Vector3.up)
                         * currentForward;
        currentForward.Normalize();
    }

    // ─── Detección de impacto ─────────────────────────────────────

    /// <summary>
    /// Recibe todos los hits del relay child.
    /// Discrimina si es una antorcha del puzzle o geometría de fallo.
    /// </summary>
    private void HandleHit(Collider other)
    {
        if (state != ProjectileState.Flying)
            return;

        // ¿Es una antorcha del puzzle?
        PuzzleTorch torch = other.GetComponent<PuzzleTorch>();
        if (torch != null)
        {
            // El proyectil CONTINÚA volando — PuzzleTorch notifica a TorchFirePuzzle
            // que a su vez llama Solve() si están todas encendidas.
            // No necesitamos hacer nada más aquí: la antorcha maneja su propia detección
            // vía OnTriggerEnter con tag "TorchProjectile".
            return;
        }

        // ¿Es geometría? Verificar layer
        if (IsGeometryLayer(other.gameObject.layer))
        {
            HandleFlightFailed();
        }
    }

    private bool IsGeometryLayer(int layer)
    {
        return (geometryLayers.value & (1 << layer)) != 0;
    }

    /// <summary>
    /// El intento falló (impacto contra geometría o magia agotada):
    /// notifica el fallo al puzzle y entra en Dead.
    /// El puzzle apaga las antorchas encendidas y respawnea este proyectil.
    /// </summary>
    private void HandleFlightFailed()
    {
        if (parentPuzzle != null)
            parentPuzzle.OnProjectileFailed();

        EnterDead();
    }

    /// <summary>
    /// Handler del evento OnPuzzleSolvedEvent del TorchFirePuzzle.
    /// Entra en estado Dead cuando todas las antorchas están encendidas.
    /// </summary>
    private void OnPuzzleSolved()
    {
        EnterDead();
    }

    // ─── Estado Dead ──────────────────────────────────────────────

    private void EnterDead()
    {
        if (state == ProjectileState.Dead)
            return;

        state = ProjectileState.Dead;

        // Cortar el drain de magia del vuelo para permitir la regeneración
        MagicSystem.Instance.StopDrain();

        // Desuscribirse del evento del puzzle
        if (parentPuzzle != null)
            parentPuzzle.OnPuzzleSolvedEvent -= OnPuzzleSolved;

        // Devolver movilidad al jugador
        if (playerController != null)
            playerController.SetGameplayActive(true);

        // Devolver cámara al jugador
        if (cameraController != null)
            cameraController.ExitProjectileFollow();

        // Desactivar el proyectil — TorchFirePuzzle lo respawnea tras un fallo
        // vía ResetToSpawn(); si el puzzle se resolvió, queda desactivado.
        gameObject.SetActive(false);
    }

    // ─── Respawn ──────────────────────────────────────────────────

    /// <summary>
    /// Devuelve el proyectil a su pose inicial en la escena, listo para un
    /// nuevo intento. Llamado por TorchFirePuzzle tras un fallo.
    /// No hace nada si el proyectil está en manos del jugador o en vuelo.
    /// </summary>
    public void ResetToSpawn()
    {
        if (state == ProjectileState.Held || state == ProjectileState.Flying)
            return;

        // Restaurar física kinematic (OnDrop pudo haber activado la gravedad)
        rb.isKinematic = true;
        rb.useGravity = false;

        // Teleport sin interpolación: tras un drop el GO sigue ACTIVO, y un
        // teleport por transform sobre un rigidbody interpolado emborrona la
        // pose renderizada un frame. Alternar el modo resetea su buffer.
        rb.interpolation = RigidbodyInterpolation.None;
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        transform.localScale = originalScale;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        state = ProjectileState.Idle;
        gameObject.SetActive(true);
    }

    // ─── Debug ────────────────────────────────────────────────────

    private void OnDrawGizmosSelected()
    {
        if (state != ProjectileState.Flying)
            return;

        Gizmos.color = Color.red;
        Gizmos.DrawRay(transform.position, currentForward * 3f);
    }
}