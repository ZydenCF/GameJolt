using UnityEngine;

/// <summary>
/// Componente emisor de sonido 3D para entidades del mundo.
/// Maneja su propio AudioSource y reproduce AudioEventSOs respetando
/// la configuración espacial definida en cada SO.
/// 
/// Usar en: enemigos, plataformas, trampas, objetos interactivos, puzzles.
/// Para el jugador usar PlayerAudio que es más especializado.
/// 
/// SETUP:
/// 1. Añadir este componente a la entidad.
/// 2. Desde scripts de la entidad, llamar a Play/PlayLoop/Stop.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class SFXEmitter : MonoBehaviour
{
    [Header("Configuración 3D")]
    [Tooltip("Distancia mínima a la que el sonido se escucha al 100%.")]
    [SerializeField] private float minDistance = 1f;

    [Tooltip("Distancia máxima a la que el sonido deja de escucharse.")]
    [SerializeField] private float maxDistance = 25f;

    private AudioSource audioSource;

    // Referencia al evento en loop actual para poder detenerlo
    private AudioEventSO currentLoopEvent;

    public bool IsPlaying => audioSource.isPlaying;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        ConfigureAudioSource();
    }

    private void ConfigureAudioSource()
    {
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.minDistance = minDistance;
        audioSource.maxDistance = maxDistance;
        audioSource.dopplerLevel = 0f; // Evitar efecto doppler no deseado
    }

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Reproduce un AudioEventSO como one-shot.
    /// Permite superponer múltiples sonidos.
    /// Ideal para: golpes, pasos, daño, efectos puntuales.
    /// </summary>
    /// <param name="audioEvent">Evento de audio a reproducir.</param>
    public void Play(AudioEventSO audioEvent)
    {
        if (audioEvent == null || !audioEvent.HasClips)
            return;

        audioEvent.PlayOneShot(audioSource);
    }

    /// <summary>
    /// Reproduce un AudioEventSO en loop continuo.
    /// Solo puede haber un loop activo a la vez. Si ya hay uno, lo reemplaza.
    /// Ideal para: moving platforms, sonidos ambientales de enemigos, mecanismos.
    /// </summary>
    /// <param name="audioEvent">Evento de audio a reproducir en loop.</param>
    public void PlayLoop(AudioEventSO audioEvent)
    {
        if (audioEvent == null || !audioEvent.HasClips)
            return;

        // Si ya hay un loop activo diferente, detenerlo
        if (currentLoopEvent != null && currentLoopEvent != audioEvent)
        {
            StopLoop();
        }

        currentLoopEvent = audioEvent;
        audioEvent.PlayLoop(audioSource);
    }

    /// <summary>
    /// Detiene el loop actual.
    /// </summary>
    public void StopLoop()
    {
        if (currentLoopEvent == null)
            return;

        currentLoopEvent.Stop(audioSource);
        currentLoopEvent = null;
    }

    /// <summary>
    /// Detiene cualquier sonido que se esté reproduciendo.
    /// </summary>
    public void StopAll()
    {
        audioSource.Stop();
        currentLoopEvent = null;
    }

    /// <summary>
    /// Actualiza las distancias 3D en runtime.
    /// Útil si la entidad cambia de contexto (ej: entra a una cueva).
    /// </summary>
    /// <param name="min">Nueva distancia mínima.</param>
    /// <param name="max">Nueva distancia máxima.</param>
    public void SetDistances(float min, float max)
    {
        minDistance = min;
        maxDistance = max;
        audioSource.minDistance = min;
        audioSource.maxDistance = max;
    }
}