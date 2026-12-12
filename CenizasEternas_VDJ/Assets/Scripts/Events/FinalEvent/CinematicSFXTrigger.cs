using UnityEngine;

/// <summary>
/// Dispara SFX de la cinemática final desde AnimationEvents.
///
/// IMPORTANTE: este componente debe estar en el MISMO GameObject que el Animator
/// cuyo clip contiene el AnimationEvent (ej: Zarik o Rocas), porque Unity solo
/// invoca los AnimationEvents sobre componentes de ese GameObject.
///
/// Uso:
/// - Un único sonido: asignar 'cinematicSfx' y llamar PlayCinematicSFX() (sin parámetros).
/// - Varios sonidos desde el mismo clip: llenar 'cinematicSfxList' y llamar
///   PlayCinematicSFXIndexed(int) pasando el índice como parámetro Int del AnimationEvent.
///
/// MODO 2D (por defecto): crea su propia fuente temporal 2D, así el sonido se oye a
/// volumen constante sin importar la distancia de la cámara y NO depende del AudioManager.
/// Es lo recomendado para una cinemática.
///
/// MODO 3D: usa PlayAtPoint y se atenúa con la distancia (minDistance/maxDistance).
/// La distancia se mide contra la cámara (el AudioListener), no contra el jugador.
/// </summary>
public class CinematicSFXTrigger : MonoBehaviour
{
    [Header("Audio (Opcional)")]
    [Tooltip("SFX por defecto que dispara PlayCinematicSFX() sin parámetros.")]
    [SerializeField] private AudioEventSO cinematicSfx;

    [Tooltip("SFX adicionales. PlayCinematicSFXIndexed(int) usa el índice de esta lista.")]
    [SerializeField] private AudioEventSO[] cinematicSfxList;

    [Header("Espacialidad")]
    [Tooltip("ON = 2D (siempre audible, sin atenuación por distancia). Recomendado para cinemáticas. " +
             "OFF = 3D posicional, atenuado con minDistance/maxDistance.")]
    [SerializeField] private bool play2D = true;

    [Tooltip("[Solo modo 3D] Distancia (m) hasta la que el sonido se oye a volumen máximo.")]
    [SerializeField] private float minDistance = 1f;

    [Tooltip("[Solo modo 3D] Distancia (m) a partir de la cual el sonido deja de oírse. " +
             "Debe ser mayor que la distancia de la cámara al objeto.")]
    [SerializeField] private float maxDistance = 25f;

    [Header("Debug")]
    [Tooltip("Imprime en consola cada vez que se dispara un SFX. Quitar cuando ya funcione.")]
    [SerializeField] private bool logDebug = true;

    [Tooltip("PRUEBA: enruta el sonido directo al AudioListener, salteando el mixer. " +
             "Si con esto SÍ suena, el problema es el grupo SFX del mixer (volumen/mute).")]
    [SerializeField] private bool bypassMixerForTest = false;

    /// <summary>
    /// Reproduce el SFX por defecto. Pensado para un AnimationEvent sin parámetros.
    /// </summary>
    public void PlayCinematicSFX()
    {
        Play(cinematicSfx);
    }

    /// <summary>
    /// Reproduce el SFX en el índice indicado de 'cinematicSfxList'.
    /// Pensado para un AnimationEvent con parámetro Int.
    /// Nombre distinto (no sobrecarga) porque los AnimationEvents de Unity
    /// no resuelven bien métodos con el mismo nombre.
    /// </summary>
    public void PlayCinematicSFXIndexed(int index)
    {
        if (cinematicSfxList == null || index < 0 || index >= cinematicSfxList.Length)
            return;

        Play(cinematicSfxList[index]);
    }

    private void Play(AudioEventSO evt)
    {
        if (evt == null)
        {
            if (logDebug)
                Debug.LogWarning("[CinematicSFXTrigger] AudioEvent no asignado.", this);
            return;
        }

        if (logDebug)
            Debug.Log($"[CinematicSFXTrigger] Disparando '{evt.name}' (play2D={play2D}).", this);

        if (play2D)
        {
            PlayDetached2D(evt);
        }
        else
        {
            // 3D posicional: se atenúa según la distancia al AudioListener (cámara).
            evt.PlayAtPoint(transform.position, minDistance, maxDistance);
        }
    }

    /// <summary>
    /// Crea una fuente temporal 2D que se autodestruye. No depende del AudioManager
    /// e ignora la pausa, para que el SFX suene sí o sí durante la cinemática.
    /// </summary>
    private void PlayDetached2D(AudioEventSO evt)
    {
        GameObject temp = new GameObject($"CinematicSFX_{evt.name}");
        temp.transform.position = transform.position;

        AudioSource source = temp.AddComponent<AudioSource>();
        source.ignoreListenerPause = true;   // suena aunque haya pausa/cinemática

        // 0f = fuerza 2D (volumen constante). PlayOneShot aplica volumen/pitch/mixer del SO.
        evt.PlayOneShot(source, 0f);

        // PRUEBA: saltear el mixer y mandar directo al AudioListener.
        if (bypassMixerForTest)
        {
            source.outputAudioMixerGroup = null;
        }

        if (logDebug)
        {
            int listeners = FindObjectsOfType<AudioListener>().Length;
            Debug.Log($"[CinematicSFXTrigger] Fuente 2D creada → vol={source.volume}, " +
                      $"blend={source.spatialBlend}, mixer={(source.outputAudioMixerGroup != null ? source.outputAudioMixerGroup.name : "NINGUNO (directo)")}, " +
                      $"AudioListener.volume={AudioListener.volume}, pause={AudioListener.pause}, " +
                      $"AudioListeners activos={listeners}", this);
        }

        // Limpieza de seguridad (el clip de impacto es corto).
        Destroy(temp, 10f);
    }
}
