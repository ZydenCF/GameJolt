using UnityEngine;

/// <summary>
/// Plataforma que colapsa al ser pisada por el jugador.
/// Flujo: Jugador la pisa → Warning (tiembla + se pone roja) → Colapsa → Respawn con parpadeo.
/// 
/// SETUP:
/// - Requiere un MeshRenderer y al menos un Collider (el sólido que sostiene al jugador).
/// - Agregar un child con un BoxCollider (trigger) en la parte superior para detectar al jugador.
/// - La plataforma debe estar en el layer "Ground".
/// - El jugador debe tener el tag "Player".
/// </summary>
public class CrumblingPlatform : MonoBehaviour
{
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
    [Tooltip("Duración total del parpadeo al reaparecer.")]
    [SerializeField] private float blinkDuration = 0.6f;

    [Tooltip("Cantidad de parpadeos durante el respawn.")]
    [SerializeField] private int blinkCount = 4;

    [Header("Comportamiento de eventos")]
    [Tooltip("Si es true, la plataforma no reaparece tras colapsar. Usado por LevelEvent1.")]
    [SerializeField] private bool noRespawn = false;

    [Header("Audio (Opcional)")]
    [Tooltip("Emisor de sonido para efectos. Asignar si se desea audio.")]
    [SerializeField] private SFXEmitter sfxEmitter;

    [Tooltip("Sonido mientras la plataforma se desmorona (warning/temblor).")]
    [SerializeField] private AudioEventSO crumbleSound;

    [Tooltip("Sonido cuando la plataforma se rearma (respawn).")]
    [SerializeField] private AudioEventSO respawnSound;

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

    // ─── Referencias cacheadas ──────────────────────────────────

    private MeshRenderer meshRenderer;
    private Collider[] colliders;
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
        meshRenderer = GetComponent<MeshRenderer>();
        colliders = GetComponents<Collider>();
        originalLocalPosition = transform.localPosition;

        propertyBlock = new MaterialPropertyBlock();
        colorPropertyId = Shader.PropertyToID(colorPropertyName);

        // Obtener el color original del material
        meshRenderer.GetPropertyBlock(propertyBlock);
        originalColor = meshRenderer.sharedMaterial.GetColor(colorPropertyId);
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
        Debug.Log($"[CrumblingPlatform] Trigger hit by: {other.gameObject.name} | Tag: {other.tag}");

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
    }

    private void EnterCollapsed()
    {
        currentState = PlatformState.Collapsed;
        stateTimer = 0f;

        // Restaurar posición antes de desactivar (el shake la movió)
        transform.localPosition = originalLocalPosition;

        // Restaurar color original
        SetColor(originalColor);

        // Desactivar visual y colisiones
        SetPlatformActive(false);
    }

    private void EnterRespawning()
    {
        currentState = PlatformState.Respawning;
        blinkTimer = 0f;
        blinkInterval = blinkDuration / (blinkCount * 2f);

        // Activar renderer para empezar el parpadeo (colliders siguen desactivados)
        meshRenderer.enabled = true;

        if (sfxEmitter != null && respawnSound != null)
        {
            sfxEmitter.Play(respawnSound);
        }
    }

    private void EnterIdle()
    {
        currentState = PlatformState.Idle;

        // Asegurar que todo quede activo y limpio
        SetPlatformActive(true);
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

        // Lerp de color hacia el warning
        Color currentColor = Color.Lerp(originalColor, warningColor, t);
        SetColor(currentColor);

        if (stateTimer >= warningDuration)
        {
            EnterCollapsed();
        }
    }

    private void UpdateCollapsed()
    {
        // Si fue colapsada permanentemente por un evento, no reaparece nunca
        if (noRespawn)
            return;

        stateTimer += Time.deltaTime;

        if (stateTimer >= respawnDelay)
        {
            EnterRespawning();
        }
    }

    private void UpdateRespawning()
    {
        blinkTimer += Time.deltaTime;

        // Alternar visibilidad del renderer
        int blinkIndex = Mathf.FloorToInt(blinkTimer / blinkInterval);
        meshRenderer.enabled = (blinkIndex % 2 == 0);

        if (blinkTimer >= blinkDuration)
        {
            EnterIdle();
        }
    }

    // ─── Helpers ────────────────────────────────────────────────

    private void SetPlatformActive(bool active)
    {
        meshRenderer.enabled = active;

        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = active;
        }
    }

    private void SetColor(Color color)
    {
        propertyBlock.SetColor(colorPropertyId, color);
        meshRenderer.SetPropertyBlock(propertyBlock);
    }

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Fuerza el colapso inmediato de la plataforma sin posibilidad de respawn.
    /// Llamado por LevelEvent1 para colapsos permanentes de nivel.
    /// Si la plataforma ya está colapsada, solo activa el flag de noRespawn.
    /// </summary>
    public void ForceCollapsePermanent()
    {
        // Marcar como permanente primero para que UpdateCollapsed no inicie respawn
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
        // Visualizar la plataforma con color según estado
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