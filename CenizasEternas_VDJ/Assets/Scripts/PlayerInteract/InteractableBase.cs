using System;
using UnityEngine;

[DisallowMultipleComponent]
public abstract class InteractableBase : MonoBehaviour, IInteractable
{
    [SerializeField] private string prompt = "Interactuar";
    [SerializeField] private bool isEnabled = true;

    public string Prompt => prompt;
    public bool IsEnabled => isEnabled;

    // Evento opcional para que sistemas externos reaccionen a la interacción
    public event Action<PlayerInteractor> Interacted;

    public virtual bool CanInteract(PlayerInteractor interactor) => isEnabled;

    public void Interact(PlayerInteractor interactor)
    {
        if (!CanInteract(interactor)) return;
        OnInteract(interactor);
        Interacted?.Invoke(interactor);
    }

    protected abstract void OnInteract(PlayerInteractor interactor);

    public void SetEnabled(bool value) => isEnabled = value;
}
