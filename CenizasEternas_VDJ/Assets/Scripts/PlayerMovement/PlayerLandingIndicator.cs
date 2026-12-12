using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Proyecta un indicador visual (decal) hacia el suelo bajo el jugador
/// para anticipar el punto de aterrizaje durante el salto/planeo/caída.
///
/// Usa un DecalProjector de URP, alineado a la normal del suelo (se "envuelve"
/// en rampas y escalones). La opacidad se interpola según la distancia al suelo:
/// más opaco cuando está cerca de aterrizar, más tenue cuando está alto.
///
/// Se activa/desactiva escuchando los eventos OnLanded / OnBecameAirborne del PlayerMotor.
/// </summary>
[RequireComponent(typeof(DecalProjector))]
public class PlayerLandingIndicator : MonoBehaviour
{
    [Header("Referencias")]
    [Tooltip("Referencia al PlayerMotor del jugador. Si está vacío, se busca en el padre.")]
    [SerializeField] private PlayerMotor playerMotor;

    [Tooltip("DecalProjector que renderiza la sombra. Si está vacío, se busca en este GameObject.")]
    [SerializeField] private DecalProjector decalProjector;

    [Header("Raycast")]
    [Tooltip("Capas consideradas como suelo válido para proyectar el indicador.")]
    [SerializeField] private LayerMask groundLayer;

    [Tooltip("Distancia máxima del raycast hacia abajo. Si no hay suelo dentro, el indicador se oculta.")]
    [SerializeField] private float maxRaycastDistance = 15f;

    [Tooltip("Offset vertical desde la posición del jugador donde se origina el raycast.")]
    [SerializeField] private float raycastOriginOffset = 0.5f;

    [Header("Fade por distancia")]
    [Tooltip("Distancia al suelo a partir de la cual el indicador empieza a aparecer (fade-in desde minFadeFactor).")]
    [SerializeField] private float fadeMaxDistance = 12f;

    [Tooltip("Distancia al suelo en la que el indicador alcanza su opacidad máxima (maxFadeFactor).")]
    [SerializeField] private float fadeMinDistance = 1f;

    [Tooltip("Fade factor mínimo (cuando el jugador está lejos del suelo, cerca de maxRaycastDistance).")]
    [Range(0f, 1f)]
    [SerializeField] private float minFadeFactor = 0.1f;

    [Tooltip("Fade factor máximo (cuando el jugador está cerca del suelo).")]
    [Range(0f, 1f)]
    [SerializeField] private float maxFadeFactor = 1f;

    [Header("Tamaño por distancia")]
    [Tooltip("Tamaño (width/height) del decal cuando el jugador está LEJOS del suelo (cerca de fadeMaxDistance).")]
    [SerializeField] private float minDecalSize = 1f;

    [Tooltip("Tamaño (width/height) del decal cuando el jugador está CERCA del suelo (en fadeMinDistance o menos).")]
    [SerializeField] private float maxDecalSize = 3f;

    [Header("Debug")]
    [SerializeField] private bool drawDebugGizmos = true;

    // Referencia al transform del jugador (cacheada en Awake)
    private Transform playerTransform;

    // Estado del último hit (para gizmos y para evitar trabajo innecesario)
    private bool hasValidHit;
    private Vector3 lastHitPoint;
    private Vector3 lastHitNormal;

    // Estado actual de actividad (sincronizado con el motor)
    private bool isActive;

    private void Awake()
    {
        // Auto-resolver referencias si no están asignadas
        if (decalProjector == null)
            decalProjector = GetComponent<DecalProjector>();

        if (playerMotor == null)
            playerMotor = GetComponentInParent<PlayerMotor>();

        if (playerMotor != null)
            playerTransform = playerMotor.transform;

        // Iniciar oculto por defecto; se activará cuando el jugador despegue
        SetIndicatorActive(false);
    }

    private void OnEnable()
    {
        if (playerMotor == null)
            return;

        playerMotor.OnBecameAirborne += HandleBecameAirborne;
        playerMotor.OnLanded += HandleLanded;

        // Estado inicial: si arrancamos en el aire, activar de una
        SetIndicatorActive(!playerMotor.IsGrounded);
    }

    private void OnDisable()
    {
        if (playerMotor == null)
            return;

        playerMotor.OnBecameAirborne -= HandleBecameAirborne;
        playerMotor.OnLanded -= HandleLanded;
    }

    private void Update()
    {
        if (!isActive || playerTransform == null)
            return;

        UpdateProjection();
    }

    // ─── Eventos del motor ───────────────────────────────────────

    private void HandleBecameAirborne()
    {
        SetIndicatorActive(true);
    }

    private void HandleLanded()
    {
        SetIndicatorActive(false);
    }

    // ─── Lógica principal ────────────────────────────────────────

    /// <summary>
    /// Lanza el raycast hacia abajo y, si encuentra suelo,
    /// posiciona/orienta el decal y ajusta su fade factor.
    /// Si no hay suelo, oculta el decal sin desactivar el componente.
    /// </summary>
    private void UpdateProjection()
    {
        Vector3 origin = playerTransform.position + Vector3.up * raycastOriginOffset;

        hasValidHit = Physics.Raycast(
            origin,
            Vector3.down,
            out RaycastHit hit,
            maxRaycastDistance + raycastOriginOffset,
            groundLayer,
            QueryTriggerInteraction.Ignore
        );

        if (!hasValidHit)
        {
            // No hay suelo dentro del rango: ocultar el decal pero seguir polleando
            decalProjector.fadeFactor = 0f;
            return;
        }

        lastHitPoint = hit.point;
        lastHitNormal = hit.normal;

        // Posicionar el decal en el punto de impacto
        transform.position = hit.point;

        // El DecalProjector proyecta a lo largo de su -Z local (forward negativo).
        // Para "envolver" la superficie, el forward del transform debe apuntar
        // hacia el interior del suelo, es decir, en dirección opuesta a la normal.
        transform.rotation = Quaternion.LookRotation(-hit.normal);

        // Calcular fade factor y tamaño según distancia real al suelo.
        // t = 0 cuando está lejos (fadeMaxDistance) y t = 1 cuando está cerca (fadeMinDistance).
        float distanceToGround = hit.distance - raycastOriginOffset;
        float t = Mathf.InverseLerp(fadeMaxDistance, fadeMinDistance, distanceToGround);
        decalProjector.fadeFactor = Mathf.Lerp(minFadeFactor, maxFadeFactor, t);

        // Width/height crecen al acercarse al suelo. La profundidad (z) se mantiene
        // tal cual está configurada en el DecalProjector para no romper la proyección.
        float decalSize = Mathf.Lerp(minDecalSize, maxDecalSize, t);
        Vector3 currentSize = decalProjector.size;
        decalProjector.size = new Vector3(decalSize, decalSize, currentSize.z);
    }

    /// <summary>
    /// Activa o desactiva el decal de forma centralizada.
    /// Resetea el fade factor a 0 al desactivar para evitar parpadeos al re-activar.
    /// </summary>
    private void SetIndicatorActive(bool active)
    {
        isActive = active;

        if (decalProjector != null)
        {
            decalProjector.enabled = active;

            if (!active)
                decalProjector.fadeFactor = 0f;
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!drawDebugGizmos)
            return;

        Transform reference = playerTransform != null ? playerTransform : transform;
        Vector3 origin = reference.position + Vector3.up * raycastOriginOffset;

        // Línea del raycast
        Gizmos.color = hasValidHit ? Color.green : Color.red;
        Gizmos.DrawLine(origin, origin + Vector3.down * (maxRaycastDistance + raycastOriginOffset));

        // Punto de impacto y normal
        if (hasValidHit)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(lastHitPoint, 0.15f);
            Gizmos.DrawLine(lastHitPoint, lastHitPoint + lastHitNormal * 0.5f);
        }
    }
#endif
}