using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// HUD principal del juego. Solo escucha eventos y actualiza visuals.
/// No contiene lógica de gameplay.
/// 
/// Se oculta automáticamente cuando el GameState cambia a Cinematic
/// y se restaura al volver a Gameplay.
///
/// SETUP:
/// 1. Crear un Canvas con los elementos UI.
/// 2. Asignar las referencias en el Inspector.
/// 3. healthStateSprites: array de 4 sprites (índice 0 = 0 vida, 1 = 1 vida, 2 = 2 vidas, 3 = 3 vidas).
/// 4. healthFillImage y magicFillImage: Images con Image Type = Filled.
/// 5. Asignar hudRoot al CanvasGroup raíz del HUD para el ocultado durante cinemáticas.
/// </summary>
public class GameHUD : MonoBehaviour
{
    [Header("Vida - Imagen de Estado")]
    [Tooltip("Image UI que muestra el estado visual del jugador según su vida.")]
    [SerializeField] private Image healthStateImage;

    [Tooltip("Sprites por nivel de vida. Índice 0 = 0 vida (muerto), 1 = 1 vida, 2 = 2 vidas, 3 = 3 vidas.")]
    [SerializeField] private Sprite[] healthStateSprites;

    [Header("Vida - Barra")]
    [Tooltip("Image con fillAmount para la barra de vida.")]
    [SerializeField] private Image healthFillImage;

    [Tooltip("Velocidad del lerp visual de la barra de vida.")]
    [SerializeField] private float healthLerpSpeed = 5f;

    [Header("Vida - Fade")]
    [Tooltip("CanvasGroup que envuelve el área de vida (barra + imagen de estado). Aparece al recibir daño o curar; se oculta sola unos segundos después del último cambio.")]
    [SerializeField] private CanvasGroup healthCanvasGroup;

    [Tooltip("Segundos que la barra de vida permanece visible tras el último cambio, antes de empezar el fade-out.")]
    [SerializeField] private float healthVisibleDuration = 2f;

    [Tooltip("Duración del fade in/out de la barra de vida.")]
    [SerializeField] private float healthFadeDuration = 0.4f;

    [Header("Magia - Barra")]
    [Tooltip("Image con fillAmount para la barra de magia.")]
    [SerializeField] private Image magicFillImage;

    [Header("Magia - Fade")]
    [Tooltip("CanvasGroup que envuelve la barra de magia. Visible mientras el maná está siendo consumido (el valor baja); fade-out apenas deja de bajar (regenerando o llena).")]
    [SerializeField] private CanvasGroup magicCanvasGroup;

    [Tooltip("Duración del fade in/out de la barra de magia.")]
    [SerializeField] private float magicFadeDuration = 0.3f;

    [Header("Intentos")]
    [Tooltip("Texto que muestra los intentos restantes (ej: 'x3').")]
    [SerializeField] private TextMeshProUGUI attemptsText;

    [Header("Score")]
    [Tooltip("Texto que muestra el puntaje actual.")]
    [SerializeField] private TextMeshProUGUI scoreText;

    [Header("Tutorial")]
    [Tooltip("Contenedor del texto de tutorial. Se activa/desactiva según corresponda.")]
    [SerializeField] private GameObject tutorialTextRoot;

    [Tooltip("Texto que muestra el contenido del tutorial actual.")]
    [SerializeField] private TextMeshProUGUI tutorialText;

    [Header("Tutorial - Skip Prompt")]
    [Tooltip("Contenedor del prompt de skip (separado del InteractionPromptUI para evitar conflictos).")]
    [SerializeField] private GameObject skipPromptRoot;

    [Tooltip("Texto del prompt de skip (ej: 'Skip with E').")]
    [SerializeField] private TextMeshProUGUI skipPromptText;

    [Header("Cinemáticas")]
    [Tooltip("CanvasGroup raíz del HUD. Se oculta en modo Cinematic y se restaura en Gameplay.")]
    [SerializeField] private CanvasGroup hudRoot;

    /// <summary>
    /// CanvasGroup raíz del HUD. Expuesto para que herramientas de editor
    /// (ej: preview del TutorialTrigger) puedan animar la opacidad sin tocar runtime.
    /// </summary>
    public CanvasGroup HudRoot => hudRoot;

    // ─── Referencias cacheadas ───────────────────────────────────

    private PlayerHealth playerHealth;
    private LevelManager levelManager;
    private MagicSystem magicSystem;
    private ScoreManager scoreManager;

    // ─── Lerp de barra de vida ───────────────────────────────────

    private float healthFillTarget;
    private float healthFillCurrent;

    // ─── Fade de barra de vida ────────────────────────────────────

    private Coroutine healthFadeRoutine;
    private float healthHideTimer;
    private bool healthBarVisible;

    // ─── Fade de barra de magia ───────────────────────────────────

    private Coroutine magicFadeRoutine;
    private bool magicBarVisible;
    private float previousMagicValue;
    private bool magicValueInitialized;

    // ─── Lifecycle ───────────────────────────────────────────────

    private void Start()
    {
        CacheReferences();
        SubscribeEvents();
        InitializeHUD();
    }

    private void OnDestroy()
    {
        UnsubscribeEvents();
    }

    private void Update()
    {
        UpdateHealthBarLerp();
        UpdateHealthFadeTimer();
    }

    // ─── Inicialización ──────────────────────────────────────────

    private void CacheReferences()
    {
        Transform playerTransform = GameManager.Instance != null
            ? GameManager.Instance.PlayerTransform
            : null;

        if (playerTransform != null)
        {
            playerHealth = playerTransform.GetComponent<PlayerHealth>();
        }

        levelManager = LevelManager.Instance;
        magicSystem = MagicSystem.Instance;
        scoreManager = ScoreManager.Instance;
    }

    private void SubscribeEvents()
    {
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged += HandleHealthChanged;
        }

        if (levelManager != null)
        {
            levelManager.OnAttemptsChanged += HandleAttemptsChanged;
            levelManager.OnPlayerRespawned += HandlePlayerRespawned;
        }

        if (magicSystem != null)
        {
            magicSystem.OnMagicChanged += HandleMagicChanged;
        }

        if (scoreManager != null)
        {
            scoreManager.OnScoreChanged += HandleScoreChanged;
        }

        GameManager.OnGameStateChanged += HandleGameStateChanged;
    }

    private void UnsubscribeEvents()
    {
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged -= HandleHealthChanged;
        }

        if (levelManager != null)
        {
            levelManager.OnAttemptsChanged -= HandleAttemptsChanged;
            levelManager.OnPlayerRespawned -= HandlePlayerRespawned;
        }

        if (magicSystem != null)
        {
            magicSystem.OnMagicChanged -= HandleMagicChanged;
        }

        if (scoreManager != null)
        {
            scoreManager.OnScoreChanged -= HandleScoreChanged;
        }

        GameManager.OnGameStateChanged -= HandleGameStateChanged;
    }

    /// <summary>
    /// Sincroniza el HUD con los valores actuales de cada sistema.
    /// </summary>
    private void InitializeHUD()
    {
        if (playerHealth != null)
        {
            int currentHealth = playerHealth.CurrentHealth;
            int maxHealth = playerHealth.MaxHealth;

            UpdateHealthStateImage(currentHealth);
            SetHealthBarImmediate(currentHealth, maxHealth);
        }

        if (levelManager != null)
        {
            UpdateAttemptsText(levelManager.CurrentAttempts);
        }

        if (magicSystem != null)
        {
            UpdateMagicFill(magicSystem.CurrentMagic, magicSystem.MaxMagic);

            // Baseline para poder detectar "bajó" (uso) vs "subió/quedó igual"
            // (regen o llena) desde el primer HandleMagicChanged real.
            previousMagicValue = magicSystem.CurrentMagic;
            magicValueInitialized = true;
        }

        if (scoreManager != null)
        {
            UpdateScoreText(scoreManager.CurrentScore);
        }

        // Tutorial y skip ocultos por defecto
        if (tutorialTextRoot != null)
        {
            tutorialTextRoot.SetActive(false);
        }

        if (skipPromptRoot != null)
        {
            skipPromptRoot.SetActive(false);
        }

        // Barras de vida y magia ocultas por defecto: recién aparecen cuando
        // corresponde (daño/cura, o uso de magia).
        if (healthCanvasGroup != null)
        {
            healthCanvasGroup.alpha = 0f;
        }

        if (magicCanvasGroup != null)
        {
            magicCanvasGroup.alpha = 0f;
        }
    }

    // ─── Handlers de eventos ─────────────────────────────────────

    private void HandleHealthChanged(int currentHealth, int maxHealth)
    {
        UpdateHealthStateImage(currentHealth);
        SetHealthBarTarget(currentHealth, maxHealth);
        ShowHealthBar();
    }

    private void HandleAttemptsChanged(int currentAttempts, int maxAttempts)
    {
        UpdateAttemptsText(currentAttempts);
    }

    private void HandlePlayerRespawned()
    {
        if (playerHealth != null)
        {
            int currentHealth = playerHealth.CurrentHealth;
            int maxHealth = playerHealth.MaxHealth;

            UpdateHealthStateImage(currentHealth);
            // Al respawnear, la barra se llena instantáneamente
            SetHealthBarImmediate(currentHealth, maxHealth);
            ShowHealthBar();
        }
    }

    private void HandleMagicChanged(float currentMagic, float maxMagic)
    {
        UpdateMagicFill(currentMagic, maxMagic);

        // Si bajó respecto al valor anterior, se está usando -> mostrar.
        // Si subió o quedó igual (regenerando o llena) -> ocultar.
        bool isBeingUsed = magicValueInitialized && currentMagic < previousMagicValue - 0.0001f;

        if (isBeingUsed)
            ShowMagicBar();
        else
            HideMagicBar();

        previousMagicValue = currentMagic;
        magicValueInitialized = true;
    }

    private void HandleScoreChanged(int currentScore)
    {
        UpdateScoreText(currentScore);
    }

    private void HandleGameStateChanged(GameManager.GameState previousGameState, GameManager.GameState newGameState)
    {
        // Ocultar todo el HUD en cinemáticas, restaurar al volver al gameplay
        if (newGameState == GameManager.GameState.Cinematic)
        {
            SetHUDVisible(false);
        }
        else if (newGameState == GameManager.GameState.Gameplay)
        {
            SetHUDVisible(true);
        }
    }

    // ─── Imagen de estado de vida ─────────────────────────────────

    /// <summary>
    /// Cambia el sprite de la imagen de estado según la vida actual.
    /// Clampea al rango del array para evitar IndexOutOfRange.
    /// </summary>
    private void UpdateHealthStateImage(int currentHealth)
    {
        if (healthStateImage == null || healthStateSprites == null || healthStateSprites.Length == 0)
            return;

        int index = Mathf.Clamp(currentHealth, 0, healthStateSprites.Length - 1);
        healthStateImage.sprite = healthStateSprites[index];
    }

    // ─── Barra de vida (lerp) ─────────────────────────────────────

    /// <summary>
    /// Establece el target del fill y deja que el lerp lo alcance suavemente.
    /// </summary>
    private void SetHealthBarTarget(int currentHealth, int maxHealth)
    {
        healthFillTarget = maxHealth > 0 ? (float)currentHealth / maxHealth : 0f;
    }

    /// <summary>
    /// Pone la barra de vida en su valor final sin transición.
    /// Usado en la inicialización y al respawnear.
    /// </summary>
    private void SetHealthBarImmediate(int currentHealth, int maxHealth)
    {
        healthFillTarget = maxHealth > 0 ? (float)currentHealth / maxHealth : 0f;
        healthFillCurrent = healthFillTarget;

        if (healthFillImage != null)
        {
            healthFillImage.fillAmount = healthFillCurrent;
        }
    }

    /// <summary>
    /// Interpola el fill de la barra de vida hacia el target cada frame.
    /// </summary>
    private void UpdateHealthBarLerp()
    {
        if (healthFillImage == null)
            return;

        // Ya llegó al target, no hacer nada
        if (Mathf.Approximately(healthFillCurrent, healthFillTarget))
            return;

        healthFillCurrent = Mathf.MoveTowards(healthFillCurrent, healthFillTarget, healthLerpSpeed * Time.deltaTime);
        healthFillImage.fillAmount = healthFillCurrent;
    }

    // ─── Barra de magia ───────────────────────────────────────────

    private void UpdateMagicFill(float currentMagic, float maxMagic)
    {
        if (magicFillImage != null)
        {
            magicFillImage.fillAmount = maxMagic > 0f ? currentMagic / maxMagic : 0f;
        }
    }

    // ─── Fade genérico ────────────────────────────────────────────

    /// <summary>
    /// Lerpea el alpha de un CanvasGroup hacia targetAlpha en duration segundos.
    /// Genérico: lo usan tanto la barra de vida como la de magia.
    /// </summary>
    private IEnumerator FadeCanvasGroup(CanvasGroup group, float targetAlpha, float duration)
    {
        if (group == null)
            yield break;

        float startAlpha = group.alpha;

        // Ya está en el valor objetivo: nada que animar.
        if (Mathf.Approximately(startAlpha, targetAlpha))
            yield break;

        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.0001f, duration);

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            group.alpha = Mathf.Lerp(startAlpha, targetAlpha, elapsed / safeDuration);
            yield return null;
        }

        group.alpha = targetAlpha;
    }

    // ─── Fade de barra de vida ────────────────────────────────────

    /// <summary>
    /// Hace fade-in de la barra de vida (si no estaba ya visible) y reinicia
    /// el timer de "tiempo visible" antes del próximo fade-out.
    /// </summary>
    private void ShowHealthBar()
    {
        if (healthCanvasGroup == null)
            return;

        healthHideTimer = healthVisibleDuration;

        if (healthBarVisible)
            return;

        healthBarVisible = true;

        if (healthFadeRoutine != null)
            StopCoroutine(healthFadeRoutine);

        healthFadeRoutine = StartCoroutine(FadeCanvasGroup(healthCanvasGroup, 1f, healthFadeDuration));
    }

    /// <summary>
    /// Cuenta regresiva del timer de visibilidad de la barra de vida; al
    /// llegar a 0, dispara el fade-out. Se llama desde Update().
    /// </summary>
    private void UpdateHealthFadeTimer()
    {
        if (!healthBarVisible)
            return;

        healthHideTimer -= Time.deltaTime;

        if (healthHideTimer > 0f)
            return;

        healthBarVisible = false;

        if (healthFadeRoutine != null)
            StopCoroutine(healthFadeRoutine);

        healthFadeRoutine = StartCoroutine(FadeCanvasGroup(healthCanvasGroup, 0f, healthFadeDuration));
    }

    // ─── Fade de barra de magia ───────────────────────────────────

    private void ShowMagicBar()
    {
        if (magicCanvasGroup == null || magicBarVisible)
            return;

        magicBarVisible = true;

        if (magicFadeRoutine != null)
            StopCoroutine(magicFadeRoutine);

        magicFadeRoutine = StartCoroutine(FadeCanvasGroup(magicCanvasGroup, 1f, magicFadeDuration));
    }

    private void HideMagicBar()
    {
        if (magicCanvasGroup == null || !magicBarVisible)
            return;

        magicBarVisible = false;

        if (magicFadeRoutine != null)
            StopCoroutine(magicFadeRoutine);

        magicFadeRoutine = StartCoroutine(FadeCanvasGroup(magicCanvasGroup, 0f, magicFadeDuration));
    }

    // ─── Intentos y Score ─────────────────────────────────────────

    private void UpdateAttemptsText(int currentAttempts)
    {
        if (attemptsText != null)
        {
            attemptsText.text = $"x{currentAttempts}";
        }
    }

    private void UpdateScoreText(int currentScore)
    {
        if (scoreText != null)
        {
            scoreText.text = $"Puntaje: {currentScore}";
        }
    }

    // ─── Visibilidad del HUD ─────────────────────────────────────

    /// <summary>
    /// Oculta o muestra el HUD completo modificando el CanvasGroup raíz.
    /// Usa alpha + blocksRaycasts para no interferir con otras UIs.
    /// </summary>
    private void SetHUDVisible(bool visible)
    {
        if (hudRoot == null)
            return;

        hudRoot.alpha = visible ? 1f : 0f;
        hudRoot.blocksRaycasts = visible;
        hudRoot.interactable = visible;
    }

    // ─── Tutorial ────────────────────────────────────────────────

    /// <summary>
    /// Muestra el texto de tutorial en el HUD.
    /// </summary>
    public void ShowTutorialText(string text)
    {
        if (tutorialText != null)
        {
            tutorialText.text = text;
        }

        if (tutorialTextRoot != null)
        {
            tutorialTextRoot.SetActive(true);
        }
    }

    /// <summary>
    /// Oculta el texto de tutorial del HUD.
    /// </summary>
    public void HideTutorialText()
    {
        if (tutorialTextRoot != null)
        {
            tutorialTextRoot.SetActive(false);
        }
    }

    /// <summary>
    /// Muestra el prompt de skip del tutorial.
    /// Separado del InteractionPromptUI para evitar que PlayerInteractor lo pise.
    /// </summary>
    public void ShowSkipPrompt(string message)
    {
        if (skipPromptText != null)
        {
            skipPromptText.text = message;
        }

        if (skipPromptRoot != null)
        {
            skipPromptRoot.SetActive(true);
        }
    }

    /// <summary>
    /// Oculta el prompt de skip del tutorial.
    /// </summary>
    public void HideSkipPrompt()
    {
        if (skipPromptRoot != null)
        {
            skipPromptRoot.SetActive(false);
        }
    }
}