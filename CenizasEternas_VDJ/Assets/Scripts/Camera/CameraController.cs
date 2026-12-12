using System;
using UnityEngine;

/// <summary>
/// Cámara de tercera persona con dos modos:
/// - Orbital: gira alrededor del jugador con colisión suave (estilo Fortnite).
/// - Over-the-shoulder (OTS): modo apuntado para telekinesis con offset configurable.
/// La transición entre modos es suave (lerpeada).
/// Usa LateUpdate para evitar jitter con el movimiento del jugador.
/// 
/// Soporta un modo "Focus" temporal para cinemáticas:
/// la cámara lerpea hacia un punto de interés y dispara OnFocusReached al llegar.
/// Al salir de focus, lerpea suavemente de vuelta al modo orbital.
/// </summary>
public class CameraController : MonoBehaviour
{
    public static CameraController Instance { get; private set; }

    [Header("Objetivo")]
    [Tooltip("Transform del jugador que la cámara sigue.")]
    [SerializeField] private Transform target;

    [Tooltip("Offset vertical sobre el pivot del jugador.")]
    [SerializeField] private float targetHeightOffset = 1.5f;

    [Header("Orbital - Distancia")]
    [Tooltip("Distancia de la cámara al jugador en modo orbital.")]
    [SerializeField] private float orbitalDistance = 5f;

    [Tooltip("Distancia mínima permitida (al colisionar).")]
    [SerializeField] private float minDistance = 1f;

    [Header("Orbital - Sensibilidad")]
    [Tooltip("Sensibilidad horizontal de la cámara.")]
    [SerializeField] private float horizontalSensitivity = 0.15f;

    [Tooltip("Sensibilidad vertical de la cámara.")]
    [SerializeField] private float verticalSensitivity = 0.15f;

    public const string SENSITIVITY_PREF_KEY = "CameraSensitivityMultiplier";
    public const float DEFAULT_SENSITIVITY_MULTIPLIER = 1f;

    private float baseHorizontalSensitivity;
    private float baseVerticalSensitivity;

    [Header("Orbital - Límites Verticales")]
    [Tooltip("Ángulo mínimo de pitch (mirar hacia arriba). Valor negativo.")]
    [SerializeField] private float minPitch = -30f;

    [Tooltip("Ángulo máximo de pitch (mirar hacia abajo). Valor positivo.")]
    [SerializeField] private float maxPitch = 60f;

    [Header("Colisión")]
    [Tooltip("Capas con las que la cámara colisiona.")]
    [SerializeField] private LayerMask collisionLayers;

    [Tooltip("Radio de la esfera de colisión de la cámara.")]
    [SerializeField] private float collisionRadius = 0.3f;

    [Tooltip("Velocidad de acercamiento al colisionar (más rápido para evitar clipeo).")]
    [SerializeField] private float collisionSnapSpeed = 15f;

    [Tooltip("Velocidad de alejamiento al dejar de colisionar (más lento para suavidad).")]
    [SerializeField] private float collisionRecoverSpeed = 5f;

    [Header("Over-the-Shoulder (Modo Apuntado)")]
    [Tooltip("Distancia de la cámara al jugador en modo OTS.")]
    [SerializeField] private float otsDistance = 2.5f;

    [Tooltip("Offset horizontal del hombro (positivo = derecha, negativo = izquierda).")]
    [SerializeField] private float otsShoulderOffset = 1f;

    [Tooltip("Offset vertical adicional en modo OTS.")]
    [SerializeField] private float otsHeightOffset = 0.3f;

    [Tooltip("Velocidad de transición entre modos orbital y OTS.")]
    [SerializeField] private float modeTransitionSpeed = 8f;

    [Header("Focus (Cinemáticas)")]
    [Tooltip("Tiempo de suavizado para SmoothDamp al enfocar (más alto = más suave).")]
    [SerializeField] private float focusSmoothTime = 0.4f;

    [Tooltip("Distancia a la que la cámara se posiciona del objetivo de focus.")]
    [SerializeField] private float focusDistance = 3f;

    [Tooltip("Offset vertical sobre el objetivo de focus.")]
    [SerializeField] private float focusHeightOffset = 1f;

    [Tooltip("Umbral para considerar que la cámara llegó al punto de focus.")]
    [SerializeField] private float focusArrivalThreshold = 0.1f;

    [Tooltip("Tiempo de suavizado para SmoothDamp al retornar a orbital.")]
    [SerializeField] private float returnSmoothTime = 0.5f;

    [Tooltip("Umbral para considerar que la cámara volvió a la posición orbital.")]
    [SerializeField] private float returnArrivalThreshold = 0.15f;

    /// <summary>
    /// Se dispara cuando la cámara alcanza el punto de focus durante una cinemática.
    /// </summary>
    public event Action OnFocusReached;

    /// <summary>
    /// Se dispara cuando la cámara completa el retorno suave a la posición orbital
    /// tras salir de un modo focus. Usado por TutorialManager para re-habilitar
    /// el input del jugador solo cuando la cámara ya está en su lugar.
    /// </summary>
    public event Action OnReturnCompleted;

    private InputManager inputManager;
    private PlayerController playerController;

    // Rotación
    private float yaw;
    private float pitch;

    // Distancia actual (afectada por colisión)
    private float currentDistance;
    private float targetDistance;

    // Modo actual
    private bool isInOTSMode;
    private float currentShoulderOffset;
    private float currentHeightExtra;
    private float currentModeDistance;

    // Control de pausa
    private bool isGameplayActive = true;

    // ─── Focus (cinemáticas) ─────────────────────────────────────

    private bool isFocusing;
    private bool hasFocusArrived;
    private Transform focusTarget;
    private Transform focusPoseTarget; // Pose explícita opcional (posición + rotación literales)
    private Vector3 focusPositionVelocity; // Para SmoothDamp

    // ─── Retorno suave desde focus ───────────────────────────────

    private bool isReturning;
    private Vector3 returnPositionVelocity; // Para SmoothDamp de retorno

    // ─── LookAt Override (cinemática OTS con target externo) ─────

    private bool isLookAtOverrideActive;
    private Transform lookAtOverrideTarget;
    private float lookAtRotationSpeed = 5f;

    // ─── Modo Proyectil (TorchProjectile) ────────────────────────

    [Header("Proyectil Follow")]
    [Tooltip("Distancia por defecto de la cámara detrás del proyectil.")]
    [SerializeField] private float defaultProjectileFollowDistance = 4f;

    [Tooltip("Offset vertical por defecto de la cámara sobre el proyectil.")]
    [SerializeField] private float defaultProjectileHeightOffset = 0.5f;

    private bool isFollowingProjectile;
    private Transform projectileTarget;

    // Distancia y offset configurables por el proyectil al llamar EnterProjectileFollow
    private float projectileFollowDistance;
    private float projectileHeightOffset;
    private float projectileTransitionSpeed;

    // Rotación propia de la cámara durante el modo proyectil (yaw/pitch independientes)
    private float projectileYaw;
    private float projectilePitch;

    // SmoothDamp para la transición de salida
    private Vector3 projectileExitVelocity;

    private void Awake()
    {
        // Singleton por nivel (no persiste entre escenas), mismo patrón que LevelManager.
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        inputManager = InputManager.Instance;
        playerController = target.GetComponent<PlayerController>();

        baseHorizontalSensitivity = horizontalSensitivity;
        baseVerticalSensitivity = verticalSensitivity;
        ApplySavedSensitivity();

        currentDistance = orbitalDistance;
        targetDistance = orbitalDistance;
        currentModeDistance = orbitalDistance;

        // Inicializar rotación con la rotación actual de la cámara
        Vector3 angles = transform.eulerAngles;
        yaw = angles.y;
        pitch = angles.x;

        // Normalizar pitch al rango esperado
        if (pitch > 180f)
            pitch -= 360f;

        if (playerController != null)
        {
            playerController.OnAimingChanged += HandleAimingChanged;
        }

        GameManager.OnGameStateChanged += HandleGameStateChanged;

        // Volver automáticamente al jugador cuando termine cualquier respawn
        // (caída al vacío, hazard, o muerte) -- ver DeathZone.StartFocusAtPose,
        // que deja la cámara mirando el plano de lava mientras se respawnea.
        if (LevelManager.Instance != null)
        {
            LevelManager.Instance.OnPlayerRespawned += HandlePlayerRespawned;
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void OnDestroy()
    {
        if (playerController != null)
        {
            playerController.OnAimingChanged -= HandleAimingChanged;
        }

        GameManager.OnGameStateChanged -= HandleGameStateChanged;

        if (LevelManager.Instance != null)
        {
            LevelManager.Instance.OnPlayerRespawned -= HandlePlayerRespawned;
        }
    }

    /// <summary>
    /// Llamado cuando LevelManager confirma que el respawn terminó (fade out
    /// incluido). Si la cámara estaba en focus (ej: mirando el plano de lava
    /// tras una caída al vacío), inicia el retorno suave al jugador. Si no
    /// estaba en focus, StopFocus() no hace nada (ver su propio guard).
    /// </summary>
    private void HandlePlayerRespawned()
    {
        StopFocus();
    }

    private void LateUpdate()
    {
        if (target == null || inputManager == null)
            return;

        // ─── Modo Focus: la cámara se mueve hacia el objetivo cinemático ───
        if (isFocusing && (focusTarget != null || focusPoseTarget != null))
        {
            UpdateFocusMode();
            return;
        }

        // ─── Retorno suave: lerpeando de vuelta a la posición orbital ───
        if (isReturning)
        {
            UpdateReturnMode();
            return;
        }

        // ─── Modo Proyectil: cámara sigue al proyectil desde atrás ───
        if (isFollowingProjectile && projectileTarget != null)
        {
            UpdateProjectileFollow();
            return;
        }

        // ─── LookAt Override: OTS posicional pero rotación automática hacia target ───
        if (isLookAtOverrideActive && lookAtOverrideTarget != null)
        {
            UpdateLookAtOverride();
            return;
        }

        // ─── Modo normal: orbital / OTS ───
        if (isGameplayActive)
        {
            HandleRotationInput();
        }

        UpdateModeTransition();
        UpdateCollision();
        ApplyCameraPosition();
    }

    // ─── Rotación ────────────────────────────────────────────────

    private void HandleRotationInput()
    {
        Vector2 lookInput = inputManager.LookInput;

        yaw += lookInput.x * horizontalSensitivity;
        pitch -= lookInput.y * verticalSensitivity;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
    }

    // ─── Transición entre modos ──────────────────────────────────

    private void UpdateModeTransition()
    {
        float targetModeDistance;
        float targetShoulderOffset;
        float targetHeightExtra;

        if (isInOTSMode)
        {
            targetModeDistance = otsDistance;
            targetShoulderOffset = otsShoulderOffset;
            targetHeightExtra = otsHeightOffset;
        }
        else
        {
            targetModeDistance = orbitalDistance;
            targetShoulderOffset = 0f;
            targetHeightExtra = 0f;
        }

        float lerpFactor = modeTransitionSpeed * Time.unscaledDeltaTime;

        currentModeDistance = Mathf.Lerp(currentModeDistance, targetModeDistance, lerpFactor);
        currentShoulderOffset = Mathf.Lerp(currentShoulderOffset, targetShoulderOffset, lerpFactor);
        currentHeightExtra = Mathf.Lerp(currentHeightExtra, targetHeightExtra, lerpFactor);

        targetDistance = currentModeDistance;
    }

    // ─── Colisión suave ──────────────────────────────────────────

    private void UpdateCollision()
    {
        Vector3 pivotPosition = GetPivotPosition();
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 desiredDirection = rotation * Vector3.back;

        float desiredDistance = targetDistance;

        if (Physics.SphereCast(
            pivotPosition,
            collisionRadius,
            desiredDirection,
            out RaycastHit hit,
            desiredDistance,
            collisionLayers,
            QueryTriggerInteraction.Ignore))
        {
            float hitDistance = hit.distance - collisionRadius;
            hitDistance = Mathf.Max(hitDistance, minDistance);

            currentDistance = Mathf.Lerp(currentDistance, hitDistance, collisionSnapSpeed * Time.unscaledDeltaTime);
        }
        else
        {
            currentDistance = Mathf.Lerp(currentDistance, desiredDistance, collisionRecoverSpeed * Time.unscaledDeltaTime);
        }
    }

    // ─── Posicionamiento ─────────────────────────────────────────

    private void ApplyCameraPosition()
    {
        Vector3 pivotPosition = GetPivotPosition();
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);

        Vector3 cameraPosition = pivotPosition + rotation * Vector3.back * currentDistance;
        cameraPosition += rotation * Vector3.right * currentShoulderOffset;

        transform.SetPositionAndRotation(cameraPosition, rotation);
    }

    /// <summary>
    /// Calcula el punto pivot de la cámara (posición del jugador + offsets de altura).
    /// </summary>
    private Vector3 GetPivotPosition()
    {
        float totalHeight = targetHeightOffset + currentHeightExtra;
        return target.position + Vector3.up * totalHeight;
    }

    /// <summary>
    /// Calcula la posición orbital que la cámara tendría con los valores actuales de yaw/pitch.
    /// Usada como destino durante el retorno desde focus.
    /// </summary>
    private Vector3 CalculateOrbitalPosition()
    {
        Vector3 pivotPosition = GetPivotPosition();
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);

        Vector3 position = pivotPosition + rotation * Vector3.back * targetDistance;
        position += rotation * Vector3.right * currentShoulderOffset;

        return position;
    }

    // ─── Focus Mode (Cinemáticas) ────────────────────────────────

    /// <summary>
    /// Actualiza la posición y rotación de la cámara durante el modo focus.
    /// Usa SmoothDamp para un movimiento natural con inercia.
    ///
    /// Hay dos variantes:
    /// - focusPoseTarget != null: la cámara lerpea hacia la posición Y rotación
    ///   exactas de un Transform colocado por el diseñador en la escena.
    /// - focusTarget != null: cálculo automático que enfoca al focusTarget
    ///   posicionándose entre éste y el jugador.
    /// </summary>
    private void UpdateFocusMode()
    {
        Vector3 desiredPosition;
        Quaternion desiredRotation;

        if (focusPoseTarget != null)
        {
            // Pose explícita: usar posición y rotación del Transform tal cual
            desiredPosition = focusPoseTarget.position;
            desiredRotation = focusPoseTarget.rotation;
        }
        else
        {
            // Cálculo automático: posicionar entre el focusTarget y el jugador
            Vector3 focusPoint = focusTarget.position + Vector3.up * focusHeightOffset;
            Vector3 playerPos = target.position + Vector3.up * targetHeightOffset;

            Vector3 dirFromTarget = (playerPos - focusPoint).normalized;
            desiredPosition = focusPoint + dirFromTarget * focusDistance;

            Vector3 lookDirection = focusPoint - desiredPosition;
            desiredRotation = lookDirection.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(lookDirection)
                : transform.rotation;
        }

        // SmoothDamp para movimiento con inercia natural
        Vector3 newPosition = Vector3.SmoothDamp(
            transform.position,
            desiredPosition,
            ref focusPositionVelocity,
            focusSmoothTime
        );

        // Rotación suave hacia la orientación deseada
        Quaternion newRotation = Quaternion.Slerp(
            transform.rotation,
            desiredRotation,
            (1f / Mathf.Max(focusSmoothTime, 0.01f)) * Time.unscaledDeltaTime
        );

        transform.SetPositionAndRotation(newPosition, newRotation);

        // Verificar si llegamos al punto de focus
        if (!hasFocusArrived)
        {
            float distanceToTarget = Vector3.Distance(newPosition, desiredPosition);
            if (distanceToTarget < focusArrivalThreshold)
            {
                hasFocusArrived = true;
                OnFocusReached?.Invoke();
            }
        }
    }

    // ─── Return Mode (Retorno suave desde focus) ─────────────────

    /// <summary>
    /// Lerpea suavemente la cámara desde su posición actual de focus
    /// de vuelta a la posición orbital calculada.
    /// Al llegar, devuelve el control al modo normal.
    /// </summary>
    private void UpdateReturnMode()
    {
        // Calcular posición orbital destino con los yaw/pitch sincronizados
        UpdateModeTransition();
        Vector3 orbitalTarget = CalculateOrbitalPosition();
        Quaternion orbitalRotation = Quaternion.Euler(pitch, yaw, 0f);

        // SmoothDamp para retorno suave
        Vector3 newPosition = Vector3.SmoothDamp(
            transform.position,
            orbitalTarget,
            ref returnPositionVelocity,
            returnSmoothTime
        );

        // Rotación suave hacia la orientación orbital
        Quaternion newRotation = Quaternion.Slerp(
            transform.rotation,
            orbitalRotation,
            (1f / Mathf.Max(returnSmoothTime, 0.01f)) * Time.unscaledDeltaTime
        );

        transform.SetPositionAndRotation(newPosition, newRotation);

        // Verificar si llegamos
        float distanceToOrbital = Vector3.Distance(newPosition, orbitalTarget);
        float angleDifference = Quaternion.Angle(newRotation, orbitalRotation);

        if (distanceToOrbital < returnArrivalThreshold && angleDifference < 1f)
        {
            // Sincronizar distancia actual para evitar pop en la colisión
            currentDistance = targetDistance;
            isReturning = false;
            returnPositionVelocity = Vector3.zero;

            Debug.Log("[CameraController] Retorno a orbital completado.");

            // Notificar a los suscriptores (ej: TutorialManager para re-habilitar input)
            OnReturnCompleted?.Invoke();
        }
    }

    /// <summary>
    /// Sincroniza yaw y pitch con la rotación actual de la cámara.
    /// Llamar antes de salir de focus para evitar snaps al volver al modo orbital.
    /// </summary>
    private void SyncYawPitchFromCurrentRotation()
    {
        Vector3 angles = transform.eulerAngles;
        yaw = angles.y;
        pitch = angles.x;

        if (pitch > 180f)
            pitch -= 360f;

        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
    }

    // ─── LookAt Override (cinemática OTS con target externo) ─────

    /// <summary>
    /// Posiciona la cámara en OTS relativo al jugador, pero calcula
    /// yaw/pitch automáticamente para que mire hacia el lookAtOverrideTarget.
    /// La rotación se lerpea suavemente para seguir al target mientras se mueve.
    /// </summary>
    private void UpdateLookAtOverride()
    {
        // Calcular la dirección desde el pivot del jugador hacia el target
        Vector3 pivotPosition = GetPivotPosition();
        Vector3 targetPoint = lookAtOverrideTarget.position;
        Vector3 directionToTarget = (targetPoint - pivotPosition).normalized;

        if (directionToTarget.sqrMagnitude < 0.001f)
            return;

        // Calcular yaw/pitch deseados a partir de la dirección al target
        float desiredYaw = Mathf.Atan2(directionToTarget.x, directionToTarget.z) * Mathf.Rad2Deg;
        float desiredPitch = -Mathf.Asin(Mathf.Clamp(directionToTarget.y, -1f, 1f)) * Mathf.Rad2Deg;
        desiredPitch = Mathf.Clamp(desiredPitch, minPitch, maxPitch);

        // Lerpear yaw/pitch para seguimiento suave
        float lerpFactor = lookAtRotationSpeed * Time.unscaledDeltaTime;
        yaw = Mathf.LerpAngle(yaw, desiredYaw, lerpFactor);
        pitch = Mathf.Lerp(pitch, desiredPitch, lerpFactor);

        // Posicionar la cámara en OTS normal con el yaw/pitch calculados
        UpdateModeTransition();
        UpdateCollision();
        ApplyCameraPosition();
    }

    // ─── Proyectil Follow ─────────────────────────────────────────

    /// <summary>
    /// Posiciona la cámara detrás del proyectil durante el vuelo guiado.
    /// El input del mouse es consumido por TorchProjectile para curvar la dirección.
    /// La cámara simplemente sigue al proyectil desde atrás interpolando suavemente.
    /// </summary>
    private void UpdateProjectileFollow()
    {
        // Posicionar la cámara detrás del proyectil usando su forward
        Vector3 projectileForward = projectileTarget.forward;
        Vector3 desiredPosition = projectileTarget.position
                                  - projectileForward * projectileFollowDistance
                                  + Vector3.up * projectileHeightOffset;

        // SmoothDamp para una transición de entrada suave
        transform.position = Vector3.SmoothDamp(
            transform.position,
            desiredPosition,
            ref projectileExitVelocity,
            1f / Mathf.Max(projectileTransitionSpeed, 0.01f)
        );

        // Mirar hacia el proyectil desde la posición IDEAL (desiredPosition), no
        // desde la real que va retrasada por el SmoothDamp: si la cámara se
        // rezaga o sobrepasa en un giro cerrado, la dirección desde la posición
        // real se invierte y produce volantazos. Up fijo para evitar roll.
        Vector3 lookDirection = projectileTarget.position - desiredPosition;
        if (lookDirection.sqrMagnitude > 0.001f)
        {
            Quaternion desiredRotation = Quaternion.LookRotation(lookDirection, Vector3.up);
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                desiredRotation,
                projectileTransitionSpeed * Time.unscaledDeltaTime
            );
        }
    }

    // ─── Handlers ────────────────────────────────────────────────

    private void HandleAimingChanged(bool aiming)
    {
        isInOTSMode = aiming;
    }

    private void HandleGameStateChanged(GameManager.GameState previousGameState, GameManager.GameState newGameState)
    {
        isGameplayActive = newGameState == GameManager.GameState.Gameplay;
    }

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Asigna un nuevo target para la cámara.
    /// </summary>
    public void SetTarget(Transform newTarget)
    {
        if (playerController != null)
        {
            playerController.OnAimingChanged -= HandleAimingChanged;
        }

        target = newTarget;
        playerController = target.GetComponent<PlayerController>();

        if (playerController != null)
        {
            playerController.OnAimingChanged += HandleAimingChanged;
        }
    }

    /// <summary>
    /// Fuerza la rotación de la cámara a valores específicos.
    /// </summary>
    public void SetRotation(float newYaw, float newPitch)
    {
        yaw = newYaw;
        pitch = Mathf.Clamp(newPitch, minPitch, maxPitch);
    }

    /// <summary>
    /// Multiplicador actual aplicado a las sensibilidades base.
    /// </summary>
    public float SensitivityMultiplier =>
        PlayerPrefs.GetFloat(SENSITIVITY_PREF_KEY, DEFAULT_SENSITIVITY_MULTIPLIER);

    /// <summary>
    /// Escala la sensibilidad horizontal y vertical respecto a los valores
    /// configurados en el inspector y persiste el multiplicador en PlayerPrefs.
    /// </summary>
    public void SetSensitivityMultiplier(float multiplier)
    {
        multiplier = Mathf.Max(multiplier, 0.01f);
        horizontalSensitivity = baseHorizontalSensitivity * multiplier;
        verticalSensitivity = baseVerticalSensitivity * multiplier;
        PlayerPrefs.SetFloat(SENSITIVITY_PREF_KEY, multiplier);
    }

    private void ApplySavedSensitivity()
    {
        float multiplier = PlayerPrefs.GetFloat(SENSITIVITY_PREF_KEY, DEFAULT_SENSITIVITY_MULTIPLIER);
        horizontalSensitivity = baseHorizontalSensitivity * multiplier;
        verticalSensitivity = baseVerticalSensitivity * multiplier;
    }

    /// <summary>
    /// Activa el modo focus: la cámara lerpea suavemente hacia un punto
    /// que mira al objetivo especificado. Dispara OnFocusReached al llegar.
    /// </summary>
    public void StartFocus(Transform focusObject)
    {
        if (focusObject == null)
        {
            Debug.LogWarning("[CameraController] StartFocus llamado con focusObject null.");
            return;
        }

        focusTarget = focusObject;
        focusPoseTarget = null;
        isFocusing = true;
        hasFocusArrived = false;
        isReturning = false;
        focusPositionVelocity = Vector3.zero;

        Debug.Log($"[CameraController] Focus iniciado hacia '{focusObject.name}'.");
    }

    /// <summary>
    /// Activa el modo focus usando la pose EXACTA (posición + rotación) de un
    /// Transform colocado por el diseñador en la escena.
    /// La cámara lerpea hacia esa pose con SmoothDamp y dispara OnFocusReached al llegar.
    /// </summary>
    public void StartFocusAtPose(Transform poseTarget)
    {
        if (poseTarget == null)
        {
            Debug.LogWarning("[CameraController] StartFocusAtPose llamado con poseTarget null.");
            return;
        }

        focusPoseTarget = poseTarget;
        focusTarget = null;
        isFocusing = true;
        hasFocusArrived = false;
        isReturning = false;
        focusPositionVelocity = Vector3.zero;

        Debug.Log($"[CameraController] Focus (pose) iniciado hacia '{poseTarget.name}'.");
    }

    /// <summary>
    /// Sale del modo focus. La cámara lerpea suavemente de vuelta
    /// a la posición orbital, sincronizando yaw/pitch para evitar snaps.
    /// </summary>
    public void StopFocus()
    {
        if (!isFocusing && !hasFocusArrived)
            return;

        // Sincronizar yaw/pitch con la rotación actual antes de calcular destino orbital
        SyncYawPitchFromCurrentRotation();

        isFocusing = false;
        hasFocusArrived = false;
        focusTarget = null;
        focusPoseTarget = null;
        focusPositionVelocity = Vector3.zero;

        // Activar retorno suave en vez de devolver control inmediatamente
        isReturning = true;
        returnPositionVelocity = Vector3.zero;

        Debug.Log("[CameraController] Focus terminado, iniciando retorno suave a orbital.");
    }

    /// <summary>Indica si la cámara está en modo focus.</summary>
    public bool IsFocusing => isFocusing;

    /// <summary>Indica si la cámara está retornando desde focus a orbital.</summary>
    public bool IsReturning => isReturning;

    /// <summary>Indica si la cámara está en modo LookAt Override.</summary>
    public bool IsLookAtOverrideActive => isLookAtOverrideActive;

    /// <summary>
    /// Activa el modo seguimiento de proyectil.
    /// La cámara abandona el modo orbital y sigue al proyectil desde atrás.
    /// Llamado por TorchProjectile al entrar en estado Flying.
    /// </summary>
    /// <param name="projectile">Transform del proyectil a seguir.</param>
    /// <param name="followDistance">Distancia de la cámara detrás del proyectil.</param>
    /// <param name="heightOffset">Offset vertical sobre el proyectil.</param>
    /// <param name="transitionSpeed">Velocidad de la transición suave.</param>
    public void EnterProjectileFollow(Transform projectile, float followDistance, float heightOffset, float transitionSpeed)
    {
        if (projectile == null)
        {
            Debug.LogWarning("[CameraController] EnterProjectileFollow llamado con projectile null.");
            return;
        }

        projectileTarget = projectile;
        projectileFollowDistance = followDistance;
        projectileHeightOffset = heightOffset;
        projectileTransitionSpeed = transitionSpeed;
        projectileExitVelocity = Vector3.zero;

        // El modo proyectil toma el control: cancelar cualquier focus o retorno
        // pendiente. En LateUpdate esos modos se evalúan ANTES que el proyectil,
        // así que si quedaran activos (p.ej. relanzar durante el retorno del
        // intento anterior — ExitProjectileFollow siempre deja isReturning=true)
        // la cámara volaría hacia el jugador mientras el proyectil se aleja, y
        // al completar el retorno daría un latigazo brutal hacia el proyectil.
        isFocusing = false;
        hasFocusArrived = false;
        focusTarget = null;
        focusPoseTarget = null;
        focusPositionVelocity = Vector3.zero;
        isReturning = false;
        returnPositionVelocity = Vector3.zero;

        // Sincronizar yaw/pitch para que la salida no tenga snap
        SyncYawPitchFromCurrentRotation();

        isFollowingProjectile = true;

        Debug.Log($"[CameraController] Modo proyectil activado → '{projectile.name}'.");
    }

    /// <summary>
    /// Desactiva el modo seguimiento de proyectil.
    /// La cámara inicia un retorno suave a la posición orbital del jugador.
    /// Llamado por TorchProjectile al entrar en estado Dead.
    /// </summary>
    public void ExitProjectileFollow()
    {
        if (!isFollowingProjectile)
            return;

        isFollowingProjectile = false;
        projectileTarget = null;
        projectileExitVelocity = Vector3.zero;

        // Sincronizar yaw/pitch y activar retorno suave (igual que StopFocus)
        SyncYawPitchFromCurrentRotation();
        isReturning = true;
        returnPositionVelocity = Vector3.zero;

        Debug.Log("[CameraController] Modo proyectil desactivado, iniciando retorno a orbital.");
    }

    /// <summary>
    /// Activa el modo LookAt Override: la cámara se posiciona en OTS
    /// relativo al jugador pero rota automáticamente para mirar al target.
    /// Ideal para cinemáticas donde el jugador observa un objeto en movimiento.
    /// </summary>
    /// <param name="lookTarget">Transform al que la cámara debe mirar.</param>
    /// <param name="rotationSpeed">Velocidad del lerp de rotación (default 5).</param>
    public void StartLookAtOverride(Transform lookTarget, float rotationSpeed = 5f)
    {
        if (lookTarget == null)
        {
            Debug.LogWarning("[CameraController] StartLookAtOverride llamado con lookTarget null.");
            return;
        }

        lookAtOverrideTarget = lookTarget;
        lookAtRotationSpeed = rotationSpeed;
        isLookAtOverrideActive = true;

        // Forzar modo OTS para que la posición sea la de apuntado
        isInOTSMode = true;
    }

    /// <summary>
    /// Desactiva el modo LookAt Override y devuelve el control normal.
    /// </summary>
    public void StopLookAtOverride()
    {
        isLookAtOverrideActive = false;
        lookAtOverrideTarget = null;
    }
}