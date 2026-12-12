using UnityEngine;

/// <summary>
/// Zona trigger hija de un objeto con IInteractable.
/// Registra/desregistra el interactuable en el PlayerInteractor cuando el jugador entra/sale.
/// 
/// SETUP: Este GameObject debe tener un Collider marcado como Trigger.
/// El IInteractable se busca en este objeto o en cualquier padre.
/// </summary>
[RequireComponent(typeof(Collider))]
public class InteractZone : MonoBehaviour
{
    private IInteractable interactableSource;

    private void Awake()
    {
        interactableSource = GetComponentInParent<IInteractable>();

        if (interactableSource == null)
            Debug.LogError($"[{name}] No se encontró IInteractable en este objeto ni en sus padres.", this);
    }

    private void OnValidate()
    {
        // Forzar que el collider sea trigger en editor
        Collider col = GetComponent<Collider>();
        if (col != null && !col.isTrigger)
            col.isTrigger = true;
    }

    // ─── Detección de jugador ─────────────────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        if (interactableSource == null) return;

        // El CharacterController del jugador es el collider directo,
        // así que PlayerInteractor está en el mismo GameObject
        if (other.TryGetComponent(out PlayerInteractor interactor))
            interactor.RegisterInteractable(interactableSource);
    }

    private void OnTriggerExit(Collider other)
    {
        if (interactableSource == null) return;

        if (other.TryGetComponent(out PlayerInteractor interactor))
            interactor.UnregisterInteractable(interactableSource);
    }

    // ─── Gizmos ───────────────────────────────────────────────────

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Collider col = GetComponent<Collider>();
        if (col == null) return;

        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0f, 1f, 1f, 0.2f);

        if (col is BoxCollider bc)
            Gizmos.DrawCube(bc.center, bc.size);
        else if (col is SphereCollider sc)
            Gizmos.DrawSphere(sc.center, sc.radius);
        else if (col is CapsuleCollider cc)
            Gizmos.DrawWireSphere(cc.center, Mathf.Max(cc.radius, cc.height * 0.5f));
    }
#endif
}
