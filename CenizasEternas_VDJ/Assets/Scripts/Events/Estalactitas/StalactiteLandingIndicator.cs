using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Proyecta un decal (URP) hacia el suelo bajo una estalactita en vuelo para
/// anticipar su punto de impacto. Misma lógica visual que PlayerLandingIndicator
/// pero adaptado al ciclo de vida de la estalactita (pool-managed + breakable):
///
///   - Activa/desactiva con OnEnable/OnDisable (compatible con el pool de LevelEvent1).
///   - Raycastea hacia abajo desde el transform raíz de la estalactita.
///   - Reposiciona y orienta el decal sobre el punto de impacto, envolviendo la superficie.
///   - Tamaño y opacidad escalan inversamente a la distancia al suelo:
///       lejos → pequeño y tenue,
///       cerca → grande y opaco.
///   - Si no hay suelo dentro del rango, el decal se oculta sin desactivar el componente.
///
/// SETUP EN EL PREFAB:
/// 1. Crear un GameObject hijo de la estalactita (ej: "LandingDecal").
///    Recomendación: ponerlo bajo el `intactVisual` del BreakableObject para que
///    se oculte automáticamente al romperse la estalactita por golpe del jugador.
/// 2. Añadir un componente DecalProjector (URP) y configurar su material/textura.
/// 3. Añadir este script en el mismo GameObject.
/// 4. Asignar `groundLayer` al mismo layer que usa StalactiteHazard.collisionLayers.
/// 5. `stalactiteRoot` se auto-resuelve al padre directo si se deja vacío.
/// </summary>
[RequireComponent(typeof(DecalProjector))]
public class StalactiteLandingIndicator : MonoBehaviour
{
    [Header("Referencias")]
    [Tooltip("Transform raíz de la estalactita (donde vive StalactiteHazard). Si está vacío, usa el padre directo.")]
    [SerializeField] private Transform stalactiteRoot;

    [Tooltip("DecalProjector que renderiza la marca. Si está vacío, se busca en este GameObject.")]
    [SerializeField] private DecalProjector decalProjector;

    [Header("Raycast")]
    [Tooltip("Capas consideradas como suelo válido para proyectar el indicador.")]
    [SerializeField] private LayerMask groundLayer;

    [Tooltip("Distancia máxima del raycast hacia abajo desde la estalactita. Si no hay suelo dentro, el decal se oculta.")]
    [SerializeField] private float maxRaycastDistance = 30f;

    [Tooltip("Offset vertical desde la posición de la estalactita donde se origina el raycast (evita arrancar dentro del collider propio).")]
    [SerializeField] private float raycastOriginOffset = 0.5f;

    [Header("Fade por distancia")]
    [Tooltip("Distancia al suelo a partir de la cual el indicador empieza a aparecer (fade-in desde minFadeFactor).")]
    [SerializeField] private float fadeMaxDistance = 20f;

    [Tooltip("Distancia al suelo en la que el indicador alcanza su opacidad máxima (maxFadeFactor).")]
    [SerializeField] private float fadeMinDistance = 1f;

    [Tooltip("Fade factor mínimo (estalactita lejos del suelo, cerca de fadeMaxDistance).")]
    [Range(0f, 1f)]
    [SerializeField] private float minFadeFactor = 0.1f;

    [Tooltip("Fade factor máximo (estalactita cerca del suelo, en fadeMinDistance o menos).")]
    [Range(0f, 1f)]
    [SerializeField] private float maxFadeFactor = 1f;

    [Header("Tamaño por distancia")]
    [Tooltip("Tamaño (width/height) del decal cuando la estalactita está LEJOS del suelo.")]
    [SerializeField] private float minDecalSize = 0.8f;

    [Tooltip("Tamaño (width/height) del decal cuando la estalactita está CERCA del suelo.")]
    [SerializeField] private float maxDecalSize = 3f;

    [Header("Debug")]
    [SerializeField] private bool drawDebugGizmos = true;

    // Estado del último hit (para gizmos y para evitar trabajo innecesario)
    private bool hasValidHit;
    private Vector3 lastHitPoint;
    private Vector3 lastHitNormal;

    private void Awake()
    {
        // Auto-resolver referencias si no se asignaron en el Inspector
        if (decalProjector == null)
            decalProjector = GetComponent<DecalProjector>();

        if (stalactiteRoot == null && transform.parent != null)
            stalactiteRoot = transform.parent;
    }

    private void OnEnable()
    {
        // Reset limpio al activarse — clave para el reuso vía pool de LevelEvent1.
        // Sin esto, el decal podría aparecer con el tamaño/opacidad del último uso.
        hasValidHit = false;

        if (decalProjector != null)
        {
            decalProjector.enabled = true;
            decalProjector.fadeFactor = 0f;
        }
    }

    private void OnDisable()
    {
        // Asegurar que al volver al pool el decal no quede visible un frame
        if (decalProjector != null)
            decalProjector.fadeFactor = 0f;
    }

    private void LateUpdate()
    {
        // LateUpdate para correr DESPUÉS de StalactiteHazard.Update() (que mueve la
        // estalactita hacia abajo). Así el raycast usa siempre la posición más reciente.
        if (stalactiteRoot == null || decalProjector == null)
            return;

        UpdateProjection();
    }

    // ─── Lógica principal ────────────────────────────────────────

    /// <summary>
    /// Lanza el raycast hacia abajo desde la estalactita y, si encuentra suelo,
    /// posiciona/orienta el decal y escala su fade + tamaño según la distancia restante.
    /// Si no hay suelo, oculta el decal sin desactivar el componente.
    /// </summary>
    private void UpdateProjection()
    {
        Vector3 origin = stalactiteRoot.position + Vector3.up * raycastOriginOffset;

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

        // Para "envolver" la superficie, el forward del transform debe apuntar
        // hacia el interior del suelo (opuesto a la normal). Mismo criterio que
        // PlayerLandingIndicator para consistencia visual.
        transform.rotation = Quaternion.LookRotation(-hit.normal);

        // t = 0 cuando está lejos (fadeMaxDistance) y t = 1 cuando está cerca (fadeMinDistance)
        float distanceToGround = hit.distance - raycastOriginOffset;
        float t = Mathf.InverseLerp(fadeMaxDistance, fadeMinDistance, distanceToGround);

        decalProjector.fadeFactor = Mathf.Lerp(minFadeFactor, maxFadeFactor, t);

        // Width/height crecen al acercarse al suelo. La profundidad (z) se respeta
        // tal cual está configurada en el DecalProjector.
        float decalSize = Mathf.Lerp(minDecalSize, maxDecalSize, t);
        Vector3 currentSize = decalProjector.size;
        decalProjector.size = new Vector3(decalSize, decalSize, currentSize.z);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!drawDebugGizmos)
            return;

        Transform reference =
            stalactiteRoot != null
                ? stalactiteRoot
                : (transform.parent != null ? transform.parent : transform);

        Vector3 origin = reference.position + Vector3.up * raycastOriginOffset;

        // Línea del raycast (verde = ground encontrado, rojo = sin hit)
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
