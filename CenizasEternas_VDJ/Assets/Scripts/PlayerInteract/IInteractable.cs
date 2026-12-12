public interface IInteractable
{
    string Prompt { get; }                         // Texto para la UI
    bool CanInteract(PlayerInteractor interactor); // Validación contextual
    void Interact(PlayerInteractor interactor);    // Acción
}
