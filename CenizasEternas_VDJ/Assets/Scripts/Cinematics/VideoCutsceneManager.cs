using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Reproduce cinemáticas de video con fade a negro al inicio y al final.
/// Singleton persistente: colocar una sola vez en la escena inicial (junto a GameManager).
///
/// Durante la reproducción cambia el GameState a Cinematic. El PlayerController
/// se congela automáticamente al detectar ese estado, y como Cinematic NO pausa
/// el AudioListener, el audio del VideoPlayer se escucha sin problemas.
///
/// El RawImage del video debe estar por encima del CanvasGroup negro en la jerarquía
/// para que, cuando se active tras el fade in, quede visible sobre el negro.
///
/// Skip: el jugador puede saltarse el video manteniendo el input Skip durante
/// 'holdToSkipDuration' segundos. Un Image (Filled, Radial 360) muestra el progreso.
/// </summary>
[DisallowMultipleComponent]
public class VideoCutsceneManager : MonoBehaviour
{
    public static VideoCutsceneManager Instance { get; private set; }

    [Header("UI")]
    [Tooltip("CanvasGroup negro fullscreen que cubre la pantalla durante los fades.")]
    [SerializeField] private CanvasGroup blackOverlay;

    [Tooltip("GameObject del RawImage donde se renderiza el video. Debe estar por encima del blackOverlay en la jerarquía.")]
    [SerializeField] private GameObject videoDisplayRoot;

    [Tooltip("VideoPlayer configurado para renderizar a la RenderTexture del RawImage y reproducir audio por AudioSource.")]
    [SerializeField] private VideoPlayer videoPlayer;

    [Header("Configuración")]
    [SerializeField, Min(0f)] private float fadeDuration = 0.5f;

    [Header("Skip mantenido")]
    [Tooltip("Si está activo, mantener el input Skip durante 'holdToSkipDuration' segundos interrumpe el video.")]
    [SerializeField] private bool allowSkip = true;

    [Tooltip("Segundos que el jugador debe mantener Skip para saltarse el video.")]
    [SerializeField, Min(0.05f)] private float holdToSkipDuration = 1f;

    [Tooltip("Image (Filled, Radial 360) que se rellena mientras se mantiene Skip. Opcional.")]
    [SerializeField] private Image skipFillImage;

    [Tooltip("Root de la UI del prompt de skip (ej: icono E + fill). Se activa sólo durante la reproducción del video. Opcional.")]
    [SerializeField] private GameObject skipPromptRoot;

    private bool isPlaying;
    private bool skipRequested;
    private bool videoFinished;

    /// <summary>Indica si hay un video reproduciéndose actualmente.</summary>
    public bool IsPlaying => isPlaying;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (blackOverlay != null) blackOverlay.alpha = 0f;
        if (videoDisplayRoot != null) videoDisplayRoot.SetActive(false);
        if (skipPromptRoot != null) skipPromptRoot.SetActive(false);
        if (skipFillImage != null) skipFillImage.fillAmount = 0f;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// Reproduce un VideoClip con la secuencia: fade a negro → video → fade desde negro.
    /// Cambia el GameState a Cinematic durante la reproducción y lo restaura a Gameplay al terminar.
    /// </summary>
    /// <param name="clip">VideoClip a reproducir.</param>
    /// <param name="onFinish">Callback opcional invocado al terminar la secuencia completa (incluye el fade out final).</param>
    public void Play(VideoClip clip, Action onFinish = null)
    {
        if (clip == null)
        {
            Debug.LogWarning("[VideoCutsceneManager] Se intentó reproducir un VideoClip null.", this);
            onFinish?.Invoke();
            return;
        }

        if (isPlaying)
        {
            Debug.LogWarning("[VideoCutsceneManager] Ya hay un video en reproducción. Se ignora la nueva llamada.", this);
            return;
        }

        if (blackOverlay == null || videoDisplayRoot == null || videoPlayer == null)
        {
            Debug.LogError("[VideoCutsceneManager] Faltan referencias en el inspector (blackOverlay, videoDisplayRoot o videoPlayer).", this);
            onFinish?.Invoke();
            return;
        }

        StartCoroutine(PlayRoutine(clip, onFinish));
    }

    private IEnumerator PlayRoutine(VideoClip clip, Action onFinish)
    {
        isPlaying = true;
        skipRequested = false;
        videoFinished = false;

        InputManager inputManager = InputManager.Instance;

        // Cinematic congela transiciones de PlayerController, pero PlayerMotor sigue
        // leyendo InputManager.MoveInput. Deshabilitar input zerea el move/look y
        // el motor decelera a 0; Skip/Pause siguen funcionando (no respetan IsInputEnabled).
        GameManager.Instance.SetGameState(GameManager.GameState.Cinematic);
        if (inputManager != null) inputManager.DisableInput();

        // Preparar el video en paralelo al fade in para minimizar latencia perceptible
        videoPlayer.clip = clip;
        videoPlayer.Prepare();

        yield return Fade(0f, 1f, fadeDuration);

        while (!videoPlayer.isPrepared)
            yield return null;

        videoPlayer.loopPointReached += HandleVideoFinished;
        videoDisplayRoot.SetActive(true);
        videoPlayer.Play();

        if (allowSkip && skipPromptRoot != null) skipPromptRoot.SetActive(true);
        if (skipFillImage != null) skipFillImage.fillAmount = 0f;

        float skipHoldTime = 0f;

        // Si Interact y Skip comparten tecla (típicamente E), el jugador queda manteniéndola
        // tras interactuar y dispararía el skip al instante. Exigir un release primero.
        bool requireRelease = allowSkip && inputManager != null && inputManager.IsSkipHeld;

        while (!videoFinished && !skipRequested)
        {
            if (allowSkip && inputManager != null && holdToSkipDuration > 0f)
            {
                bool held = inputManager.IsSkipHeld;

                if (requireRelease)
                {
                    if (!held) requireRelease = false;
                    skipHoldTime = 0f;
                }
                else if (held)
                {
                    skipHoldTime += Time.unscaledDeltaTime;
                    if (skipHoldTime >= holdToSkipDuration)
                        skipRequested = true;
                }
                else
                {
                    // Reset inmediato al soltar — feedback snappy
                    skipHoldTime = 0f;
                }

                if (skipFillImage != null)
                    skipFillImage.fillAmount = Mathf.Clamp01(skipHoldTime / holdToSkipDuration);
            }

            yield return null;
        }

        videoPlayer.loopPointReached -= HandleVideoFinished;

        if (skipPromptRoot != null) skipPromptRoot.SetActive(false);
        if (skipFillImage != null) skipFillImage.fillAmount = 0f;

        videoPlayer.Stop();
        videoDisplayRoot.SetActive(false);

        yield return Fade(1f, 0f, fadeDuration);

        if (inputManager != null) inputManager.EnableInput();
        GameManager.Instance.SetGameState(GameManager.GameState.Gameplay);

        isPlaying = false;
        onFinish?.Invoke();
    }

    private IEnumerator Fade(float from, float to, float duration)
    {
        if (duration <= 0f)
        {
            blackOverlay.alpha = to;
            yield break;
        }

        float t = 0f;
        while (t < duration)
        {
            // unscaledDeltaTime: el fade sigue corriendo aunque Time.timeScale sea 0
            t += Time.unscaledDeltaTime;
            blackOverlay.alpha = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }
        blackOverlay.alpha = to;
    }

    private void HandleVideoFinished(VideoPlayer vp) => videoFinished = true;
}
