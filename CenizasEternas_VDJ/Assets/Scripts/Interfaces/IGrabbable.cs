using UnityEngine;

/// <summary>
/// Interfaz para objetos que pueden ser agarrados por el sistema de telekinesis.
/// Cualquier objeto que implemente esta interfaz podrá ser detectado y manipulado.
/// </summary>
public interface IGrabbable
{
    /// <summary>Indica si el objeto está actualmente siendo sostenido.</summary>
    bool IsGrabbed { get; }

    /// <summary>Referencia al Transform del objeto para manipulación de posición y escala.</summary>
    Transform Transform { get; }

    /// <summary>Referencia al Rigidbody del objeto para manejo de física.</summary>
    Rigidbody Rigidbody { get; }

    /// <summary>Escala original del objeto antes de ser agarrado.</summary>
    Vector3 OriginalScale { get; }

    /// <summary>
    /// Llamado cuando el sistema de telekinesis agarra el objeto.
    /// Debe desactivar física y preparar el objeto para ser sostenido.
    /// </summary>
    void OnGrab();

    /// <summary>
    /// Llamado cuando el objeto es lanzado hacia una dirección.
    /// Debe reactivar la física y aplicar fuerza en la dirección indicada.
    /// </summary>
    /// <param name="direction">Dirección normalizada del lanzamiento.</param>
    /// <param name="force">Fuerza del lanzamiento.</param>
    void OnThrow(Vector3 direction, float force);

    /// <summary>
    /// Llamado cuando el objeto es soltado sin lanzar (por falta de magia o salir del modo apuntado).
    /// Debe reactivar la física sin aplicar fuerza.
    /// </summary>
    void OnDrop();
}