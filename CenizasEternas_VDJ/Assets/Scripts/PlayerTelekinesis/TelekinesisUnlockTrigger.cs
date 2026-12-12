using UnityEngine;

/// <summary>
/// Zona de trigger que desbloquea la telekinesis del jugador al entrar.
/// La telekinesis arranca bloqueada (ver <see cref="TelekinesisUnlockManager"/>);
/// cruzar este collider llama a <see cref="TelekinesisUnlockManager.Unlock"/> y a
/// partir de ahí el click derecho funciona.
///
/// Es one-shot: tras desbloquear se desactiva para no volver a dispararse, y como el
/// desbloqueo persiste entre escenas, no hace falta volver a cruzarlo.
///
/// SETUP:
/// 1. GameObject con un Collider marcado como Trigger (se fuerza en OnValidate).
/// 2. El jugador debe tener PlayerController (mismo criterio que MusicZone).
/// 3. Opcional: asignar un AudioEventSO para feedback sonoro al desbloquear.
/// </summary>
[RequireComponent(typeof(Collider))]
public class TelekinesisUnlockTrigger : MonoBehaviour
{
    [Header("Feedback (Opcional)")]
    [Tooltip("Sonido que se reproduce al desbloquear la telekinesis.")]
    [SerializeField] private AudioEventSO unlockSound;

    [Tooltip("Si está marcado, destruye el GameObject tras desbloquear (en vez de solo desactivar el collider).")]
    [SerializeField] private bool destroyOnUnlock = false;

    private bool hasFired;

    // ─── Lifecycle ──────────────────────────────────────────────

    private void OnValidate()
    {
        // Mismo patrón que TutorialAutoTrigger/InteractZone: forzar collider como trigger.
        Collider col = GetComponent<Collider>();
        if (col != null && !col.isTrigger)
            col.isTrigger = true;
    }

    // ─── Detección de jugador ───────────────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        if (hasFired)
            return;

        // Mismo criterio que MusicZone para identificar al jugador.
        if (!other.TryGetComponent(out PlayerController _))
            return;

        hasFired = true;

        TelekinesisUnlockManager.EnsureInstance().Unlock();

        if (unlockSound != null)
            unlockSound.PlayAtPoint(transform.position);

        if (destroyOnUnlock)
        {
            Destroy(gameObject);
            return;
        }

        // Desactivar el collider para que volver a cruzar la zona no haga nada.
        Collider col = GetComponent<Collider>();
        if (col != null)
            col.enabled = false;
    }

    // ─── Gizmos ──────────────────────────────────────────────────

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Collider col = GetComponent<Collider>();
        if (col == null) return;

        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.3f, 0.6f, 1f, 0.25f); // azulado: "habilidad"

        if (col is BoxCollider bc)
            Gizmos.DrawCube(bc.center, bc.size);
        else if (col is SphereCollider sc)
            Gizmos.DrawSphere(sc.center, sc.radius);
        else if (col is CapsuleCollider cc)
            Gizmos.DrawWireSphere(cc.center, Mathf.Max(cc.radius, cc.height * 0.5f));
    }
#endif
}
