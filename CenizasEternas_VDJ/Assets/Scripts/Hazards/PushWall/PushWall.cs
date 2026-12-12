using UnityEngine;

/// <summary>
/// Pared que empuja al jugador hacia el vacío en ciclos.
/// Flujo: Idle → Warning (tiembla) → Pushing (avanza abruptamente) → Retracting (vuelve).
/// 
/// SETUP:
/// - Requiere un Rigidbody (kinematic, sin gravedad).
/// - Crear un GameObject hijo con un BoxCollider (trigger) que cubra el frente de la pared.
///   Este trigger detecta al jugador y le aplica empuje via PlayerMotor.MoveDirectly().
/// - El jugador debe tener el tag "Player".
/// - Asignar el pushDirection en el Inspector (la dirección hacia donde empuja).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PushWall : MonoBehaviour
{
    // ─── Configuración de ciclo ──────────────────────────────────

    [Header("Ciclo")]
    [Tooltip("Tiempo de espera en posición retraída antes de activarse.")]
    [SerializeField] private float idleDuration = 3f;

    [Tooltip("Duración del temblor de advertencia antes de empujar.")]
    [SerializeField] private float warningDuration = 0.8f;

    [Tooltip("Velocidad a la que la pared se extiende (unidades/segundo). Valor alto = abrupto.")]
    [SerializeField] private float pushSpeed = 20f;

    [Tooltip("Velocidad a la que la pared vuelve a su posición original.")]
    [SerializeField] private float retractSpeed = 5f;

    // ─── Configuración de empuje ─────────────────────────────────

    [Header("Empuje")]
    [Tooltip("Distancia total que recorre la pared al extenderse.")]
    [SerializeField] private float pushDistance = 5f;

    [Tooltip("Dirección local de empuje (normalizada internamente). Típicamente Vector3.forward.")]
    [SerializeField] private Vector3 pushDirectionLocal = Vector3.forward;

    // ─── Configuración de shake ──────────────────────────────────

    [Header("Shake (Warning)")]
    [Tooltip("Intensidad del temblor durante el warning.")]
    [SerializeField] private float shakeIntensity = 0.05f;

    [Tooltip("Frecuencia del temblor (ciclos por segundo).")]
    [SerializeField] private float shakeFrequency = 30f;

    // ─── Audio (opcional) ────────────────────────────────────────

    [Header("Audio (Opcional)")]
    [Tooltip("Emisor de sonido para efectos. Asignar si se desea audio.")]
    [SerializeField] private SFXEmitter sfxEmitter;

    [Tooltip("Sonido de advertencia (temblor).")]
    [SerializeField] private AudioEventSO warningSound;

    [Tooltip("Sonido al empujar.")]
    [SerializeField] private AudioEventSO pushSound;

    [Tooltip("Sonido al retraerse (regreso a la posición inicial).")]
    [SerializeField] private AudioEventSO retractSound;

    // ─── Estado interno ──────────────────────────────────────────

    private enum WallState
    {
        Idle,
        Warning,
        Pushing,
        Retracting
    }

    private WallState currentState = WallState.Idle;
    private float stateTimer;

    private Rigidbody rb;
    private Vector3 startPosition;
    private Vector3 targetPosition;
    private Vector3 pushDirectionWorld;

    // Referencia al jugador dentro del trigger para empujarlo
    private PlayerMotor playerInZone;

    // ─── Lifecycle ───────────────────────────────────────────────

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        startPosition = transform.position;
        pushDirectionWorld = transform.TransformDirection(pushDirectionLocal.normalized);
        targetPosition = startPosition + pushDirectionWorld * pushDistance;
    }

    private void OnEnable()
    {
        Debug.Log($"[PushWall] OnEnable - LevelManager.Instance es null: {LevelManager.Instance == null}");

        if (LevelManager.Instance != null)
        {
            LevelManager.Instance.OnPlayerRespawned += HandlePlayerRespawned;
        }
    }

    private void OnDisable()
    {
        if (LevelManager.Instance != null)
        {
            LevelManager.Instance.OnPlayerRespawned -= HandlePlayerRespawned;
        }
    }

    /// <summary>
    /// Limpia la referencia al jugador cuando hace respawn.
    /// El teletransporte no dispara OnTriggerExit, así que la referencia quedaría huérfana.
    /// </summary>
    private void HandlePlayerRespawned()
    {
        playerInZone = null;
    }

    private void Update()
    {
        switch (currentState)
        {
            case WallState.Idle:
                UpdateIdle();
                break;
            case WallState.Warning:
                UpdateWarning();
                break;
        }
    }

    private void FixedUpdate()
    {
        switch (currentState)
        {
            case WallState.Pushing:
                FixedUpdatePushing();
                break;
            case WallState.Retracting:
                FixedUpdateRetracting();
                break;
        }
    }

    /*
    // ─── Detección del jugador (trigger hijo) ────────────────────

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        PlayerMotor motor = other.GetComponentInParent<PlayerMotor>();
        if (motor != null)
        {
            playerInZone = motor;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        playerInZone = null;
    }
    */

    // ─── Detección del jugador (delegada a PushWallPlayerDetector) ─

    public void SetPlayerInZone(PlayerMotor motor)
    {
        playerInZone = motor;
    }

    public void ClearPlayerInZone()
    {
        playerInZone = null;
    }

    // ─── Transiciones de estado ──────────────────────────────────

    private void EnterIdle()
    {
        currentState = WallState.Idle;
        stateTimer = 0f;
    }

    private void EnterWarning()
    {
        currentState = WallState.Warning;
        stateTimer = 0f;

        if (sfxEmitter != null && warningSound != null)
        {
            sfxEmitter.Play(warningSound);
        }
    }

    private void EnterPushing()
    {
        currentState = WallState.Pushing;

        if (sfxEmitter != null && pushSound != null)
        {
            sfxEmitter.Play(pushSound);
        }
    }

    private void EnterRetracting()
    {
        currentState = WallState.Retracting;

        if (sfxEmitter != null && retractSound != null)
        {
            sfxEmitter.Play(retractSound);
        }
    }

    // ─── Updates por estado ──────────────────────────────────────

    private void UpdateIdle()
    {
        stateTimer += Time.deltaTime;

        if (stateTimer >= idleDuration)
        {
            EnterWarning();
        }
    }

    private void UpdateWarning()
    {
        stateTimer += Time.deltaTime;

        // Shake sinusoidal similar a CrumblingPlatform
        float offsetX = Mathf.Sin(Time.time * shakeFrequency) * shakeIntensity;
        float offsetZ = Mathf.Cos(Time.time * shakeFrequency * 0.9f) * shakeIntensity;

        // Aplicar shake perpendicular a la dirección de empuje para que se vea natural
        Vector3 perpendicular = Vector3.Cross(pushDirectionWorld, Vector3.up).normalized;
        Vector3 shakeOffset = perpendicular * offsetX + Vector3.up * offsetZ;

        rb.MovePosition(startPosition + shakeOffset);

        if (stateTimer >= warningDuration)
        {
            // Restaurar posición exacta antes de empujar
            rb.MovePosition(startPosition);
            EnterPushing();
        }
    }

    private void FixedUpdatePushing()
    {
        Vector3 newPosition = Vector3.MoveTowards(
            rb.position,
            targetPosition,
            pushSpeed * Time.fixedDeltaTime
        );

        // Calcular delta para empujar al jugador
        Vector3 delta = newPosition - rb.position;

        rb.MovePosition(newPosition);

        // Empujar al jugador si está en la zona
        if (playerInZone != null && delta.sqrMagnitude > 0.0001f)
        {
            playerInZone.MoveDirectly(delta);
        }

        // Verificar si llegó al destino
        if (Vector3.Distance(newPosition, targetPosition) < 0.01f)
        {
            EnterRetracting();
        }
    }

    private void FixedUpdateRetracting()
    {
        Vector3 newPosition = Vector3.MoveTowards(
            rb.position,
            startPosition,
            retractSpeed * Time.fixedDeltaTime
        );

        rb.MovePosition(newPosition);

        if (Vector3.Distance(newPosition, startPosition) < 0.01f)
        {
            rb.MovePosition(startPosition);
            EnterIdle();
        }
    }

    // ─── Debug ───────────────────────────────────────────────────

    private void OnDrawGizmos()
    {
        Vector3 origin = Application.isPlaying ? startPosition : transform.position;
        Vector3 direction = Application.isPlaying
            ? pushDirectionWorld
            : transform.TransformDirection(pushDirectionLocal.normalized);
        Vector3 end = origin + direction * pushDistance;

        // Posición de reposo
        Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.5f);
        Gizmos.DrawWireCube(origin, transform.localScale);

        // Posición extendida
        Gizmos.color = new Color(1f, 0.3f, 0.1f, 0.5f);
        Gizmos.DrawWireCube(end, transform.localScale);

        // Flecha de dirección
        Gizmos.color = Color.red;
        Gizmos.DrawLine(origin, end);
        Gizmos.DrawWireSphere(end, 0.2f);

        // Estado actual en play mode
        if (Application.isPlaying)
        {
            Gizmos.color = currentState switch
            {
                WallState.Warning => Color.yellow,
                WallState.Pushing => Color.red,
                WallState.Retracting => Color.cyan,
                _ => Color.gray
            };
            Gizmos.DrawWireCube(transform.position, transform.localScale * 1.02f);
        }
    }
}