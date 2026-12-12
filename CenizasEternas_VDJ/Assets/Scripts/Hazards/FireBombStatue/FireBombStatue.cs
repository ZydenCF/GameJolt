using UnityEngine;

/// <summary>
/// Estatua estática que dispara bolas de fuego al jugador.
/// Detecta al jugador por rango, verifica línea de visión con raycast,
/// y dispara proyectiles del pool compartido (FireballPool).
/// 
/// SETUP:
/// - Colocar en la estatua.
/// - Asignar el firePoint (Transform hijo desde donde sale la bola de fuego).
/// - Debe existir un FireballPool en la escena.
/// - Configurar detectionRadius, fireCooldown y projectileSpeed.
/// - La estatua es invulnerable (no implementa IDamageable).
/// </summary>
public class FireBombStatue : MonoBehaviour
{
    [Header("Detección")]
    [Tooltip("Radio de detección del jugador.")]
    [SerializeField] private float detectionRadius = 15f;

    [Tooltip("Layer del jugador para detección.")]
    [SerializeField] private LayerMask playerLayer;

    [Tooltip("Layers que bloquean la línea de visión (paredes, suelo, etc).")]
    [SerializeField] private LayerMask lineOfSightBlockers;

    [Header("Look At Player")]
    [Tooltip("¿Debe rotar la estatua hacia el jugador cuando está en rango?")]
    [SerializeField] private bool lookAtPlayer = true;

    [Tooltip("Velocidad de rotación suavizada hacia el jugador.")]
    [SerializeField, Min(0.1f)] private float lookAtSpeed = 2f;

    [Header("Disparo")]
    [Tooltip("Punto desde donde se lanza la bola de fuego.")]
    [SerializeField] private Transform firePoint;

    [Tooltip("Tiempo entre disparos (segundos). Solo cuenta mientras el jugador está en rango.")]
    [SerializeField] private float fireCooldown = 2f;

    [Tooltip("Velocidad del proyectil.")]
    [SerializeField] private float projectileSpeed = 15f;

    [Header("Audio (Opcional)")]
    [SerializeField] private SFXEmitter sfxEmitter;
    [SerializeField] private AudioEventSO fireSound;

    [Tooltip("Sonido de anticipación al empezar a cargar el próximo disparo (windup). Se reproduce una vez al iniciar cada ciclo de carga -- justo cuando arranca la emission de 0, no durante toda la carga.")]
    [SerializeField] private AudioEventSO anticipationSound;

    [Header("Emissive de carga (Opcional)")]
    [Tooltip("Renderers cuyo material tiene una propiedad de emission que sube de 0 a 1 mientras la estatua se prepara para el próximo disparo (todo el cooldown cuenta como 'carga'), y vuelve a 0 justo al disparar.")]
    [SerializeField] private Renderer[] emissiveRenderers;

    [Tooltip("Nombre de la propiedad de color de emission en el shader.")]
    [SerializeField] private string emissionColorPropertyName = "_EmissionColor";

    [Tooltip("Color de emission a intensidad máxima (1). Se multiplica por la intensidad 0-1 actual.")]
    [ColorUsage(true, true)]
    [SerializeField] private Color emissionColor = Color.red;

    // ─── Estado interno ──────────────────────────────────────────

    private Transform playerTransform;
    private float cooldownTimer;
    private bool playerInRange;

    // Buffer para detección sin allocations
    private readonly Collider[] detectionBuffer = new Collider[1];

    private MaterialPropertyBlock propertyBlock;
    private int emissionColorId;

    // ─── Lifecycle ───────────────────────────────────────────────

    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();
        emissionColorId = Shader.PropertyToID(emissionColorPropertyName);
    }

    private void Start()
    {
        // Arrancar apagada: la estatua todavía no empezó a cargar ningún disparo.
        SetEmissionIntensity(0f);
    }

    private void Update()
    {
        CheckPlayerInRange();

        if (!playerInRange)
        {
            // Estatua "dormida": sin jugador detectado, no hay carga en curso.
            SetEmissionIntensity(0f);
            return;
        }

        // Rotar suavemente hacia el jugador si está activado
        HandleLookAtPlayer();

        cooldownTimer -= Time.deltaTime;

        // Progreso de carga: 0 justo después de disparar, sube a 1 al llegar al
        // próximo disparo. Reusa cooldownTimer directamente en vez de un timer aparte.
        float chargeProgress = fireCooldown > 0f ? 1f - Mathf.Clamp01(cooldownTimer / fireCooldown) : 1f;
        SetEmissionIntensity(chargeProgress);

        if (cooldownTimer <= 0f)
        {
            TryFire();
            cooldownTimer = fireCooldown;

            // Descarga inmediata al disparar; la próxima carga empieza desde 0 otra vez.
            SetEmissionIntensity(0f);
            PlayAnticipationSound();
        }
    }

    /// <summary>Sonido one-shot de anticipación al empezar a cargar el próximo disparo.</summary>
    private void PlayAnticipationSound()
    {
        if (sfxEmitter != null && anticipationSound != null)
            sfxEmitter.Play(anticipationSound);
    }

    /// <summary>
    /// Aplica la intensidad (0-1) al color de emission de todos los slots de
    /// material de emissiveRenderers, vía MaterialPropertyBlock (sin instanciar
    /// materiales). Mismo patrón que BreakableObject.SetColor.
    /// </summary>
    private void SetEmissionIntensity(float intensity)
    {
        if (emissiveRenderers == null || emissiveRenderers.Length == 0)
            return;

        Color scaledColor = emissionColor * intensity;

        for (int i = 0; i < emissiveRenderers.Length; i++)
        {
            Renderer renderer = emissiveRenderers[i];
            if (renderer == null)
                continue;

            int materialCount = renderer.sharedMaterials.Length;

            for (int slot = 0; slot < materialCount; slot++)
            {
                renderer.GetPropertyBlock(propertyBlock, slot);
                propertyBlock.SetColor(emissionColorId, scaledColor);
                renderer.SetPropertyBlock(propertyBlock, slot);
            }
        }
    }

    // ─── Rotación hacia el Jugador ───────────────────────────────

    private void HandleLookAtPlayer()
    {
        if (!lookAtPlayer || playerTransform == null) return;

        // Calcular dirección ignorando el eje Y para mantener la rotación puramente horizontal
        Vector3 direction = playerTransform.position - transform.position;
        direction.y = 0f;

        // Evitar errores si el jugador está exactamente encima del pivote de la estatua
        if (direction.sqrMagnitude < 0.001f) return;

        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * lookAtSpeed);
    }

    // ─── Detección ───────────────────────────────────────────────

    private void CheckPlayerInRange()
    {
        int hitCount = Physics.OverlapSphereNonAlloc(
            transform.position,
            detectionRadius,
            detectionBuffer,
            playerLayer,
            QueryTriggerInteraction.Ignore
        );

        if (hitCount > 0)
        {
            if (!playerInRange)
            {
                // Jugador acaba de entrar al rango
                playerInRange = true;
                playerTransform = detectionBuffer[0].transform;
                cooldownTimer = fireCooldown;
                PlayAnticipationSound();
            }
        }
        else
        {
            if (playerInRange)
            {
                // Jugador salió del rango
                playerInRange = false;
                playerTransform = null;
            }
        }
    }

    // ─── Disparo ─────────────────────────────────────────────────

    private void TryFire()
    {
        if (playerTransform == null)
            return;

        if (!HasLineOfSight())
            return;

        Fire();
    }

    private bool HasLineOfSight()
    {
        Vector3 origin = firePoint != null ? firePoint.position : transform.position;
        Vector3 toPlayer = playerTransform.position - origin;
        float distance = toPlayer.magnitude;

        // Raycast hacia el jugador, verificar si algo bloquea la vista
        bool blocked = Physics.Raycast(
            origin,
            toPlayer.normalized,
            distance,
            lineOfSightBlockers,
            QueryTriggerInteraction.Ignore
        );

        return !blocked;
    }

    private void Fire()
    {
        if (FireballPool.Instance == null)
        {
            Debug.LogWarning("[FireBombStatue] No se encontró FireballPool en la escena.", this);
            return;
        }

        Fireball fireball = FireballPool.Instance.Get();
        if (fireball == null)
            return;

        Vector3 origin = firePoint != null ? firePoint.position : transform.position;
        Vector3 direction = (playerTransform.position - origin).normalized;

        fireball.Launch(origin, direction, projectileSpeed);

        if (sfxEmitter != null && fireSound != null)
        {
            sfxEmitter.Play(fireSound);
        }
    }

    // ─── Debug ───────────────────────────────────────────────────

    private void OnDrawGizmosSelected()
    {
        // Radio de detección
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.2f);
        Gizmos.DrawWireSphere(transform.position, detectionRadius);

        // Punto de disparo
        if (firePoint != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(firePoint.position, 0.15f);

            // Línea hacia adelante del firePoint
            Gizmos.color = new Color(1f, 0.3f, 0f, 0.8f);
            Gizmos.DrawRay(firePoint.position, firePoint.forward * 2f);
        }

        // Línea de visión al jugador en play mode
        if (Application.isPlaying && playerInRange && playerTransform != null)
        {
            Vector3 origin = firePoint != null ? firePoint.position : transform.position;
            bool hasLOS = HasLineOfSight();

            Gizmos.color = hasLOS ? Color.green : Color.red;
            Gizmos.DrawLine(origin, playerTransform.position);
        }
    }
}