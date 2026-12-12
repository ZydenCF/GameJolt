using UnityEngine;
using UnityEngine.Video;

/// <summary>
/// Interactuable one-shot que reproduce una cinemática de video al ser recogido.
/// Rota sobre su propio eje mientras espera al jugador; al interactuar se desactiva
/// inmediatamente y delega la reproducción a VideoCutsceneManager.
/// </summary>
[DisallowMultipleComponent]
public class VideoCutsceneCollectible : InteractableBase
{
    [Header("Video")]
    [SerializeField] private VideoClip videoClip;

    [Header("Rotación visual")]
    [SerializeField] private bool spin = true;
    [SerializeField] private Vector3 spinAxis = Vector3.up;
    [SerializeField] private float spinSpeed = 60f;

    [Tooltip("Transform a rotar. Si está vacío, rota este mismo GameObject.")]
    [SerializeField] private Transform spinTarget;

    [Header("Audio (Opcional)")]
    [Tooltip("Sonido al ser recolectado. Se reproduce en la posición del objeto y sobrevive a su desactivación.")]
    [SerializeField] private AudioEventSO collectSound;

    private void Awake()
    {
        if (spinTarget == null) spinTarget = transform;
    }

    private void Update()
    {
        if (!spin || spinTarget == null) return;
        spinTarget.Rotate(spinAxis, spinSpeed * Time.deltaTime, Space.Self);
    }

    public override bool CanInteract(PlayerInteractor interactor)
    {
        if (!base.CanInteract(interactor)) return false;
        return videoClip != null && VideoCutsceneManager.Instance != null;
    }

    protected override void OnInteract(PlayerInteractor interactor)
    {
        if (videoClip == null)
        {
            Debug.LogError($"[{name}] No tiene VideoClip asignado.", this);
            return;
        }

        if (VideoCutsceneManager.Instance == null)
        {
            Debug.LogError($"[{name}] No hay VideoCutsceneManager en la escena.", this);
            return;
        }

        VideoCutsceneManager.Instance.Play(videoClip);

        // Sonido de recolección en la posición del objeto. Usa un AudioSource
        // temporal para que no se corte al desactivar este GameObject.
        if (collectSound != null)
        {
            collectSound.PlayAtPoint(transform.position);
        }

        SetEnabled(false);
        gameObject.SetActive(false);
    }
}
