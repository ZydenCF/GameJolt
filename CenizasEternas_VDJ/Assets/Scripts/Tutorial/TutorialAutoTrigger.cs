using UnityEngine;

/// <summary>
/// Trigger de colisión que dispara automáticamente el tutorial del <see cref="TutorialTrigger"/>
/// padre cuando el jugador entra en el collider.
///
/// Solo se activa si <see cref="TutorialPolicyManager.AreTutorialsMandatory"/> es true.
/// Cuando los tutoriales son opcionales, este GameObject se desactiva a sí mismo y el
/// tutorial solo se puede ver mediante el <see cref="TutorialAltar"/>.
///
/// Una vez disparado, queda dormido permanentemente para no re-mostrarse al volver a
/// cruzar la zona. Para repetir el tutorial el jugador debe usar el altar.
///
/// SETUP:
/// 1. GameObject hijo de un GameObject con TutorialTrigger.
/// 2. Collider marcado como Trigger (se fuerza en OnValidate).
/// 3. El jugador debe tener PlayerInteractor (mismo criterio que InteractZone).
/// </summary>
[RequireComponent(typeof(Collider))]
public class TutorialAutoTrigger : MonoBehaviour
{
    [Tooltip("Referencia opcional al TutorialTrigger padre. Si está vacío, se busca en los padres.")]
    [SerializeField] private TutorialTrigger tutorialTrigger;

    private bool hasFired;

    // ─── Lifecycle ──────────────────────────────────────────────

    private void Awake()
    {
        if (tutorialTrigger == null)
            tutorialTrigger = GetComponentInParent<TutorialTrigger>();

        if (tutorialTrigger == null)
            Debug.LogError($"[TutorialAutoTrigger] No se encontró TutorialTrigger en '{name}' ni en sus padres.", this);
    }

    private void OnEnable()
    {
        // Garantizar que el manager exista incluso si se entra a la escena directamente sin pasar
        // por el menú. Esto crea un fallback con el valor por defecto si no existe.
        TutorialPolicyManager policy = TutorialPolicyManager.EnsureInstance();
        policy.OnPolicyChanged += HandlePolicyChanged;

        ApplyPolicy(policy.AreTutorialsMandatory);
    }

    private void OnDisable()
    {
        if (TutorialPolicyManager.Instance != null)
            TutorialPolicyManager.Instance.OnPolicyChanged -= HandlePolicyChanged;
    }

    private void OnValidate()
    {
        // Mismo patrón que InteractZone: forzar collider como trigger en editor.
        Collider col = GetComponent<Collider>();
        if (col != null && !col.isTrigger)
            col.isTrigger = true;
    }

    // ─── Política ────────────────────────────────────────────────

    private void HandlePolicyChanged(bool mandatory)
    {
        ApplyPolicy(mandatory);
    }

    /// <summary>
    /// Aplica la política activando/desactivando el collider.
    /// No desactivamos el GameObject entero para que los listeners sigan vivos
    /// y pueda re-activarse si el jugador cambia la política durante el juego.
    /// </summary>
    private void ApplyPolicy(bool mandatory)
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
            col.enabled = mandatory && !hasFired;
    }

    // ─── Detección de jugador ───────────────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        if (hasFired || tutorialTrigger == null)
            return;

        // Mismo criterio que InteractZone para identificar al jugador.
        if (!other.TryGetComponent(out PlayerInteractor interactor))
            return;

        if (tutorialTrigger.RunTutorial(interactor.transform))
        {
            hasFired = true;

            // Desactivar el collider para que volver a cruzar la zona no haga nada.
            Collider col = GetComponent<Collider>();
            if (col != null)
                col.enabled = false;
        }
    }

    // ─── Gizmos ──────────────────────────────────────────────────

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Collider col = GetComponent<Collider>();
        if (col == null) return;

        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.25f); // rojizo: "forzado"

        if (col is BoxCollider bc)
            Gizmos.DrawCube(bc.center, bc.size);
        else if (col is SphereCollider sc)
            Gizmos.DrawSphere(sc.center, sc.radius);
        else if (col is CapsuleCollider cc)
            Gizmos.DrawWireSphere(cc.center, Mathf.Max(cc.radius, cc.height * 0.5f));
    }
#endif
}
