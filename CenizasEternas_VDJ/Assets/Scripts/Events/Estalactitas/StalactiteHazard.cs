using System.Collections;
using UnityEngine;

/// <summary>
/// Hazard de estalactita con caída uniformemente acelerada (MRUV) que al impactar
/// se rompe en piezas físicas y vuelve al pool tras una breve animación.
///
/// Tanto el jugador como el suelo se detectan por SphereCast en el Update (no por
/// callbacks de colisión física), porque el jugador usa CharacterController, que NO
/// envía mensajes OnCollisionEnter. El collider del root NO necesita ser trigger.
///
/// Al detectar al jugador (vía SphereCast en playerLayers): daño + knockback + ruptura.
/// Al detectar el suelo (vía SphereCast en collisionLayers): ruptura.
///
/// La ruptura sigue el patrón visual de BreakableObject pero adaptado al uso con pool:
///   - NO destruye las piezas (se reusan en el siguiente spawn).
///   - NO reparentea fuera del root (las piezas siguen como hijos).
///   - Delay de retorno al pool MUY corto (default 0.4 s vs 1.5 s+ del Breakable normal).
///   - En OnEnable resetea las piezas a sus poses locales originales (kinematic = true).
///
/// SETUP:
/// - Collider en el root (NO trigger). Solo cumple el RequireComponent; la detección
///   es por SphereCast, no por callbacks de colisión.
/// - playerLayers: capa(s) del jugador. El jugador debe tener PlayerHealth + IKnockbackable.
/// - collisionLayers con Ground (y demás capas que deben detenerla).
/// - piecesToRelease[]: Rigidbodies de los fragmentos hijos. Inicialmente isKinematic = true.
/// - intactVisual: GameObject opcional del modelo íntegro. Se apaga al romper, se reactiva
///   al respawn vía OnEnable.
/// </summary>
[RequireComponent(typeof(Collider))]
public class StalactiteHazard : MonoBehaviour
{
    // ─── Caída ───────────────────────────────────────────────────

    [Header("Caída (MRUV)")]
    [Tooltip("Velocidad inicial al activarse el GameObject (m/s). 0 = parte del reposo.")]
    [SerializeField] private float initialFallSpeed = 0f;

    [Tooltip("Aceleración hacia abajo (m/s²). ~9.8 imita gravedad terrestre; valores mayores dan caída más agresiva.")]
    [SerializeField] private float fallAcceleration = 25f;

    [Tooltip("Velocidad máxima de caída (m/s). 0 o negativo = sin límite (terminal speed).")]
    [SerializeField] private float maxFallSpeed = 0f;

    // ─── Daño ────────────────────────────────────────────────────

    [Header("Daño")]
    [Tooltip("Cantidad de daño que aplica al jugador.")]
    [SerializeField] private int damage = 1;

    [Tooltip("Fuerza del knockback aplicado al jugador.")]
    [SerializeField] private float knockbackForce = 8f;

    [Tooltip("Capa(s) del jugador. La estalactita lo detecta con un SphereCast contra " +
             "estas capas. Compatible con CharacterController y sin necesidad de trigger.")]
    [SerializeField] private LayerMask playerLayers;

    // ─── Detección de suelo ──────────────────────────────────────

    [Header("Detección de suelo")]
    [Tooltip("Punto desde el que parte el SphereCast (jugador y suelo). Colócalo en la " +
             "punta de la estalactita para alinear la detección. Si se deja vacío usa el root.")]
    [SerializeField] private Transform castOrigin;

    [Tooltip("Capas con las que la estalactita choca y se rompe (Ground, etc).")]
    [SerializeField] private LayerMask collisionLayers;

    [Tooltip("Radio del SphereCast para detección de suelo.")]
    [SerializeField] private float groundCheckRadius = 0.2f;

    // ─── Ruptura ─────────────────────────────────────────────────

    [Header("Break en impacto")]
    [Tooltip("Rigidbodies de las piezas que se sueltan al romper. Deben venir con isKinematic = true en el prefab.")]
    [SerializeField] private Rigidbody[] piecesToRelease;

    [Tooltip("GameObject del modelo íntegro (opcional). Se desactiva al romper y se reactiva al respawn.")]
    [SerializeField] private GameObject intactVisual;

    [Tooltip("Segundos que las piezas siguen físicas antes de volver al pool. Corto a propósito para reusar la estalactita rápido.")]
    [SerializeField] private float breakReturnDelay = 0.4f;

    [Tooltip("Magnitud del impulso random aplicado a cada pieza al romper para que se separen visualmente. 0 = solo gravedad.")]
    [SerializeField] private float breakImpulse = 1.5f;

    // ─── Audio ───────────────────────────────────────────────────

    [Header("Audio (Opcional)")]
    [Tooltip("Evento de audio que suena al impactar (con el suelo o el jugador). Se reproduce en el punto de impacto y sobrevive a la desactivación del objeto en el pool.")]
    [SerializeField] private AudioEventSO impactEvent;

    // ─── VFX ─────────────────────────────────────────────────────

    [Header("VFX de impacto (Opcional)")]
    [Tooltip("GameObject con varios ParticleSystem hijos, ya colocado como hijo de esta estalactita EN LA PUNTA (no en el centro del root) -- coincide con castOrigin, ya que ahí es donde ocurre el impacto visualmente. Empieza desactivado en el prefab; se activa y reproduce al romper, y se vuelve a desactivar en OnEnable para el siguiente uso del pool.")]
    [SerializeField] private GameObject impactEffect;

    // ─── Estado interno ──────────────────────────────────────────

    private bool hasHit;
    private float currentFallVelocity;
    private Coroutine breakRoutine;
    private Collider rootCollider;

    // Poses originales de las piezas para reset al re-spawn vía pool
    private Vector3[] piecesOriginalLocalPos;
    private Quaternion[] piecesOriginalLocalRot;

    // ─── Lifecycle ───────────────────────────────────────────────

    private void Awake()
    {
        rootCollider = GetComponent<Collider>();
        CapturePieceOriginalPoses();
    }

    private void CapturePieceOriginalPoses()
    {
        if (piecesToRelease == null || piecesToRelease.Length == 0)
            return;

        piecesOriginalLocalPos = new Vector3[piecesToRelease.Length];
        piecesOriginalLocalRot = new Quaternion[piecesToRelease.Length];

        for (int i = 0; i < piecesToRelease.Length; i++)
        {
            Rigidbody rb = piecesToRelease[i];
            if (rb == null)
                continue;

            Transform t = rb.transform;
            piecesOriginalLocalPos[i] = t.localPosition;
            piecesOriginalLocalRot[i] = t.localRotation;
        }
    }

    private void OnEnable()
    {
        // Reset completo del estado para reuso del pool
        hasHit = false;
        currentFallVelocity = initialFallSpeed;
        breakRoutine = null;

        if (rootCollider != null)
            rootCollider.enabled = true;

        if (intactVisual != null)
            intactVisual.SetActive(true);

        // Ocultar el VFX de impacto por si quedó activo del uso anterior del pool
        // (ej: si volvió antes de que sus partículas terminaran de reproducirse).
        if (impactEffect != null)
            impactEffect.SetActive(false);

        ResetPiecesToOriginalState();
    }

    private void Update()
    {
        if (hasHit)
            return;

        // MRUV: v = v0 + a·t (acumulando frame a frame).
        currentFallVelocity += fallAcceleration * Time.deltaTime;

        if (maxFallSpeed > 0f && currentFallVelocity > maxFallSpeed)
            currentFallVelocity = maxFallSpeed;

        float moveDistance = currentFallVelocity * Time.deltaTime;

        // Alcance del cast = lo que avanzaría este frame + radio del check. Evita
        // tunneling cuando la velocidad supera el alcance de un cast corto fijo.
        float castDistance = moveDistance + groundCheckRadius;

        // Origen configurable (p. ej. la punta de la estalactita). Si no se asigna,
        // se usa la posición del root como antes.
        Vector3 origin = castOrigin != null ? castOrigin.position : transform.position;

        // Detección del jugador ANTES del suelo: cae sobre él desde arriba, así que
        // está en la trayectoria por encima de la superficie. Un SphereCast golpea
        // la cápsula del CharacterController sin requerir trigger ni Rigidbody.
        if (Physics.SphereCast(
                origin,
                groundCheckRadius,
                Vector3.down,
                out RaycastHit playerHit,
                castDistance,
                playerLayers,
                QueryTriggerInteraction.Ignore))
        {
            ApplyPlayerHit(playerHit.collider);
            TriggerBreak();
            return;
        }

        // Chequeo de suelo: snap a la superficie y romper. El desplazamiento se aplica
        // al root pero medido desde el origen del cast, para respetar su offset.
        if (Physics.SphereCast(
                origin,
                groundCheckRadius,
                Vector3.down,
                out RaycastHit groundHit,
                castDistance,
                collisionLayers,
                QueryTriggerInteraction.Ignore))
        {
            Vector3 targetOrigin = groundHit.point + Vector3.up * groundCheckRadius;
            transform.position += targetOrigin - origin;
            TriggerBreak();
            return;
        }

        transform.position += Vector3.down * moveDistance;
    }

    // ─── Impacto con el jugador ──────────────────────────────────

    /// <summary>
    /// Aplica daño y knockback al jugador detectado por el SphereCast. El jugador
    /// usa CharacterController (no envía mensajes OnCollisionEnter), por eso se
    /// detecta por cast en lugar de por callbacks de colisión física.
    /// </summary>
    private void ApplyPlayerHit(Collider playerCollider)
    {
        // Daño
        PlayerHealth playerHealth = playerCollider.GetComponentInParent<PlayerHealth>();
        if (playerHealth != null)
        {
            DamageInfo damageInfo = new DamageInfo(damage);
            playerHealth.TakeDamage(damageInfo);
        }

        // Knockback con dirección desde el impacto hacia el jugador
        IKnockbackable knockbackable = playerCollider.GetComponentInParent<IKnockbackable>();
        if (knockbackable != null)
        {
            Vector3 knockbackDirection =
                (playerCollider.transform.position - transform.position).normalized;

            if (knockbackDirection.sqrMagnitude < 0.01f)
                knockbackDirection = Vector3.back;

            knockbackable.ApplyKnockback(knockbackDirection, knockbackForce);
        }
    }

    // ─── Ruptura y retorno al pool ───────────────────────────────

    /// <summary>
    /// Marca el hit, dispara la ruptura (si hay piezas configuradas) y agenda el
    /// retorno al pool. Si no hay piezas, vuelve al pool inmediatamente.
    /// </summary>
    private void TriggerBreak()
    {
        hasHit = true;

        // SFX de impacto en el punto de ruptura. PlayAtPoint crea un AudioSource
        // temporal que se autodestruye, así el sonido no se corta cuando la
        // estalactita vuelve al pool (SetActive(false)).
        if (impactEvent != null)
            impactEvent.PlayAtPoint(transform.position);

        PlayImpactEffect();

        // Apagar el collider del hazard para que no siga colisionando durante la ruptura.
        // Los MeshColliders de las piezas siguen activos para la simulación física.
        if (rootCollider != null)
            rootCollider.enabled = false;

        bool hasPieces = piecesToRelease != null && piecesToRelease.Length > 0;

        if (hasPieces)
        {
            if (breakRoutine != null)
                StopCoroutine(breakRoutine);

            breakRoutine = StartCoroutine(BreakAndReturnRoutine());
        }
        else
        {
            // Sin piezas: comportamiento anterior, vuelta al pool inmediata.
            gameObject.SetActive(false);
        }
    }

    private IEnumerator BreakAndReturnRoutine()
    {
        ReleasePieces();

        if (intactVisual != null)
            intactVisual.SetActive(false);

        // Tiempo en pantalla para que la ruptura sea visible. Pensado para ser
        // mucho más corto que el settleDelay típico de BreakableObject (1.5 s).
        yield return new WaitForSeconds(breakReturnDelay);

        breakRoutine = null;
        gameObject.SetActive(false);
    }

    /// <summary>
    /// Activa y reproduce todos los ParticleSystem hijos de impactEffect. No
    /// instancia nada nuevo (a diferencia de VfxUtility): impactEffect ya vive
    /// posicionado en la punta como hijo de esta estalactita, pensado para
    /// reusarse en cada ciclo del pool en vez de generar basura por impacto.
    /// </summary>
    private void PlayImpactEffect()
    {
        if (impactEffect == null)
            return;

        impactEffect.SetActive(true);

        ParticleSystem[] particleSystems = impactEffect.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            particleSystems[i].Play();
        }
    }

    private void ReleasePieces()
    {
        for (int i = 0; i < piecesToRelease.Length; i++)
        {
            Rigidbody rb = piecesToRelease[i];
            if (rb == null)
                continue;

            // Reset de velocidades por si quedaron acumuladas en un uso previo
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;

            rb.isKinematic = false;

            if (breakImpulse > 0f)
            {
                // Dirección random con leve sesgo hacia abajo para evitar piezas
                // disparándose hacia arriba antiestéticamente.
                Vector3 randomDir = Random.insideUnitSphere;
                randomDir.y = -Mathf.Abs(randomDir.y) * 0.5f;
                rb.AddForce(randomDir * breakImpulse, ForceMode.Impulse);
            }
        }
    }

    /// <summary>
    /// Restaura cada pieza a su pose local original y la deja kinematic, lista
    /// para el siguiente uso del pool.
    /// </summary>
    private void ResetPiecesToOriginalState()
    {
        if (piecesToRelease == null || piecesOriginalLocalPos == null)
            return;

        for (int i = 0; i < piecesToRelease.Length; i++)
        {
            Rigidbody rb = piecesToRelease[i];
            if (rb == null)
                continue;

            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;

            Transform t = rb.transform;
            t.localPosition = piecesOriginalLocalPos[i];
            t.localRotation = piecesOriginalLocalRot[i];
        }
    }

    // ─── Debug ───────────────────────────────────────────────────

    private void OnDrawGizmos()
    {
        Vector3 origin = castOrigin != null ? castOrigin.position : transform.position;
        Gizmos.color = new Color(0.8f, 0.3f, 0f, 0.6f);
        Gizmos.DrawWireSphere(origin, groundCheckRadius);
    }
}