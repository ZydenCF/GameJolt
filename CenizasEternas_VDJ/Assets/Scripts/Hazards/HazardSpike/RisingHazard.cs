using UnityEngine;

/// <summary>
/// Hazard que sube y baja en ciclos verticales.
/// Al subir, cualquier contacto con el jugador aplica daño sin knockback.
/// Flujo: Idle → Warning (temblor) → Rising (sube rápido) → Holding (espera arriba) → Falling (baja lento) → Cooldown → Idle.
/// 
/// SETUP:
/// - Requiere un Rigidbody (kinematic, sin gravedad) para que OnTriggerEnter funcione con CharacterController.
/// - Requiere un Collider marcado como trigger (la zona de daño).
/// - El jugador debe tener el tag "Player" y un componente que implemente IDamageable.
/// - Ajustar riseHeight, riseSpeed y fallSpeed en el Inspector.
/// 
/// NOTA: El daño se aplica sin knockback usando DamageInfo(amount).
/// Los i-frames de PlayerHealth evitan daño repetido, así que no se necesita cooldown interno.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(Collider))]
public class RisingHazard : MonoBehaviour
{
    // ─── Configuración de ciclo ──────────────────────────────────

    [Header("Ciclo")]
    [Tooltip("Tiempo de espera en posición baja antes de iniciar el warning.")]
    [SerializeField] private float idleDuration = 3f;

    [Tooltip("Duración del temblor de advertencia antes de subir.")]
    [SerializeField] private float warningDuration = 0.8f;

    [Tooltip("Tiempo que permanece arriba antes de bajar.")]
    [SerializeField] private float holdDuration = 1.5f;

    [Tooltip("Tiempo de espera en posición baja después de caer, antes de reiniciar el ciclo.")]
    [SerializeField] private float cooldownDuration = 1f;

    // ─── Configuración de movimiento ─────────────────────────────

    [Header("Movimiento")]
    [Tooltip("Altura máxima que sube el hazard desde su posición de reposo.")]
    [SerializeField] private float riseHeight = 3f;

    [Tooltip("Velocidad al subir (unidades/segundo). Valor alto = abrupto.")]
    [SerializeField] private float riseSpeed = 12f;

    [Tooltip("Velocidad al bajar (unidades/segundo). Valor bajo = lento/amenazante.")]
    [SerializeField] private float fallSpeed = 2f;

    // ─── Configuración de shake ──────────────────────────────────

    [Header("Shake (Warning)")]
    [Tooltip("Intensidad del temblor durante el warning.")]
    [SerializeField] private float shakeIntensity = 0.04f;

    [Tooltip("Frecuencia del temblor (ciclos por segundo).")]
    [SerializeField] private float shakeFrequency = 30f;

    // ─── Configuración de daño ───────────────────────────────────

    [Header("Daño")]
    [Tooltip("Cantidad de daño al contacto.")]
    [SerializeField] private int damage = 1;

    // ─── Audio (opcional) ────────────────────────────────────────

    [Header("Audio (Opcional)")]
    [Tooltip("Emisor de sonido para efectos.")]
    [SerializeField] private SFXEmitter sfxEmitter;

    [Tooltip("Sonido de advertencia (temblor).")]
    [SerializeField] private AudioEventSO warningSound;

    [Tooltip("Sonido al subir.")]
    [SerializeField] private AudioEventSO riseSound;

    // ─── Estado interno ──────────────────────────────────────────

    private enum HazardState
    {
        Idle,
        Warning,
        Rising,
        Holding,
        Falling,
        Cooldown
    }

    private HazardState currentState = HazardState.Idle;
    private float stateTimer;

    private Rigidbody rb;
    private Vector3 startPosition;
    private Vector3 peakPosition;

    // ─── Lifecycle ───────────────────────────────────────────────

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        startPosition = transform.position;
        peakPosition = startPosition + Vector3.up * riseHeight;
    }

    private void Update()
    {
        switch (currentState)
        {
            case HazardState.Idle:
                UpdateIdle();
                break;
            case HazardState.Warning:
                UpdateWarning();
                break;
            case HazardState.Holding:
                UpdateHolding();
                break;
            case HazardState.Cooldown:
                UpdateCooldown();
                break;
        }
    }

    private void FixedUpdate()
    {
        switch (currentState)
        {
            case HazardState.Rising:
                FixedUpdateRising();
                break;
            case HazardState.Falling:
                FixedUpdateFalling();
                break;
        }
    }

    // ─── Detección de daño (trigger + Rigidbody kinematic) ───────

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        IDamageable damageable = other.GetComponent<IDamageable>();
        if (damageable == null)
            return;

        // Daño sin knockback
        DamageInfo damageInfo = new DamageInfo(damage);
        damageable.TakeDamage(damageInfo);

        Debug.Log($"[RisingHazard] Daño aplicado al jugador: {damage}");
    }

    // ─── Transiciones de estado ──────────────────────────────────

    private void EnterIdle()
    {
        currentState = HazardState.Idle;
        stateTimer = 0f;
    }

    private void EnterWarning()
    {
        currentState = HazardState.Warning;
        stateTimer = 0f;

        if (sfxEmitter != null && warningSound != null)
        {
            sfxEmitter.Play(warningSound);
        }

        Debug.Log("[RisingHazard] → Warning");
    }

    private void EnterRising()
    {
        currentState = HazardState.Rising;

        // Restaurar posición exacta antes de subir (limpiar shake)
        rb.MovePosition(startPosition);

        if (sfxEmitter != null && riseSound != null)
        {
            sfxEmitter.Play(riseSound);
        }

        Debug.Log("[RisingHazard] → Rising");
    }

    private void EnterHolding()
    {
        currentState = HazardState.Holding;
        stateTimer = 0f;

        // Asegurar posición exacta en el pico
        rb.MovePosition(peakPosition);

        Debug.Log("[RisingHazard] → Holding");
    }

    private void EnterFalling()
    {
        currentState = HazardState.Falling;

        Debug.Log("[RisingHazard] → Falling");
    }

    private void EnterCooldown()
    {
        currentState = HazardState.Cooldown;
        stateTimer = 0f;

        // Asegurar posición exacta de reposo
        rb.MovePosition(startPosition);

        Debug.Log("[RisingHazard] → Cooldown");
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

        // Shake sinusoidal en ejes X y Z (perpendicular al movimiento vertical)
        float offsetX = Mathf.Sin(Time.time * shakeFrequency) * shakeIntensity;
        float offsetZ = Mathf.Cos(Time.time * shakeFrequency * 0.9f) * shakeIntensity;

        Vector3 shakeOffset = new Vector3(offsetX, 0f, offsetZ);
        rb.MovePosition(startPosition + shakeOffset);

        if (stateTimer >= warningDuration)
        {
            EnterRising();
        }
    }

    private void UpdateHolding()
    {
        stateTimer += Time.deltaTime;

        if (stateTimer >= holdDuration)
        {
            EnterFalling();
        }
    }

    private void FixedUpdateRising()
    {
        Vector3 newPosition = Vector3.MoveTowards(
            rb.position,
            peakPosition,
            riseSpeed * Time.fixedDeltaTime
        );

        rb.MovePosition(newPosition);

        if (Vector3.Distance(newPosition, peakPosition) < 0.01f)
        {
            EnterHolding();
        }
    }

    private void FixedUpdateFalling()
    {
        Vector3 newPosition = Vector3.MoveTowards(
            rb.position,
            startPosition,
            fallSpeed * Time.fixedDeltaTime
        );

        rb.MovePosition(newPosition);

        if (Vector3.Distance(newPosition, startPosition) < 0.01f)
        {
            EnterCooldown();
        }
    }

    private void UpdateCooldown()
    {
        stateTimer += Time.deltaTime;

        if (stateTimer >= cooldownDuration)
        {
            EnterIdle();
        }
    }

    // ─── Debug ───────────────────────────────────────────────────

    private void OnDrawGizmos()
    {
        Vector3 origin = Application.isPlaying ? startPosition : transform.position;
        Vector3 peak = origin + Vector3.up * riseHeight;

        // Posición de reposo
        Gizmos.color = new Color(0.2f, 0.8f, 0.2f, 0.5f);
        Gizmos.DrawWireCube(origin, transform.localScale);

        // Posición máxima
        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.5f);
        Gizmos.DrawWireCube(peak, transform.localScale);

        // Línea de trayectoria
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(origin, peak);
        Gizmos.DrawWireSphere(peak, 0.15f);

        // Estado actual en play mode
        if (Application.isPlaying)
        {
            Gizmos.color = currentState switch
            {
                HazardState.Warning => Color.yellow,
                HazardState.Rising => Color.red,
                HazardState.Holding => Color.magenta,
                HazardState.Falling => Color.cyan,
                HazardState.Cooldown => Color.gray,
                _ => Color.green
            };
            Gizmos.DrawWireCube(transform.position, transform.localScale * 1.02f);
        }
    }
}