using System.Collections;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Gestor central de audio. Singleton persistente (DontDestroyOnLoad).
/// 
/// Responsabilidades:
/// - Música de fondo con crossfade entre tracks.
/// - Pool de AudioSources para one-shots 2D (UI, items, jingles).
/// - Control de volúmenes globales (Master, Music, SFX, UI) via AudioMixer.
/// - Persistencia de volúmenes en PlayerPrefs.
/// 
/// NO maneja sonidos 3D de entidades (eso lo hace SFXEmitter).
/// 
/// SETUP REQUERIDO:
/// 1. Crear AudioMixer con grupos: Master > Music, SFX, UI
/// 2. Exponer parámetros: "MasterVolume", "MusicVolume", "SFXVolume", "UIVolume"
/// 3. Asignar el AudioMixer en el inspector de este componente.
/// 4. Asignar los AudioMixerGroups de Music y UI.
/// </summary>
public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Audio Mixer")]
    [Tooltip("Referencia al AudioMixer principal del proyecto.")]
    [SerializeField] private AudioMixer audioMixer;

    [Tooltip("Grupo del mixer para música.")]
    [SerializeField] private AudioMixerGroup musicMixerGroup;

    [Tooltip("Grupo del mixer para efectos de sonido.")]
    [SerializeField] private AudioMixerGroup sfxMixerGroup;

    [Tooltip("Grupo del mixer para UI.")]
    [SerializeField] private AudioMixerGroup uiMixerGroup;

    [Header("Música")]
    [Tooltip("Track que se reproduce al iniciar (puede ser null si no quieres música al inicio).")]
    [SerializeField] private MusicTrackSO initialMusic;

    [Header("Ducking en cinemáticas")]
    [Tooltip("Duración (segundos) del fade al silenciar/restaurar la música al entrar/salir del estado Cinematic.")]
    [SerializeField, Min(0f)] private float cinematicMusicFadeDuration = 0.5f;

    [Header("Pool de Audio 2D")]
    [Tooltip("Cantidad de AudioSources en el pool para one-shots 2D.")]
    [SerializeField] private int poolSize = 5;

    // ─── Nombres de parámetros expuestos en el AudioMixer ────────
    private const string MASTER_VOLUME_PARAM = "MasterVolume";
    private const string MUSIC_VOLUME_PARAM = "MusicVolume";
    private const string SFX_VOLUME_PARAM = "SFXVolume";
    private const string UI_VOLUME_PARAM = "UIVolume";

    // ─── Claves de PlayerPrefs ───────────────────────────────────
    private const string MASTER_VOLUME_KEY = "AudioMasterVolume";
    private const string MUSIC_VOLUME_KEY = "AudioMusicVolume";
    private const string SFX_VOLUME_KEY = "AudioSFXVolume";
    private const string UI_VOLUME_KEY = "AudioUIVolume";

    // ─── Música ──────────────────────────────────────────────────
    private AudioSource musicSourceA;
    private AudioSource musicSourceB;
    private bool isMusicSourceAActive = true;
    private Coroutine crossfadeCoroutine;
    private MusicTrackSO currentMusicTrack;

    // ─── Ducking de música en cinemáticas ────────────────────────
    // Factor multiplicativo (1 = normal, 0 = silenciada) aplicado sobre el volumen
    // de música del mixer. No toca 'musicVolume' ni PlayerPrefs, así que al restaurar
    // vuelve exactamente al valor configurado por el jugador.
    private float musicDuckFactor = 1f;
    private Coroutine musicDuckCoroutine;

    // Cuando está activa, entrar en Cinematic NO baja la música (p.ej. tutoriales,
    // que son cinemáticas pero deben conservar la música de fondo).
    private bool cinematicDuckingSuppressed;

    // ─── Pool 2D ─────────────────────────────────────────────────
    private AudioSource[] sfxPool;
    private int currentPoolIndex;

    // ─── UI AudioSource (dedicado, ignora pausa) ─────────────────
    private AudioSource uiSource;

    // ─── Estado de volúmenes (0-1 lineal) ────────────────────────
    private float masterVolume = 1f;
    private float musicVolume = 1f;
    private float sfxVolume = 1f;
    private float uiVolume = 1f;

    public float MasterVolume => masterVolume;
    public float MusicVolume => musicVolume;
    public float SFXVolume => sfxVolume;
    public float UIVolume => uiVolume;
    public MusicTrackSO CurrentMusicTrack => currentMusicTrack;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        InitializeMusicSources();
        InitializeSFXPool();
        InitializeUISource();
        LoadVolumeSettings();

        // Reaccionar al estado global: silenciar la música mientras haya una cinemática.
        GameManager.OnGameStateChanged += HandleGameStateChanged;
    }

    private void OnDestroy()
    {
        // Solo la instancia superviviente llegó a suscribirse (las duplicadas se
        // autodestruyen en Awake antes de esta línea), así que solo ella desuscribe.
        if (Instance == this)
            GameManager.OnGameStateChanged -= HandleGameStateChanged;
    }

    private void Start()
    {
        if (initialMusic != null)
        {
            PlayMusic(initialMusic);
        }
    }

    // ─── Inicialización ──────────────────────────────────────────

    private void InitializeMusicSources()
    {
        // Dos AudioSources para crossfade entre tracks
        musicSourceA = CreateAudioSource("MusicSource_A");
        musicSourceB = CreateAudioSource("MusicSource_B");

        ConfigureMusicSource(musicSourceA);
        ConfigureMusicSource(musicSourceB);
    }

    private void ConfigureMusicSource(AudioSource source)
    {
        source.spatialBlend = 0f;
        source.outputAudioMixerGroup = musicMixerGroup;
        source.playOnAwake = false;
        source.priority = 0; // Máxima prioridad para música
        source.ignoreListenerPause = true;
    }

    private void InitializeSFXPool()
    {
        sfxPool = new AudioSource[poolSize];

        for (int i = 0; i < poolSize; i++)
        {
            sfxPool[i] = CreateAudioSource($"SFXPool_{i}");
            sfxPool[i].outputAudioMixerGroup = sfxMixerGroup;
            sfxPool[i].spatialBlend = 0f;
            sfxPool[i].playOnAwake = false;
        }
    }

    private void InitializeUISource()
    {
        uiSource = CreateAudioSource("UISource");
        uiSource.spatialBlend = 0f;
        uiSource.playOnAwake = false;
        uiSource.outputAudioMixerGroup = uiMixerGroup;
        uiSource.ignoreListenerPause = true;
    }

    private AudioSource CreateAudioSource(string sourceName)
    {
        GameObject sourceObject = new(sourceName);
        sourceObject.transform.SetParent(transform);
        return sourceObject.AddComponent<AudioSource>();
    }

    // ─── Música ──────────────────────────────────────────────────

    /// <summary>
    /// Reproduce un track de música con crossfade desde el track actual.
    /// Si ya se está reproduciendo el mismo track, no hace nada.
    /// </summary>
    /// <param name="track">Track de música a reproducir.</param>
    public void PlayMusic(MusicTrackSO track)
    {
        if (track == null || !track.HasClip)
            return;

        // No reiniciar si ya está sonando el mismo track
        if (currentMusicTrack == track)
            return;

        MusicTrackSO previousTrack = currentMusicTrack;
        currentMusicTrack = track;

        if (crossfadeCoroutine != null)
        {
            StopCoroutine(crossfadeCoroutine);
        }

        crossfadeCoroutine = StartCoroutine(CrossfadeMusic(track, previousTrack));
    }

    /// <summary>
    /// Detiene la música actual con fade out.
    /// </summary>
    public void StopMusic()
    {
        if (currentMusicTrack == null)
            return;

        MusicTrackSO stoppingTrack = currentMusicTrack;
        currentMusicTrack = null;

        if (crossfadeCoroutine != null)
        {
            StopCoroutine(crossfadeCoroutine);
        }

        crossfadeCoroutine = StartCoroutine(FadeOutMusic(stoppingTrack.FadeOutDuration));
    }

    private IEnumerator CrossfadeMusic(MusicTrackSO newTrack, MusicTrackSO previousTrack)
    {
        AudioSource fadeOutSource = isMusicSourceAActive ? musicSourceA : musicSourceB;
        AudioSource fadeInSource = isMusicSourceAActive ? musicSourceB : musicSourceA;

        // Configurar el nuevo source
        fadeInSource.clip = newTrack.Clip;
        fadeInSource.loop = newTrack.Loop;
        fadeInSource.volume = 0f;
        fadeInSource.Play();

        // Determinar duraciones
        float fadeOutDuration = previousTrack != null ? previousTrack.FadeOutDuration : 0.5f;
        float fadeInDuration = newTrack.FadeInDuration;
        float totalDuration = Mathf.Max(fadeOutDuration, fadeInDuration);

        float elapsed = 0f;
        float fadeOutStartVolume = fadeOutSource.volume;
        float fadeInTargetVolume = newTrack.Volume;

        while (elapsed < totalDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            // Fade out del track anterior
            if (fadeOutDuration > 0f)
            {
                float fadeOutProgress = Mathf.Clamp01(elapsed / fadeOutDuration);
                fadeOutSource.volume = Mathf.Lerp(fadeOutStartVolume, 0f, fadeOutProgress);
            }

            // Fade in del nuevo track
            if (fadeInDuration > 0f)
            {
                float fadeInProgress = Mathf.Clamp01(elapsed / fadeInDuration);
                fadeInSource.volume = Mathf.Lerp(0f, fadeInTargetVolume, fadeInProgress);
            }

            yield return null;
        }

        // Asegurar estados finales
        fadeOutSource.Stop();
        fadeOutSource.volume = 0f;
        fadeInSource.volume = fadeInTargetVolume;

        // Alternar source activo
        isMusicSourceAActive = !isMusicSourceAActive;
        crossfadeCoroutine = null;
    }

    private IEnumerator FadeOutMusic(float duration)
    {
        AudioSource activeSource = isMusicSourceAActive ? musicSourceA : musicSourceB;
        float startVolume = activeSource.volume;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            activeSource.volume = Mathf.Lerp(startVolume, 0f, progress);
            yield return null;
        }

        activeSource.Stop();
        activeSource.volume = 0f;
        crossfadeCoroutine = null;
    }

    // ─── SFX 2D (One-shots) ─────────────────────────────────────

    /// <summary>
    /// Reproduce un AudioEventSO como one-shot 2D usando el pool.
    /// Usado para sonidos de UI, items, jingles y cualquier sonido sin posición espacial.
    /// </summary>
    /// <param name="audioEvent">Evento de audio a reproducir.</param>
    public void PlaySFX2D(AudioEventSO audioEvent)
    {
        if (audioEvent == null || !audioEvent.HasClips)
            return;

        AudioSource source = GetNextPoolSource();

        // Si el SO no tiene mixer group asignado, usar el grupo SFX como fallback
        if (audioEvent.MixerGroup == null)
        {
            source.outputAudioMixerGroup = sfxMixerGroup;
        }

        audioEvent.PlayOneShot(source);
    }

    /// <summary>
    /// Reproduce un AudioEventSO en el AudioSource dedicado de UI.
    /// Este source tiene ignoreListenerPause = true, por lo que suena en pausa.
    /// </summary>
    /// <param name="audioEvent">Evento de audio de UI a reproducir.</param>
    public void PlayUISound(AudioEventSO audioEvent)
    {
        if (audioEvent == null || !audioEvent.HasClips)
            return;

        audioEvent.PlayOneShot(uiSource);
    }

    private AudioSource GetNextPoolSource()
    {
        AudioSource source = sfxPool[currentPoolIndex];
        currentPoolIndex = (currentPoolIndex + 1) % sfxPool.Length;
        return source;
    }

    // ─── Control de Volumen ──────────────────────────────────────

    /// <summary>
    /// Establece el volumen master (0-1).
    /// Persiste el valor en PlayerPrefs.
    /// </summary>
    public void SetMasterVolume(float volume)
    {
        masterVolume = Mathf.Clamp01(volume);
        ApplyMixerVolume(MASTER_VOLUME_PARAM, masterVolume);
        PlayerPrefs.SetFloat(MASTER_VOLUME_KEY, masterVolume);
    }

    /// <summary>
    /// Establece el volumen de música (0-1).
    /// Persiste el valor en PlayerPrefs.
    /// </summary>
    public void SetMusicVolume(float volume)
    {
        musicVolume = Mathf.Clamp01(volume);
        ApplyMusicVolumeToMixer();
        PlayerPrefs.SetFloat(MUSIC_VOLUME_KEY, musicVolume);
    }

    /// <summary>
    /// Establece el volumen de SFX (0-1).
    /// Persiste el valor en PlayerPrefs.
    /// </summary>
    public void SetSFXVolume(float volume)
    {
        sfxVolume = Mathf.Clamp01(volume);
        ApplyMixerVolume(SFX_VOLUME_PARAM, sfxVolume);
        PlayerPrefs.SetFloat(SFX_VOLUME_KEY, sfxVolume);
    }

    /// <summary>
    /// Establece el volumen de UI (0-1).
    /// Persiste el valor en PlayerPrefs.
    /// </summary>
    public void SetUIVolume(float volume)
    {
        uiVolume = Mathf.Clamp01(volume);
        ApplyMixerVolume(UI_VOLUME_PARAM, uiVolume);
        PlayerPrefs.SetFloat(UI_VOLUME_KEY, uiVolume);
    }

    /// <summary>
    /// Convierte volumen lineal (0-1) a decibelios y lo aplica al mixer.
    /// Usa escala logarítmica: 0 = -80dB (silencio), 1 = 0dB (máximo).
    /// </summary>
    private void ApplyMixerVolume(string parameterName, float linearVolume)
    {
        if (audioMixer == null)
            return;

        // Evitar log(0) que da -infinito
        float clampedVolume = Mathf.Max(linearVolume, 0.0001f);
        float decibelVolume = Mathf.Log10(clampedVolume) * 20f;
        audioMixer.SetFloat(parameterName, decibelVolume);
    }

    private void LoadVolumeSettings()
    {
        masterVolume = PlayerPrefs.GetFloat(MASTER_VOLUME_KEY, 1f);
        musicVolume = PlayerPrefs.GetFloat(MUSIC_VOLUME_KEY, 1f);
        sfxVolume = PlayerPrefs.GetFloat(SFX_VOLUME_KEY, 1f);
        uiVolume = PlayerPrefs.GetFloat(UI_VOLUME_KEY, 1f);

        // Aplicar los volúmenes cargados al mixer
        // Usar Invoke para esperar un frame porque el AudioMixer puede no estar listo en Awake
        Invoke(nameof(ApplyAllVolumes), 0.05f);
    }

    public void DeletePlayerPrefs()
    {
        PlayerPrefs.DeleteAll();
        LoadVolumeSettings();
        AudioSettingsUI.Instance.LoadCurrentValues();
    }

    private void ApplyAllVolumes()
    {
        ApplyMixerVolume(MASTER_VOLUME_PARAM, masterVolume);
        ApplyMusicVolumeToMixer();
        ApplyMixerVolume(SFX_VOLUME_PARAM, sfxVolume);
        ApplyMixerVolume(UI_VOLUME_PARAM, uiVolume);
    }

    /// <summary>
    /// Aplica al mixer el volumen de música efectivo: el configurado por el jugador
    /// multiplicado por el factor de ducking de cinemáticas.
    /// </summary>
    private void ApplyMusicVolumeToMixer()
    {
        ApplyMixerVolume(MUSIC_VOLUME_PARAM, musicVolume * musicDuckFactor);
    }

    // ─── Ducking de música en cinemáticas ────────────────────────

    /// <summary>
    /// Baja (ducked = true) o restaura (ducked = false) la música durante una cinemática.
    /// No modifica el volumen que el jugador configuró ni PlayerPrefs: solo aplica un
    /// factor temporal, de modo que al restaurar la música vuelve al valor exacto que tenía.
    /// Se llama automáticamente al entrar/salir del estado Cinematic, pero también puede
    /// invocarse manualmente.
    /// </summary>
    /// <param name="ducked">true = silenciar (factor 0); false = restaurar (factor 1).</param>
    /// <param name="fadeDuration">Duración del fade. Si es negativo, usa cinematicMusicFadeDuration.</param>
    public void SetMusicDucked(bool ducked, float fadeDuration = -1f)
    {
        if (fadeDuration < 0f)
            fadeDuration = cinematicMusicFadeDuration;

        float target = ducked ? 0f : 1f;

        // Nada que hacer si ya estamos en el destino y no hay fade en curso.
        if (Mathf.Approximately(musicDuckFactor, target) && musicDuckCoroutine == null)
            return;

        if (musicDuckCoroutine != null)
        {
            StopCoroutine(musicDuckCoroutine);
            musicDuckCoroutine = null;
        }

        // Sin fade (o el objeto no puede correr coroutines): aplicar de golpe.
        if (fadeDuration <= 0f || !isActiveAndEnabled)
        {
            musicDuckFactor = target;
            ApplyMusicVolumeToMixer();
            return;
        }

        musicDuckCoroutine = StartCoroutine(FadeMusicDuck(target, fadeDuration));
    }

    /// <summary>
    /// Activa/desactiva la supresión del ducking automático de cinemáticas. Mientras esté
    /// activa, entrar en GameState.Cinematic NO baja la música (usado por los tutoriales,
    /// que quieren conservar la música de fondo aunque estén en modo cinemática).
    ///
    /// Debe activarse ANTES de entrar en Cinematic y desactivarse al terminar la cinemática.
    /// IMPORTANTE: el AudioManager es persistente entre escenas; el sistema que la active
    /// (por escena) debe garantizar desactivarla también al destruirse, o quedaría "pegada".
    /// </summary>
    public void SetCinematicDuckingSuppressed(bool suppressed)
    {
        cinematicDuckingSuppressed = suppressed;
    }

    private IEnumerator FadeMusicDuck(float target, float duration)
    {
        float start = musicDuckFactor;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            musicDuckFactor = Mathf.Lerp(start, target, elapsed / duration);
            ApplyMusicVolumeToMixer();
            yield return null;
        }

        musicDuckFactor = target;
        ApplyMusicVolumeToMixer();
        musicDuckCoroutine = null;
    }

    /// <summary>
    /// Silencia la música al entrar en Cinematic y la restaura al volver a Gameplay o Menu.
    /// En Pause/GameOver se mantiene el estado actual del ducking: así, si se pausa durante
    /// una cinemática, la música sigue silenciada y vuelve a su sitio al reanudar.
    /// </summary>
    private void HandleGameStateChanged(GameManager.GameState previous, GameManager.GameState current)
    {
        switch (current)
        {
            case GameManager.GameState.Cinematic:
                // Los tutoriales suprimen el ducking: conservan la música de fondo.
                if (!cinematicDuckingSuppressed)
                    SetMusicDucked(true);
                break;

            case GameManager.GameState.Gameplay:
            case GameManager.GameState.Menu:
                SetMusicDucked(false);
                break;
        }
    }
}