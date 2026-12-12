using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Clase base abstracta para enemigos voladores.
/// Hereda de BaseEnemy para mantener polimorfismo (FindObjectsOfType&lt;BaseEnemy&gt;),
/// pero desactiva gravedad y ground check ya que estos enemigos se mantienen en el aire.
/// El movimiento vertical lo gestiona cada enemigo concreto.
/// </summary>
public abstract class BaseFlyingEnemy : BaseEnemy
{
    // ─── Configuración de órbita ──────────────────────────────────────
    [Header("Vuelo - Órbita")]
    [Tooltip("Punto de referencia alrededor del cual orbita el enemigo.")]
    [SerializeField] private Transform orbitCenter;
    [SerializeField] private float orbitRadius = 5f;
    [SerializeField] private float orbitSpeed = 60f;
    [SerializeField] private float heightAboveCenter = 4f;

    [Header("Vuelo - Variación de altura")]
    [Tooltip("Amplitud máxima de la variación vertical sobre la altura base.")]
    [SerializeField] private float heightVariationAmplitude = 1.5f;
    [Tooltip("Velocidad del ruido Perlin para la variación de altura.")]
    [SerializeField] private float heightNoiseSpeed = 0.5f;

    [Header("Vuelo - Suavizado")]
    [Tooltip("Qué tan suave se adapta la posición orbital al moverse el centro.")]
    [SerializeField] private float orbitSmoothSpeed = 5f;

    [Header("Vuelo - Límites de geometría")]
    [Tooltip("Si está activo, la órbita se recorta contra techo y suelo por raycast.")]
    [SerializeField] private bool clampOrbitToGeometry = true;
    [Tooltip("Holgura mínima bajo el techo.")]
    [SerializeField] private float ceilingClearance = 0.5f;
    [Tooltip("Holgura mínima sobre el suelo.")]
    [SerializeField] private float floorClearance = 1f;
    [Tooltip("Distancia de los raycast de techo/suelo para recortar la órbita.")]
    [SerializeField] private float geometryProbeDistance = 6f;

    [Header("Vuelo - Validación del jugador")]
    [Tooltip("Radio para validar que el jugador está sobre el NavMesh antes de orbitarlo.")]
    [SerializeField] private float playerAnchorSampleRadius = 2.5f;

    // ─── Estado de órbita ─────────────────────────────────────────────
    private float currentOrbitAngle;
    private float perlinSeed;
    private Vector3 savedOrbitCenterPosition;
    private bool hasSavedOrbitCenter;

    // Centro de órbita creado en runtime cuando no se asignó uno en el Inspector.
    private GameObject runtimeOrbitCenter;

    // ─── Propiedades de acceso para los estados ───────────────────────
    public Transform OrbitCenter => orbitCenter;
    public float OrbitRadius => orbitRadius;
    public float OrbitSpeed => orbitSpeed;
    public float HeightAboveCenter => heightAboveCenter;
    public float HeightVariationAmplitude => heightVariationAmplitude;
    public float HeightNoiseSpeed => heightNoiseSpeed;
    public float OrbitSmoothSpeed => orbitSmoothSpeed;
    public float CurrentOrbitAngle { get => currentOrbitAngle; set => currentOrbitAngle = value; }
    public bool HasSavedOrbitCenter => hasSavedOrbitCenter;

    // ═══════════════════════════════════════════════════════════════════
    // CICLO DE VIDA
    // ═══════════════════════════════════════════════════════════════════

    protected override void Awake()
    {
        base.Awake();

        // Semilla única por instancia para que cada enemigo varíe distinto
        perlinSeed = Random.Range(0f, 1000f);

        // Si no se asignó un centro de órbita, crear uno en runtime en la posición inicial.
        // Evita NREs en los estados que asumen OrbitCenter != null.
        if (orbitCenter == null)
        {
            runtimeOrbitCenter = new GameObject($"{name}_OrbitCenter");
            runtimeOrbitCenter.transform.position = transform.position;
            orbitCenter = runtimeOrbitCenter.transform;
            Debug.LogWarning($"[FlyingEnemy:{name}] OrbitCenter no asignado; se creó uno en runtime en la posición inicial.", this);
        }

        // Inicializar ángulo basado en la posición actual respecto al centro (con guard de Atan2).
        SetOrbitAngleFromOffset(transform.position - orbitCenter.position);
    }

    protected virtual void OnDestroy()
    {
        if (runtimeOrbitCenter != null)
            Destroy(runtimeOrbitCenter);
    }

    /// <summary>
    /// Setea el ángulo de órbita a partir de un offset XZ, ignorando el caso degenerado
    /// (enemigo justo encima/debajo del centro → Atan2(0,0) saltaría a +X).
    /// </summary>
    private void SetOrbitAngleFromOffset(Vector3 offset)
    {
        float xzSqr = offset.x * offset.x + offset.z * offset.z;
        if (xzSqr > 1e-4f)
            currentOrbitAngle = Mathf.Atan2(offset.z, offset.x) * Mathf.Rad2Deg;
        // else: conservar el ángulo actual.
    }

    // ─── Desactivar sistemas terrestres ───────────────────────────────

    /// <summary>
    /// Los enemigos voladores no necesitan detección de suelo.
    /// </summary>
    protected override void UpdateGroundCheck()
    {
        // No-op: enemigos voladores no chequean suelo
    }

    /// <summary>
    /// Los enemigos voladores no reciben gravedad estándar.
    /// </summary>
    protected override void ApplyGravity()
    {
        // No-op: enemigos voladores manejan su altura manualmente
    }

    // ═══════════════════════════════════════════════════════════════════
    // ÓRBITA - Utilidades para los estados
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Recalcula el ángulo de órbita basándose en la posición actual del enemigo
    /// respecto a un nuevo centro. Debe llamarse SIEMPRE que cambie el centro de órbita
    /// (ej: de punto fijo a jugador, o de jugador a punto fijo) para evitar saltos
    /// de posición.
    /// </summary>
    public void SyncOrbitAngleToNewCenter(Vector3 newCenter)
    {
        SetOrbitAngleFromOffset(transform.position - newCenter);
    }

    /// <summary>
    /// Calcula la posición orbital deseada alrededor de un centro dado.
    /// Avanza el ángulo, incluye variación de altura por ruido Perlin, y recorta
    /// contra techo/suelo si clampOrbitToGeometry está activo.
    /// </summary>
    public Vector3 CalculateOrbitPosition(Vector3 center, float deltaTime)
    {
        // Mathf.Repeat maneja velocidades negativas y evita la deriva de precisión en sesiones largas.
        currentOrbitAngle = Mathf.Repeat(currentOrbitAngle + orbitSpeed * deltaTime, 360f);

        float angleRad = currentOrbitAngle * Mathf.Deg2Rad;

        float x = center.x + Mathf.Cos(angleRad) * orbitRadius;
        float z = center.z + Mathf.Sin(angleRad) * orbitRadius;

        // Variación de altura con Perlin noise para movimiento orgánico.
        // Time.fixedTime (no Time.time): este método se llama desde FixedUpdate.
        float noise = Mathf.PerlinNoise(perlinSeed, Time.fixedTime * heightNoiseSpeed);
        float heightOffset = (noise - 0.5f) * 2f * heightVariationAmplitude;
        float y = center.y + heightAboveCenter + heightOffset;

        Vector3 candidate = new Vector3(x, y, z);

        if (clampOrbitToGeometry)
            candidate = ClampToGeometry(candidate);

        return candidate;
    }

    /// <summary>
    /// Recorta la posición candidata para que no atraviese techo ni suelo,
    /// usando la GroundLayer compartida de BaseEnemy.
    /// </summary>
    private Vector3 ClampToGeometry(Vector3 candidate)
    {
        // Techo: no subir más allá de (techo - holgura).
        if (Physics.Raycast(candidate, Vector3.up, out RaycastHit ceilHit, geometryProbeDistance, GroundLayer, QueryTriggerInteraction.Ignore))
            candidate.y = Mathf.Min(candidate.y, ceilHit.point.y - ceilingClearance);

        // Suelo: no bajar más allá de (suelo + holgura).
        if (Physics.Raycast(candidate + Vector3.up * 0.1f, Vector3.down, out RaycastHit floorHit, geometryProbeDistance, GroundLayer, QueryTriggerInteraction.Ignore))
            candidate.y = Mathf.Max(candidate.y, floorHit.point.y + floorClearance);

        return candidate;
    }

    /// <summary>
    /// Mueve al enemigo suavemente hacia la posición objetivo en 3D.
    /// Usa suavizado exponencial (independiente del frame-rate): a igual smoothSpeed,
    /// el resultado no cambia con el deltaTime, y t nunca supera 1 (sin overshoot).
    /// </summary>
    public void MoveTowardsSmooth(Vector3 targetPosition, float smoothSpeed, float deltaTime)
    {
        float t = 1f - Mathf.Exp(-smoothSpeed * deltaTime);
        Vector3 newPosition = Vector3.Lerp(Rb.position, targetPosition, t);
        Rb.MovePosition(newPosition);
    }

    /// <summary>
    /// Mueve al enemigo hacia la posición objetivo a VELOCIDAD CONSTANTE (unidades/seg),
    /// sin el "tirón" inicial del suavizado exponencial. A diferencia de
    /// <see cref="MoveTowardsSmooth"/> —cuya velocidad es proporcional a la distancia y por
    /// tanto enorme cuando el objetivo está lejos— este avance mantiene una rapidez fija,
    /// ideal para retornos largos tras un ataque (que de otro modo se ven "super rápidos").
    /// </summary>
    public void MoveTowardsConstant(Vector3 targetPosition, float speed, float deltaTime)
    {
        Vector3 newPosition = Vector3.MoveTowards(Rb.position, targetPosition, speed * deltaTime);
        Rb.MovePosition(newPosition);
    }

    /// <summary>
    /// Rota al enemigo suavemente para mirar hacia una dirección de movimiento en 3D.
    /// A diferencia de la versión terrestre, no fuerza Y=0.
    /// Vía Rigidbody.MoveRotation para no pelear con la interpolación (se llama en FixedUpdate).
    /// </summary>
    public void RotateTowardsMovementDirection(Vector3 movementDirection, float speed)
    {
        if (movementDirection.sqrMagnitude < 0.01f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(movementDirection);
        Rb.MoveRotation(Quaternion.Slerp(Rb.rotation, targetRotation, speed * Time.fixedDeltaTime));
    }

    // ═══════════════════════════════════════════════════════════════════
    // GESTIÓN DE PUNTO DE ÓRBITA ORIGINAL
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Guarda la posición del centro de órbita actual para poder volver después.
    /// </summary>
    public void SaveOrbitCenterPosition()
    {
        if (orbitCenter != null)
        {
            savedOrbitCenterPosition = orbitCenter.position;
            hasSavedOrbitCenter = true;
        }
        else
        {
            // Fallback: si el centro se destruyó, al menos garantizar un punto de retorno.
            savedOrbitCenterPosition = transform.position;
            hasSavedOrbitCenter = true;
            Debug.LogWarning($"[FlyingEnemy:{name}] OrbitCenter nulo al guardar; usando la posición actual como punto de retorno.", this);
        }
    }

    /// <summary>
    /// Valida que el jugador esté sobre/cerca del NavMesh antes de orbitarlo o lanzarse a él.
    /// Devuelve false si el jugador no existe o está fuera del NavMesh (cayendo, OOB),
    /// para que los estados no orbiten ni se claven en el vacío.
    /// </summary>
    public bool TryGetValidatedPlayerAnchor(out Vector3 anchor)
    {
        Transform player = PlayerTransform;
        if (player == null)
        {
            anchor = Vector3.zero;
            return false;
        }

        if (NavMesh.SamplePosition(player.position, out _, playerAnchorSampleRadius, NavMesh.AllAreas))
        {
            anchor = player.position;
            return true;
        }

        anchor = Vector3.zero;
        return false;
    }

    /// <summary>
    /// Retorna la posición guardada del centro de órbita original.
    /// </summary>
    public Vector3 GetSavedOrbitCenterPosition()
    {
        return hasSavedOrbitCenter ? savedOrbitCenterPosition : transform.position;
    }

    /// <summary>
    /// Retorna la dirección 3D hacia el jugador (sin aplanar Y).
    /// </summary>
    public Vector3 GetDirectionToPlayer3D()
    {
        Transform player = PlayerTransform;
        if (player == null)
            return Vector3.zero;

        Vector3 direction = player.position - transform.position;
        return direction.normalized;
    }

    /// <summary>
    /// Retorna la distancia real 3D al jugador (sin ignorar Y).
    /// </summary>
    public float GetDistanceToPlayer3D()
    {
        Transform player = PlayerTransform;
        if (player == null)
            return float.MaxValue;

        return Vector3.Distance(transform.position, player.position);
    }

#if UNITY_EDITOR
    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();

        // Dibujar radio de órbita
        if (orbitCenter != null)
        {
            Gizmos.color = new Color(0f, 1f, 1f, 0.3f);
            Vector3 orbitDrawCenter = orbitCenter.position + Vector3.up * heightAboveCenter;

            // Dibujar círculo de órbita aproximado
            int segments = 32;
            float angleStep = 360f / segments;
            for (int i = 0; i < segments; i++)
            {
                float angle1 = i * angleStep * Mathf.Deg2Rad;
                float angle2 = (i + 1) * angleStep * Mathf.Deg2Rad;

                Vector3 point1 = orbitDrawCenter + new Vector3(Mathf.Cos(angle1) * orbitRadius, 0f, Mathf.Sin(angle1) * orbitRadius);
                Vector3 point2 = orbitDrawCenter + new Vector3(Mathf.Cos(angle2) * orbitRadius, 0f, Mathf.Sin(angle2) * orbitRadius);

                Gizmos.DrawLine(point1, point2);
            }

            // Rango de variación de altura
            Gizmos.color = new Color(0f, 1f, 1f, 0.1f);
            Gizmos.DrawLine(orbitDrawCenter + Vector3.up * heightVariationAmplitude, orbitDrawCenter - Vector3.up * heightVariationAmplitude);
        }
    }
#endif
}