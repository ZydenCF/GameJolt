using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// ScriptableObject que define un evento de audio reutilizable.
/// Encapsula clips, variación de pitch/volumen, configuración espacial
/// y ruteo al AudioMixer. Múltiples entidades pueden referenciar el mismo
/// AudioEventSO para compartir configuración de sonido.
/// 
/// USO:
/// 1. Click derecho en Project > Create > Audio > Audio Event
/// 2. Configurar clips, rangos y mixer group
/// 3. Asignar en componentes (PlayerAudio, SFXEmitter, etc.)
/// 4. Llamar a Play() pasando un AudioSource
/// </summary>
[CreateAssetMenu(fileName = "New Audio Event", menuName = "Audio/Audio Event")]
public class AudioEventSO : ScriptableObject
{
    [Header("Clips")]
    [Tooltip("Lista de clips. Se elige uno aleatorio al reproducir para variación.")]
    [SerializeField] private AudioClip[] clips;

    [Header("Volumen")]
    [Tooltip("Rango de volumen aleatorio (min, max). Se elige un valor dentro del rango.")]
    [SerializeField] private Vector2 volumeRange = new Vector2(0.8f, 1f);

    [Header("Pitch")]
    [Tooltip("Rango de pitch aleatorio (min, max). Valores cercanos a 1 para variación sutil.")]
    [SerializeField] private Vector2 pitchRange = new Vector2(0.95f, 1.05f);

    [Header("Espacialidad")]
    [Tooltip("Si está desactivado, el SO no toca el spatialBlend del AudioSource (útil cuando el componente lo controla, como PlayerAudio).")]
    [SerializeField] private bool overrideSpatialBlend = true;
    [Tooltip("0 = 2D puro, 1 = 3D puro. Solo se aplica si Override Spatial Blend está activo.")]
    [SerializeField, Range(0f, 1f)] private float spatialBlend = 1f;

    [Header("Mixer")]
    [Tooltip("Grupo del AudioMixer al que se rutea este sonido (SFX, UI, etc).")]
    [SerializeField] private AudioMixerGroup mixerGroup;

    [Header("Comportamiento")]
    [Tooltip("Si está activo, el sonido se reproduce en loop.")]
    [SerializeField] private bool loop;

    [Tooltip("Prioridad del AudioSource (0 = máxima, 256 = mínima). Sonidos importantes usan valores bajos.")]
    [SerializeField, Range(0, 256)] private int priority = 128;

    // ─── Propiedades de solo lectura ─────────────────────────────

    public bool Loop => loop;
    public float SpatialBlend => spatialBlend;
    public AudioMixerGroup MixerGroup => mixerGroup;
    public bool HasClips => clips != null && clips.Length > 0;

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Reproduce el evento de audio en el AudioSource proporcionado.
    /// Configura el source con los parámetros del SO y aplica variación aleatoria.
    /// </summary>
    /// <param name="source">AudioSource donde se reproducirá el sonido.</param>
    public void Play(AudioSource source)
    {
        if (!HasClips || source == null)
            return;

        AudioClip clip = GetRandomClip();
        if (clip == null)
            return;

        ConfigureSource(source);
        source.clip = clip;
        source.Play();
    }

    /// <summary>
    /// Reproduce el evento como one-shot en el AudioSource proporcionado.
    /// Permite superponer múltiples instancias del mismo sonido.
    /// No afecta el clip asignado al source.
    /// </summary>
    /// <param name="source">AudioSource donde se reproducirá el sonido.</param>
    public void PlayOneShot(AudioSource source)
    {
        if (!HasClips || source == null)
            return;

        AudioClip clip = GetRandomClip();
        if (clip == null)
            return;

        ConfigureSource(source);
        source.PlayOneShot(clip);
    }

    /// <summary>
    /// Igual que PlayOneShot pero fuerza un spatialBlend específico,
    /// ignorando lo configurado en el SO. Útil para componentes que
    /// necesitan control absoluto de la espacialidad (ej: PlayerAudio).
    /// </summary>
    public void PlayOneShot(AudioSource source, float spatialBlendOverride)
    {
        if (!HasClips || source == null)
            return;

        AudioClip clip = GetRandomClip();
        if (clip == null)
            return;

        ConfigureSource(source);
        source.spatialBlend = spatialBlendOverride;
        source.PlayOneShot(clip);
    }

    /// <summary>
    /// Reproduce el evento como one-shot en una posición del mundo, creando
    /// un AudioSource temporal que se autodestruye al terminar el clip.
    /// Pensado para emisores que se desactivan justo después de sonar
    /// (proyectiles en pool, objetos destruidos, etc), donde reproducir
    /// desde el propio AudioSource cortaría el sonido.
    /// El sonido es siempre 3D y se atenúa con la distancia.
    /// </summary>
    /// <param name="position">Posición en el mundo donde se reproduce el sonido.</param>
    /// <param name="minDistance">Distancia mínima a la que se escucha al 100%.</param>
    /// <param name="maxDistance">Distancia máxima a la que deja de escucharse.</param>
    public void PlayAtPoint(Vector3 position, float minDistance = 1f, float maxDistance = 25f)
    {
        if (!HasClips)
            return;

        AudioClip clip = GetRandomClip();
        if (clip == null)
            return;

        GameObject temp = new($"OneShotAudio_{name}");
        temp.transform.position = position;
        AudioSource source = temp.AddComponent<AudioSource>();

        ConfigureSource(source);
        source.loop = false;                        // un one-shot temporal nunca loopea
        source.spatialBlend = 1f;                   // forzar 3D independientemente del SO
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.dopplerLevel = 0f;
        source.clip = clip;
        source.Play();

        // Destruir el objeto temporal cuando el clip termina (ajustado por pitch).
        float duration = clip.length / Mathf.Max(0.01f, Mathf.Abs(source.pitch));
        Destroy(temp, duration);
    }

    /// <summary>
    /// Inicia la reproducción en loop. Usa Play() internamente ya que
    /// el flag loop se configura en ConfigureSource().
    /// </summary>
    /// <param name="source">AudioSource donde se reproducirá el loop.</param>
    public void PlayLoop(AudioSource source)
    {
        if (!HasClips || source == null)
            return;

        AudioClip clip = GetRandomClip();
        if (clip == null)
            return;

        ConfigureSource(source);
        source.clip = clip;
        source.loop = true;
        source.Play();
    }

    /// <summary>
    /// Igual que PlayLoop pero fuerza un spatialBlend específico,
    /// ignorando lo configurado en el SO.
    /// </summary>
    public void PlayLoop(AudioSource source, float spatialBlendOverride)
    {
        if (!HasClips || source == null)
            return;

        AudioClip clip = GetRandomClip();
        if (clip == null)
            return;

        ConfigureSource(source);
        source.spatialBlend = spatialBlendOverride;
        source.clip = clip;
        source.loop = true;
        source.Play();
    }

    /// <summary>
    /// Detiene el loop en el AudioSource proporcionado.
    /// </summary>
    /// <param name="source">AudioSource a detener.</param>
    public void Stop(AudioSource source)
    {
        if (source == null)
            return;

        source.Stop();
        source.loop = false;
    }

    // ─── Métodos internos ────────────────────────────────────────

    private AudioClip GetRandomClip()
    {
        if (clips.Length == 1)
            return clips[0];

        int index = Random.Range(0, clips.Length);
        return clips[index];
    }

    private float GetRandomVolume()
    {
        return Random.Range(volumeRange.x, volumeRange.y);
    }

    private float GetRandomPitch()
    {
        return Random.Range(pitchRange.x, pitchRange.y);
    }

    /// <summary>
    /// Configura el AudioSource con los parámetros definidos en este SO.
    /// </summary>
    private void ConfigureSource(AudioSource source)
    {
        source.outputAudioMixerGroup = mixerGroup;
        source.volume = GetRandomVolume();
        source.pitch = GetRandomPitch();
        if (overrideSpatialBlend)
            source.spatialBlend = spatialBlend;
        source.priority = priority;
        source.loop = loop;
    }
}