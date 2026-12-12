using UnityEngine;

/// <summary>
/// Interactuable que representa una plataforma individual del SequenceMemoryPuzzle.
/// Cuando el jugador interactúa, notifica al puzzle con su índice.
/// 
/// Solo permite interacción si el puzzle está activo y no resuelto.
/// El collider propio NO debe ser trigger (es una plataforma física).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public class SequencePlatformTrigger : InteractableBase
{
    [SerializeField, Min(0)] private int platformIndex;
    [SerializeField] private SequenceMemoryPuzzle puzzle;

    private void Awake()
    {
        if (puzzle == null)
            puzzle = GetComponentInParent<SequenceMemoryPuzzle>();

        // Asegurar que el collider de la plataforma NO sea trigger (es superficie pisable)
        Collider platformCollider = GetComponent<Collider>();
        if (platformCollider != null && platformCollider.isTrigger)
            platformCollider.isTrigger = false;
    }

    public override bool CanInteract(PlayerInteractor interactor)
    {
        if (!base.CanInteract(interactor)) return false;
        if (puzzle == null) return false;
        if (puzzle.IsSolved) return false;
        if (!puzzle.IsActive) return false;

        return true;
    }

    protected override void OnInteract(PlayerInteractor interactor)
    {
        if (puzzle == null) return;
        puzzle.HandlePlatformTriggered(platformIndex);
    }
}
