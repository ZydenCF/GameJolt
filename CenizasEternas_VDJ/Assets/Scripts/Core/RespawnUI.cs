using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Maneja la UI de respawn: fade, panel de intentos y Game Over.
/// </summary>
public class RespawnUI : MonoBehaviour
{
    [Header("Fade")]
    [Tooltip("CanvasGroup del panel negro para fade.")]
    [SerializeField] private CanvasGroup fadeCanvasGroup;

    [Tooltip("Duración del fade in/out.")]
    [SerializeField] private float fadeDuration = 0.5f;

    [Header("Panel de Intentos")]
    [Tooltip("GameObject del panel que muestra intentos restantes.")]
    [SerializeField] private GameObject attemptsPanel;

    [Tooltip("Texto que muestra el número de intentos.")]
    [SerializeField] private TextMeshProUGUI attemptsText;

    [Tooltip("Transform del texto para la animación de escala.")]
    [SerializeField] private RectTransform attemptsTextTransform;

    [Header("Animación de Intentos")]
    [Tooltip("Duración de la animación de escala.")]
    [SerializeField] private float scaleAnimationDuration = 0.4f;

    [Tooltip("Escala máxima del rebote.")]
    [SerializeField] private float bounceScale = 1.3f;

    [Header("Panel Game Over")]
    [Tooltip("GameObject del panel de Game Over.")]
    [SerializeField] private GameObject gameOverPanel;

    [Tooltip("Botón de Reintentar.")]
    [SerializeField] private Button retryButton;

    [Tooltip("Botón de Menú.")]
    [SerializeField] private Button menuButton;

    private void Awake()
    {
        // Estado inicial
        if (fadeCanvasGroup != null)
        {
            fadeCanvasGroup.alpha = 0f;
            fadeCanvasGroup.gameObject.SetActive(false);
        }

        if (attemptsPanel != null)
        {
            attemptsPanel.SetActive(false);
        }

        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(false);
        }
    }

    private void OnEnable()
    {
        // Suscribir botones
        if (retryButton != null)
        {
            retryButton.onClick.AddListener(OnRetryClicked);
        }

        if (menuButton != null)
        {
            menuButton.onClick.AddListener(OnMenuClicked);
        }
    }

    private void OnDisable()
    {
        if (retryButton != null)
        {
            retryButton.onClick.RemoveListener(OnRetryClicked);
        }

        if (menuButton != null)
        {
            menuButton.onClick.RemoveListener(OnMenuClicked);
        }
    }

    // ─── Fade ────────────────────────────────────────────────────

    /// <summary>
    /// Fade in (oscurece la pantalla).
    /// </summary>
    public IEnumerator FadeIn()
    {
        if (fadeCanvasGroup == null)
            yield break;

        fadeCanvasGroup.gameObject.SetActive(true);
        float elapsed = 0f;

        while (elapsed < fadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            fadeCanvasGroup.alpha = Mathf.Lerp(0f, 1f, elapsed / fadeDuration);
            yield return null;
        }

        fadeCanvasGroup.alpha = 1f;
    }

    /// <summary>
    /// Fade out (aclara la pantalla).
    /// </summary>
    public IEnumerator FadeOut()
    {
        if (fadeCanvasGroup == null)
            yield break;

        float elapsed = 0f;

        while (elapsed < fadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            fadeCanvasGroup.alpha = Mathf.Lerp(1f, 0f, elapsed / fadeDuration);
            yield return null;
        }

        fadeCanvasGroup.alpha = 0f;
        fadeCanvasGroup.gameObject.SetActive(false);
    }

    // ─── Panel de Intentos ───────────────────────────────────────

    /// <summary>
    /// Muestra los intentos restantes con animación de rebote.
    /// </summary>
    public IEnumerator ShowAttemptsRemaining(int attempts)
    {
        if (attemptsPanel == null || attemptsText == null || attemptsTextTransform == null)
            yield break;

        // Mostrar panel
        attemptsPanel.SetActive(true);

        // Configurar texto inicial (con el valor anterior para la animación)
        int previousAttempts = attempts + 1;
        attemptsText.text = previousAttempts.ToString();
        attemptsTextTransform.localScale = Vector3.one;

        // Esperar un momento antes de la animación
        yield return new WaitForSecondsRealtime(0.3f);

        // Fase 1: Reducir escala a 0
        yield return ScaleTransform(attemptsTextTransform, Vector3.one, Vector3.zero, scaleAnimationDuration * 0.3f);

        // Cambiar el número
        attemptsText.text = attempts.ToString();

        // Fase 2: Escalar de 0 a bounceScale (sobrepasa)
        yield return ScaleTransform(attemptsTextTransform, Vector3.zero, Vector3.one * bounceScale, scaleAnimationDuration * 0.4f);

        // Fase 3: Rebote de bounceScale a 1 (efecto elástico)
        yield return ScaleTransform(attemptsTextTransform, Vector3.one * bounceScale, Vector3.one, scaleAnimationDuration * 0.3f);

        // Esperar un momento mostrando el resultado
        yield return new WaitForSecondsRealtime(0.5f);

        // Ocultar panel
        attemptsPanel.SetActive(false);
    }

    private IEnumerator ScaleTransform(RectTransform target, Vector3 from, Vector3 to, float duration)
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = elapsed / duration;

            // Usar SmoothStep para suavizar
            t = t * t * (3f - 2f * t);

            target.localScale = Vector3.Lerp(from, to, t);
            yield return null;
        }

        target.localScale = to;
    }

    // ─── Panel Game Over ─────────────────────────────────────────

    /// <summary>
    /// Muestra el panel de Game Over.
    /// Delega el cambio de timeScale y cursor al GameManager mediante
    /// GameState.GameOver para que el estado global quede consistente
    /// (evita que PauseManager permita abrir el menú de pausa encima).
    /// </summary>
    public void ShowGameOverPanel()
    {
        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(true);
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.SetGameState(GameManager.GameState.GameOver);
        }
        else
        {
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    /// <summary>
    /// Oculta el panel de Game Over.
    /// </summary>
    public void HideGameOverPanel()
    {
        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(false);
        }
    }

    // ─── Botones ─────────────────────────────────────────────────

    private void OnRetryClicked()
    {
        if (LevelManager.Instance != null)
        {
            LevelManager.Instance.RestartLevel();
        }
    }

    private void OnMenuClicked()
    {
        if (LevelManager.Instance != null)
        {
            LevelManager.Instance.ReturnToLobby();
        }
    }
}