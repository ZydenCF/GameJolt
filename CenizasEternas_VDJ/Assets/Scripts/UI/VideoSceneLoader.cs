using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Reproduce el video de la escena de intro y, al terminar, hace fade a negro y
/// carga la escena destino.
///
/// Además permite "mantener para finalizar": mientras el jugador mantiene la tecla
/// configurada, un Image (Filled) se rellena de 0 a 1 en 'holdToFinishDuration'
/// segundos; al llegar a 1 se da la cinemática por finalizada y se dispara la misma
/// transición que cuando el video termina solo. Al soltar, el relleno se vacía.
///
/// El input se lee del InputManager (acción Skip) si existe; si no — la escena de
/// intro puede arrancar sin ese singleton persistente — cae a un sondeo autónomo
/// de teclado/mouse/gamepad mediante el nuevo Input System.
/// </summary>
[RequireComponent(typeof(VideoPlayer))]
public class VideoSceneLoader : MonoBehaviour
{
    [Header("Video")]
    [SerializeField] private bool playOnStart = true;

    [Header("Escena destino")]
    [SerializeField] private string sceneToLoad = "";
    [SerializeField] private bool useLoadSceneAsync = false;

    [Header("Fade Out")]
    [SerializeField] private CanvasGroup fadeCanvasGroup;
    [SerializeField, Min(0f)] private float fadeDuration = 1f;
    [SerializeField, Min(0f)] private float delayBeforeFade = 0f;
    [SerializeField] private AnimationCurve fadeCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);

    [Header("Mantener para finalizar")]
    [Tooltip("Si está activo, mantener la tecla rellena el Image y finaliza la cinemática al llenarse.")]
    [SerializeField] private bool allowHoldToFinish = true;

    [Tooltip("Image (tipo Filled) que se rellena de 0 a 1 mientras se mantiene la tecla.")]
    [SerializeField] private Image holdFillImage;

    [Tooltip("Segundos que hay que mantener la tecla para llenar el Image y finalizar.")]
    [SerializeField, Min(0.05f)] private float holdToFinishDuration = 1.5f;

    [Tooltip("Tecla a mantener cuando no hay InputManager en la escena (fallback autónomo).")]
    [SerializeField] private Key holdKey = Key.Space;

    [Tooltip("También permitir mantener el clic izquierdo del mouse (fallback autónomo).")]
    [SerializeField] private bool allowMouseHold = true;

    [Tooltip("Velocidad de vaciado al soltar, relativa a la de llenado. 0 = reseteo instantáneo.")]
    [SerializeField, Min(0f)] private float releaseDrainMultiplier = 2f;

    private VideoPlayer videoPlayer;
    private bool isTransitioning = false;
    private float holdProgress = 0f;

    private void Awake()
    {
        videoPlayer = GetComponent<VideoPlayer>();
        videoPlayer.isLooping = false;
        videoPlayer.loopPointReached += OnVideoFinished;

        // Asegurar que el canvas arranca transparente y no bloquea input
        if (fadeCanvasGroup != null)
        {
            fadeCanvasGroup.alpha = 0f;
            fadeCanvasGroup.blocksRaycasts = false;
            fadeCanvasGroup.interactable = false;
        }

        if (holdFillImage != null)
            holdFillImage.fillAmount = 0f;
    }

    private void Start()
    {
        // Modo cinemática: el AudioManager silencia la música de fondo (que viene del menú)
        // mientras dure la cinemática; el video trae su propio audio. Al cargar la siguiente
        // escena, su GameManager restaura el estado a Gameplay y la música vuelve a su valor.
        // Guardado con '?.' por si la escena de intro se ejecuta aislada sin GameManager.
        GameManager.Instance?.SetGameState(GameManager.GameState.Cinematic);

        if (playOnStart)
            videoPlayer.Play();
    }

    private void Update()
    {
        if (!allowHoldToFinish || isTransitioning || holdToFinishDuration <= 0f)
            return;

        // Usar tiempo no escalado: el llenado sigue funcionando aunque Time.timeScale sea 0
        float step = Time.unscaledDeltaTime / holdToFinishDuration;

        if (IsHoldInputActive())
        {
            holdProgress += step;
        }
        else if (releaseDrainMultiplier <= 0f)
        {
            // Reseteo instantáneo al soltar
            holdProgress = 0f;
        }
        else
        {
            holdProgress -= step * releaseDrainMultiplier;
        }

        holdProgress = Mathf.Clamp01(holdProgress);

        if (holdFillImage != null)
            holdFillImage.fillAmount = holdProgress;

        if (holdProgress >= 1f)
            BeginTransition();
    }

    /// <summary>
    /// Devuelve true mientras el input de "mantener" esté activo.
    /// Reutiliza la acción Skip del InputManager si está presente; si no, sondea
    /// teclado/mouse/gamepad directamente con el nuevo Input System.
    /// </summary>
    private bool IsHoldInputActive()
    {
        if (InputManager.Instance != null)
            return InputManager.Instance.IsSkipHeld;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard[holdKey].isPressed)
            return true;

        if (allowMouseHold)
        {
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.isPressed)
                return true;
        }

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null && gamepad.buttonSouth.isPressed)
            return true;

        return false;
    }

    private void OnVideoFinished(VideoPlayer vp) => BeginTransition();

    /// <summary>Da la cinemática por finalizada e inicia el fade + carga de escena (una sola vez).</summary>
    private void BeginTransition()
    {
        if (isTransitioning) return;
        isTransitioning = true;

        if (holdFillImage != null)
            holdFillImage.fillAmount = 1f;

        StartCoroutine(FadeAndLoadScene());
    }

    private IEnumerator FadeAndLoadScene()
    {
        if (delayBeforeFade > 0f)
            yield return new WaitForSeconds(delayBeforeFade);

        // Fade a negro
        if (fadeCanvasGroup != null && fadeDuration > 0f)
        {
            fadeCanvasGroup.blocksRaycasts = true;

            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeDuration);
                fadeCanvasGroup.alpha = fadeCurve.Evaluate(t);
                yield return null;
            }

            fadeCanvasGroup.alpha = 1f;
        }
        else if (fadeCanvasGroup != null)
        {
            fadeCanvasGroup.alpha = 1f;
        }

        // Cargar escena
        if (string.IsNullOrEmpty(sceneToLoad))
        {
            Debug.LogWarning("[VideoSceneLoader] No se asignó escena destino.");
            yield break;
        }

        if (useLoadSceneAsync)
            SceneManager.LoadSceneAsync(sceneToLoad);
        else
            SceneManager.LoadScene(sceneToLoad);
    }

    private void OnDestroy()
    {
        if (videoPlayer != null)
            videoPlayer.loopPointReached -= OnVideoFinished;
    }
}
