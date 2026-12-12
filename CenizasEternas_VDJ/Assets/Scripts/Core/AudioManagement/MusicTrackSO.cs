using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// ScriptableObject que define un track de música.
/// Separado de AudioEventSO porque la música tiene un flujo diferente:
/// no necesita variación de pitch/clips, pero sí crossfade y volumen base.
/// 
/// USO:
/// 1. Click derecho en Project > Create > Audio > Music Track
/// 2. Asignar el clip de música y configurar volumen
/// 3. Usar con AudioManager.PlayMusic(track) o MusicZone
/// </summary>
[CreateAssetMenu(fileName = "New Music Track", menuName = "Audio/Music Track")]
public class MusicTrackSO : ScriptableObject
{
    [Header("Clip")]
    [Tooltip("Clip de música.")]
    [SerializeField] private AudioClip clip;

    [Header("Configuración")]
    [Tooltip("Volumen base del track (0-1). Se multiplica por el volumen de Music del mixer.")]
    [SerializeField, Range(0f, 1f)] private float volume = 0.7f;

    [Tooltip("Si está activo, el track se reproduce en loop (casi siempre true).")]
    [SerializeField] private bool loop = true;

    [Header("Transición")]
    [Tooltip("Duración del fade in al iniciar este track.")]
    [SerializeField] private float fadeInDuration = 1.5f;

    [Tooltip("Duración del fade out al salir de este track.")]
    [SerializeField] private float fadeOutDuration = 1.5f;

    // ─── Propiedades de solo lectura ─────────────────────────────

    public AudioClip Clip => clip;
    public float Volume => volume;
    public bool Loop => loop;
    public float FadeInDuration => fadeInDuration;
    public float FadeOutDuration => fadeOutDuration;
    public bool HasClip => clip != null;
}