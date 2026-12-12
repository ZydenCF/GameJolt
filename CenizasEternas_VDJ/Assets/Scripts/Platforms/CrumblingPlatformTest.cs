using UnityEngine;

/// <summary>
/// Plataforma que colapsa al ser pisada por el jugador.
/// Flujo: Jugador la pisa → Warning (tiembla + se pone roja) → Colapsa (animación Desarmado) → Respawn (animación Armado con parpadeo).
/// 
/// SETUP:
/// - El root debe tener los Colliders sólidos que sostienen al jugador.
/// - El root debe tener un Animator con el controller de la plataforma.
/// - Los MeshRenderers viven en los hijos (piezas del FBX).
/// - Agregar un child con un BoxCollider (trigger) en la parte superior para detectar al jugador.
/// - La plataforma debe estar en el layer "Ground".
/// - El jugador debe tener el tag "Player".
/// - Agregar un Animation Event al final del clip "Armado" que llame a OnRespawnAnimationComplete().
/// </summary>
public class CrumblingPlatformTest : MonoBehaviour
{
    // ─── Nombres de parámetros del Animator ─────────────────────
    private static readonly int AnimDesarmado = Animator.StringToHash("Desarmado");
    private static readonly int AnimArmado = Animator.StringToHash("Armado");

    [Header("Tiempos")]
    [Tooltip("Segundos de warning antes de colapsar (tiembla + se pone roja).")]
    [SerializeField] private float warningDuration = 1f;

    [Tooltip("Segundos que tarda en reaparecer después de colapsar.")]
    [SerializeField] private float respawnDelay = 3f;

    [Header("Shake")]
    [Tooltip("Intensidad del temblor durante el warning.")]
    [SerializeField] private float shakeIntensity = 0.05f;

    [Tooltip("Frecuencia del temblor (ciclos por segundo).")]
    [SerializeField] private float shakeFrequency = 25f;

    [Header("Color")]
    [Tooltip("Color de warning al que transiciona la plataforma.")]
    [SerializeField] private Color warningColor = Color.red;

    [Tooltip("Nombre de la propiedad de color en el shader.")]
    [SerializeField] private string colorPropertyName = "_BaseColor";

    [Header("Parpadeo de Respawn")]
    [Tooltip("Si está activo, la plataforma parpadea al reaparecer (Blink Duration/Blink Count). Si está desactivo, reaparece sin parpadear -- útil para tener plataformas con y sin este efecto en el mismo nivel.")]
    [SerializeField] private bool blinkOnRespawn = true;

    [Tooltip("Duración total del parpadeo al reaparecer (debe ser <= duración del clip Armado).")]
    [SerializeField] private float blinkDuration = 0.6f;

    [Tooltip("Cantidad de parpadeos durante el respawn.")]
    [SerializeField] private int blinkCount = 4;

    [Header("Respawn Seguro")]
    [Tooltip("Margen extra (en unidades) alrededor del volumen sólido para detectar si el jugador está encima antes de reaparecer. Si el jugador ocupa el volumen, el respawn se pospone hasta que se aparte, evitando que el collider rematerialice dentro del jugador.")]
    [SerializeField] private float respawnClearanceMargin = 0.5f;

    [Header("Comportamiento de eventos")]
    [Tooltip("Si es true, la plataforma no reaparece tras colapsar. Usado por LevelEvent1.")]
    [SerializeField] private bool noRespawn = false;

    [Header("Puzzle (Opcional)")]
    [Tooltip("Si es true, la plataforma arranca desarmada (colapsada, sin colliders) y solo se rearma cuando un puzzle llama a Rearm(). Usado por CrumblingPlatformRearmSolve.")]
    [SerializeField] private bool startDisarmed = false;

    [Header("Audio (Opcional)")]
    [Tooltip("Emisor de sonido para efectos. Asignar si se desea audio.")]
    [SerializeField] private SFXEmitter sfxEmitter;

    [Tooltip("Sonido mientras la plataforma se desmorona (warning/temblor).")]
    [SerializeField] private AudioEventSO crumbleSound;

    [Tooltip("Sonido cuando la plataforma se rearma (respawn).")]
    [SerializeField] private AudioEventSO respawnSound;

    [Header("VFX (Opcional)")]
    [Tooltip("Prefab de partículas (ej: Crumble Rocks Plane) que se instancia apenas empieza el warning/temblor de la plataforma.")]
    [SerializeField] private GameObject crumbleEffectPrefab;

    [Tooltip("Desplazamiento aplicado a la posición de spawn del efecto, relativo a este GameObject.")]
    [SerializeField] private Vector3 crumbleEffectOffset = new Vector3(0f, 0.1f, 0f);

    // ─── Estado interno ─────────────────────────────────────────

    private enum PlatformState
    {
        Idle,
        Warning,
        Collapsed,
        Respawning
    }

    private PlatformState currentState = PlatformState.Idle;
    private float stateTimer;

    // Plataforma esperando el rearm de un puzzle (ver startDisarmed)
    private bool isDisarmed;

    // ─── Referencias cacheadas ──────────────────────────────────

    private Animator platformAnimator;
    private MeshRenderer[] childRenderers;
    private Collider[] colliders;
    private BoxCollider solidBox;
    private Vector3 originalLocalPosition;
    private Color originalColor;
    private MaterialPropertyBlock propertyBlock;
    private int colorPropertyId;

    // ─── Parpadeo ───────────────────────────────────────────────

    private float blinkTimer;
    private float blinkInterval;

    // ─── Lifecycle ──────────────────────────────────────────────

    private void Awake()
    {
        platformAnimator = GetComponent<Animator>();

        // Obtener todos los renderers de los hijos (las piezas del FBX)
        childRenderers = GetComponentsInChildren<MeshRenderer>();

        // Los colliders sólidos viven en el root
        colliders = GetComponents<Collider>();

        // Cachear el BoxCollider sólido (no-trigger) del root para el chequeo de
        // respawn seguro (ver IsPlayerBlockingRespawn).
        for (int i = 0; i < colliders.Length; i++)
        {
            if (!colliders[i].isTrigger && colliders[i] is BoxCollider box)
            {
                solidBox = box;
                break;
            }
        }

        // El Rigidbody del root DEBE ser kinemático: la plataforma se mueve por
        // animación/transform (shake) y sus colliders se activan/desactivan al
        // colapsar y reaparecer. Con un Rigidbody dinámico, reactivar el collider
        // sólido mientras está solapado con el CharacterController del jugador hace
        // que la física resuelva la interpenetración lanzando la plataforma
        // ("sale volando"). Forzarlo en código cubre también las copias creadas
        // directamente en escena (no instancias del prefab).
        if (TryGetComponent<Rigidbody>(out Rigidbody body))
        {
            body.isKinematic = true;
        }

        originalLocalPosition = transform.localPosition;

        propertyBlock = new MaterialPropertyBlock();
        colorPropertyId = Shader.PropertyToID(colorPropertyName);

        // Obtener el color original del primer renderer disponible
        if (childRenderers.Length > 0)
        {
            originalColor = childRenderers[0].sharedMaterial.GetColor(colorPropertyId);
        }
    }

    private void Start()
    {
        if (!startDisarmed)
            return;

        // Arrancar desarmada: saltar directo al FINAL del estado "Desarmado"
        // (normalizedTime = 1) para que aparezca ya destruida, sin reproducir
        // la animación de derrumbe al cargar la escena.
        // Requiere que el estado del Animator se llame igual que el trigger.
        isDisarmed = true;
        currentState = PlatformState.Collapsed;
        SetCollidersActive(false);
        platformAnimator.Play(AnimDesarmado, 0, 1f);
    }

    private void Update()
    {
        switch (currentState)
        {
            case PlatformState.Warning:
                UpdateWarning();
                break;
            case PlatformState.Collapsed:
                UpdateCollapsed();
                break;
            case PlatformState.Respawning:
                UpdateRespawning();
                break;
        }
    }

    // ─── Detección del jugador ──────────────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        if (currentState != PlatformState.Idle)
            return;

        if (!other.CompareTag("Player"))
            return;

        EnterWarning();
    }

    // ─── Transiciones de estado ─────────────────────────────────

    private void EnterWarning()
    {
        currentState = PlatformState.Warning;
        stateTimer = 0f;

        if (sfxEmitter != null && crumbleSound != null)
        {
            sfxEmitter.Play(crumbleSound);
        }

        // Dispara el VFX de rocas/polvo apenas arranca el temblor de warning,
        // igual que el sonido de arriba.
        if (crumbleEffectPrefab != null)
        {
            // [Cambio 03/07] Quaternion.identity forzaba la rotación a cero,
            // ignorando cómo estaba armado el prefab en el editor (por eso
            // Crumble Rocks Plane aparecía vertical en vez de horizontal).
            // VfxUtility.SpawnAutoDestroyingEffect(crumbleEffectPrefab, transform.position + crumbleEffectOffset, Quaternion.identity);
            VfxUtility.SpawnAutoDestroyingEffect(crumbleEffectPrefab, transform.position + crumbleEffectOffset, crumbleEffectPrefab.transform.rotation);
        }
    }

    private void EnterCollapsed()
    {
        currentState = PlatformState.Collapsed;
        stateTimer = 0f;

        // Restaurar posición antes de colapsar (el shake la movió)
        transform.localPosition = originalLocalPosition;

        // Restaurar color original antes de que la animación tome control visual
        SetColor(originalColor);

        // Deshabilitar colisiones para que el jugador no pueda pararse en la plataforma caída
        SetCollidersActive(false);

        // Disparar la animación de desmoronamiento
        platformAnimator.SetTrigger(AnimDesarmado);
    }

    private void EnterRespawning()
    {
        currentState = PlatformState.Respawning;
        blinkTimer = 0f;
        blinkInterval = blinkDuration / (blinkCount * 2f);

        // Disparar la animación de armado
        platformAnimator.SetTrigger(AnimArmado);

        if (sfxEmitter != null && respawnSound != null)
        {
            sfxEmitter.Play(respawnSound);
        }
    }

    private void EnterIdle()
    {
        currentState = PlatformState.Idle;

        // Asegurar que todos los renderers queden visibles
        SetRenderersActive(true);

        // Re-habilitar colisiones
        SetCollidersActive(true);

        // Restaurar color original
        SetColor(originalColor);

        transform.localPosition = originalLocalPosition;
    }

    // ─── Updates por estado ─────────────────────────────────────

    private void UpdateWarning()
    {
        stateTimer += Time.deltaTime;
        float t = stateTimer / warningDuration;

        // Shake sinusoidal
        float offsetX = Mathf.Sin(Time.time * shakeFrequency) * shakeIntensity;
        float offsetZ = Mathf.Cos(Time.time * shakeFrequency * 0.9f) * shakeIntensity;
        transform.localPosition = originalLocalPosition + new Vector3(offsetX, 0f, offsetZ);

        // Lerp de color hacia el warning en todos los renderers
        Color currentColor = Color.Lerp(originalColor, warningColor, t);
        SetColor(currentColor);

        if (stateTimer >= warningDuration)
        {
            EnterCollapsed();
        }
    }

    private void UpdateCollapsed()
    {
        // No reaparecer si el colapso es permanente o si espera el rearm de un puzzle
        if (noRespawn || isDisarmed)
            return;

        stateTimer += Time.deltaTime;

        if (stateTimer >= respawnDelay)
        {
            // Respawn seguro: si el jugador está parado justo donde reaparece la
            // plataforma, posponer hasta que se aparte. Sin esto, el collider sólido
            // se reactivaría dentro del jugador y la física lo empujaría (o empujaría
            // al jugador). El timer ya venció, así que se reintenta cada frame.
            if (IsPlayerBlockingRespawn())
                return;

            EnterRespawning();
        }
    }

    private void UpdateRespawning()
    {
        // Sin parpadeo: los renderers ya quedaron visibles desde Collapsed
        // (nunca se ocultan ahí, solo la animación los mueve), así que no hay
        // nada que alternar -- simplemente no los tocamos.
        if (!blinkOnRespawn)
            return;

        blinkTimer += Time.deltaTime;

        // Alternar visibilidad de todos los renderers hijos
        int blinkIndex = Mathf.FloorToInt(blinkTimer / blinkInterval);
        SetRenderersActive(blinkIndex % 2 == 0);
    }

    // ─── Animation Event ─────────────────────────────────────────

    /// <summary>
    /// Llamado por Animation Event al final del clip "Armado".
    /// Finaliza el respawn y devuelve la plataforma al estado Idle.
    /// </summary>
    public void OnRespawnAnimationComplete()
    {
        if (currentState != PlatformState.Respawning)
            return;

        EnterIdle();
    }

    // ─── Helpers ────────────────────────────────────────────────

    /// <summary>
    /// Indica si el jugador está dentro (o dentro del margen de) el volumen sólido
    /// de la plataforma. Se usa para posponer el respawn y no rematerializar el
    /// collider dentro del jugador. Usa el jugador registrado en GameManager; si no
    /// hay jugador o no se cacheó el box sólido, no bloquea (reaparece igual).
    /// </summary>
    private bool IsPlayerBlockingRespawn()
    {
        if (solidBox == null)
            return false;

        Transform player = GameManager.Instance != null ? GameManager.Instance.PlayerTransform : null;
        if (player == null)
            return false;

        // Posición del jugador en el espacio local de la plataforma (respeta rotación y escala).
        Vector3 localPlayer = transform.InverseTransformPoint(player.position);
        Vector3 delta = localPlayer - solidBox.center;
        Vector3 halfExtents = solidBox.size * 0.5f + Vector3.one * respawnClearanceMargin;

        return Mathf.Abs(delta.x) <= halfExtents.x
            && Mathf.Abs(delta.y) <= halfExtents.y
            && Mathf.Abs(delta.z) <= halfExtents.z;
    }

    private void SetCollidersActive(bool active)
    {
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = active;
        }
    }

    private void SetRenderersActive(bool active)
    {
        for (int i = 0; i < childRenderers.Length; i++)
        {
            childRenderers[i].enabled = active;
        }
    }

    private void SetColor(Color color)
    {
        // Aplicar el color a cada renderer hijo via MaterialPropertyBlock (sin crear materiales nuevos)
        propertyBlock.SetColor(colorPropertyId, color);

        for (int i = 0; i < childRenderers.Length; i++)
        {
            childRenderers[i].SetPropertyBlock(propertyBlock);
        }
    }

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>Indica si la plataforma está desarmada esperando el rearm de un puzzle.</summary>
    public bool IsDisarmed => isDisarmed;

    /// <summary>
    /// Rearma una plataforma que arrancó desarmada (startDisarmed):
    /// dispara la animación de armado (con parpadeo) y, al terminar,
    /// retoma el comportamiento normal de colapso al ser pisada.
    /// Llamado por CrumblingPlatformRearmSolve al resolverse el puzzle asociado.
    /// </summary>
    public void Rearm()
    {
        if (!isDisarmed)
            return;

        isDisarmed = false;
        EnterRespawning();
    }

    /// <summary>
    /// Fuerza el colapso inmediato de la plataforma sin posibilidad de respawn.
    /// Llamado por LevelEvent1 para colapsos permanentes de nivel.
    /// </summary>
    public void ForceCollapsePermanent()
    {
        noRespawn = true;

        if (currentState == PlatformState.Idle)
        {
            EnterWarning();
        }
        else if (currentState == PlatformState.Respawning)
        {
            // Interrumpir el respawn y colapsar de nuevo
            EnterCollapsed();
        }
        // Si ya está en Warning o Collapsed, el flag noRespawn es suficiente
    }

    // ─── Debug ──────────────────────────────────────────────────

    private void OnDrawGizmos()
    {
        switch (currentState)
        {
            case PlatformState.Warning:
                Gizmos.color = new Color(1f, 0.3f, 0f, 0.6f);
                break;
            case PlatformState.Collapsed:
                Gizmos.color = new Color(1f, 0f, 0f, 0.3f);
                break;
            case PlatformState.Respawning:
                Gizmos.color = new Color(1f, 1f, 0f, 0.4f);
                break;
            default:
                Gizmos.color = new Color(0.5f, 0.8f, 1f, 0.4f);
                break;
        }

        MeshFilter meshFilter = GetComponent<MeshFilter>();
        if (meshFilter != null && meshFilter.sharedMesh != null)
        {
            Gizmos.DrawMesh(meshFilter.sharedMesh, transform.position, transform.rotation, transform.localScale);
        }
        else
        {
            Gizmos.DrawCube(transform.position, transform.localScale);
        }
    }
}