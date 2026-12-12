using UnityEngine;

/// <summary>
/// Altar interactuable pegado al <see cref="TutorialTrigger"/> padre que permite ver
/// (o revisitar) el tutorial manualmente pulsando E.
///
/// A diferencia del <see cref="TutorialAutoTrigger"/>, el altar:
///   • Ignora la política de tutoriales obligatorios — siempre está disponible.
///   • No tiene límite de repeticiones — se puede usar tantas veces como se quiera.
///
/// SETUP:
/// 1. GameObject hijo de un GameObject con TutorialTrigger.
/// 2. Añadir un InteractZone hijo (o en el mismo GO) con Collider trigger para que el
///    PlayerInteractor lo registre.
/// </summary>
public class TutorialAltar : InteractableBase
{
    [Tooltip("Referencia opcional al TutorialTrigger padre. Si está vacío, se busca en los padres.")]
    [SerializeField] private TutorialTrigger tutorialTrigger;

    private void Awake()
    {
        if (tutorialTrigger == null)
            tutorialTrigger = GetComponentInParent<TutorialTrigger>();

        if (tutorialTrigger == null)
            Debug.LogError($"[TutorialAltar] No se encontró TutorialTrigger en '{name}' ni en sus padres.", this);
    }

    public override bool CanInteract(PlayerInteractor interactor)
    {
        if (!base.CanInteract(interactor))
            return false;

        if (tutorialTrigger == null)
            return false;

        // El propio TutorialTrigger ya bloquea si está corriendo o si hay otro tutorial activo;
        // adelantamos la comprobación aquí para que el prompt de interacción no se muestre
        // como disponible mientras un tutorial está en curso.
        if (tutorialTrigger.IsCurrentlyRunning)
            return false;

        if (TutorialManager.Instance != null && TutorialManager.Instance.IsActive)
            return false;

        return true;
    }

    protected override void OnInteract(PlayerInteractor interactor)
    {
        if (tutorialTrigger == null)
            return;

        tutorialTrigger.RunTutorial(interactor.transform);
    }
}
