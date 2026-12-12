using System.Collections;
using UnityEngine;

/// <summary>
/// Reproduce un MusicTrackSO al activarse (Awake). Colócalo en cualquier escena que
/// deba tener su propia música de fondo: al cargar la escena pide al AudioManager que
/// reproduzca el track, con crossfade desde el track que estuviera sonando.
///
/// El AudioManager es un singleton persistente creado en la escena inicial. Si por el
/// orden de ejecución de los Awake aún no existe cuando este componente arranca, espera
/// (con timeout) a que aparezca y entonces reproduce.
///
/// USO:
/// 1. Añadir este componente a un GameObject de la escena.
/// 2. Asignar el MusicTrackSO a reproducir.
/// </summary>
[DisallowMultipleComponent]
public class MusicTrackPlayer : MonoBehaviour
{
    [Header("Música")]
    [Tooltip("Track de música que se reproduce al cargar/activar este objeto.")]
    [SerializeField] private MusicTrackSO track;

    [Tooltip("Si el AudioManager aún no existe en Awake (orden de ejecución), esperar a que aparezca antes de reproducir.")]
    [SerializeField] private bool waitForAudioManager = true;

    [Tooltip("Segundos máximos que se espera al AudioManager antes de rendirse.")]
    [SerializeField, Min(0f)] private float waitTimeout = 2f;

    private void Awake()
    {
        PlayTrack();
    }

    private void PlayTrack()
    {
        if (track == null)
        {
            Debug.LogWarning($"[MusicTrackPlayer] '{name}' no tiene MusicTrackSO asignado.", this);
            return;
        }

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayMusic(track);
        }
        else if (waitForAudioManager)
        {
            StartCoroutine(PlayWhenReady());
        }
        else
        {
            Debug.LogWarning($"[MusicTrackPlayer] '{name}': no hay AudioManager; no se reprodujo la música.", this);
        }
    }

    private IEnumerator PlayWhenReady()
    {
        float remaining = waitTimeout;
        while (AudioManager.Instance == null && remaining > 0f)
        {
            remaining -= Time.unscaledDeltaTime;
            yield return null;
        }

        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayMusic(track);
        else
            Debug.LogWarning($"[MusicTrackPlayer] '{name}': el AudioManager no apareció a tiempo; no se reprodujo la música.", this);
    }
}
