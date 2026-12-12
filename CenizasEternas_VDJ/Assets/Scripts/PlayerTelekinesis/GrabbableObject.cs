using UnityEngine;

/// <summary>
/// Implementación de ejemplo de IGrabbable.
/// Coloca este componente en cualquier objeto con Rigidbody para hacerlo agarrable por telekinesis.
/// El objeto necesita estar en el layer "Grabbable" para ser detectado por el raycast.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class GrabbableObject : MonoBehaviour, IGrabbable
{
    [Header("Configuración de Lanzamiento")]
    [Tooltip("Multiplicador de fuerza de lanzamiento específico para este objeto.")]
    [SerializeField] private float throwForceMultiplier = 1f;

    [Tooltip("Si está activo, el objeto rota hacia la dirección de lanzamiento.")]
    [SerializeField] private bool rotateOnThrow = true;

    private Rigidbody rb;
    private Collider col;
    private Vector3 originalScale;
    private bool isGrabbed;

    // ─── Propiedades de IGrabbable ───────────────────────────────

    public bool IsGrabbed => isGrabbed;
    public Transform Transform => transform;
    public Rigidbody Rigidbody => rb;
    public Vector3 OriginalScale => originalScale;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        originalScale = transform.localScale;
    }

    // ─── Implementación de IGrabbable ────────────────────────────

    /// <summary>
    /// Llamado cuando el sistema de telekinesis agarra este objeto.
    /// Desactiva la física para que el objeto pueda ser posicionado libremente.
    /// </summary>
    public void OnGrab()
    {
        isGrabbed = true;

        // Desactivar física
        rb.isKinematic = true;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // Opcional: desactivar colisión para evitar empujar al jugador
        if (col != null)
        {
            col.enabled = false;
        }
    }

    /// <summary>
    /// Llamado cuando el objeto es lanzado hacia una dirección.
    /// Reactiva la física y aplica fuerza en la dirección indicada.
    /// </summary>
    public void OnThrow(Vector3 direction, float force)
    {
        isGrabbed = false;

        // Reactivar física
        rb.isKinematic = false;

        // Reactivar colisión
        if (col != null)
        {
            col.enabled = true;
        }

        // Rotar hacia la dirección de lanzamiento si está configurado
        if (rotateOnThrow && direction.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.LookRotation(direction);
        }

        // Aplicar fuerza de lanzamiento
        float finalForce = force * throwForceMultiplier;
        rb.AddForce(direction * finalForce, ForceMode.Impulse);
    }

    /// <summary>
    /// Llamado cuando el objeto es soltado sin lanzar.
    /// Reactiva la física sin aplicar fuerza.
    /// </summary>
    public void OnDrop()
    {
        isGrabbed = false;

        // Reactivar física
        rb.isKinematic = false;

        // Reactivar colisión
        if (col != null)
        {
            col.enabled = true;
        }

        // Sin fuerza, solo cae por gravedad
    }

    // ─── Debug ───────────────────────────────────────────────────

    private void OnDrawGizmosSelected()
    {
        // Visualizar que el objeto es agarrable
        Gizmos.color = isGrabbed ? Color.yellow : Color.cyan;
        Gizmos.DrawWireCube(transform.position, transform.localScale);
    }
}