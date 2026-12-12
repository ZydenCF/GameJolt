using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// Controlador del sistema de pausa.
/// Maneja la navegación entre PausePanel y SettingsPanel,
/// escucha el input de pausa y coordina con GameManager.
/// 
/// IMPORTANTE: Almacena el estado previo a la pausa para restaurarlo correctamente.
/// Esto permite pausar durante cinemáticas sin perder el estado Cinematic al despausar.
/// </summary>
public class PauseManager : MonoBehaviour
{
    private enum PauseState
    {
        None,
        PauseMenu,
        Settings
    }

    [Header("Paneles")]
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private GameObject settingsPanel;

    [Header("Botones - Pause Panel")]
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button settingsButton;

    [Header("Botones - Settings Panel")]
    [SerializeField] private Button backButton;

    [Header("Selección por defecto (para Gamepad)")]
    [Tooltip("Botón seleccionado al abrir el panel de pausa.")]
    [SerializeField] private Selectable pausePanelFirstSelected;

    [Tooltip("Botón seleccionado al abrir el panel de settings.")]
    [SerializeField] private Selectable settingsPanelFirstSelected;

    private PauseState currentPauseState = PauseState.None;
    private InputManager inputManager;
    private EventSystem eventSystem;

    // Estado del juego previo a la pausa para restaurar correctamente
    private GameManager.GameState stateBeforePause;

    private void Awake()
    {
        // Asegurar que los paneles empiecen desactivados
        if (pausePanel != null) pausePanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
    }

    private void OnEnable()
    {
        inputManager = InputManager.Instance;
        eventSystem = EventSystem.current;

        if (inputManager != null)
        {
            inputManager.OnPausePressed += HandlePauseInput;
        }

        // Suscribir botones
        if (resumeButton != null) resumeButton.onClick.AddListener(OnResumeClicked);
        if (settingsButton != null) settingsButton.onClick.AddListener(OnSettingsClicked);
        if (backButton != null) backButton.onClick.AddListener(OnBackClicked);

        // Escuchar cambios de estado del juego para sincronizar
        GameManager.OnGameStateChanged += HandleGameStateChanged;
    }

    private void OnDisable()
    {
        if (inputManager != null)
        {
            inputManager.OnPausePressed -= HandlePauseInput;
        }

        if (resumeButton != null) resumeButton.onClick.RemoveListener(OnResumeClicked);
        if (settingsButton != null) settingsButton.onClick.RemoveListener(OnSettingsClicked);
        if (backButton != null) backButton.onClick.RemoveListener(OnBackClicked);

        GameManager.OnGameStateChanged -= HandleGameStateChanged;
    }

    // ─── Manejo del input de pausa ───────────────────────────────

    private void HandlePauseInput()
    {
        switch (currentPauseState)
        {
            case PauseState.None:
                // Solo pausar si estamos en Gameplay o Cinematic
                GameManager.GameState currentGameState = GameManager.Instance.CurrentGameState;
                if (currentGameState == GameManager.GameState.Gameplay
                 || currentGameState == GameManager.GameState.Cinematic)
                {
                    // Guardar el estado actual para restaurarlo al despausar
                    stateBeforePause = currentGameState;
                    OpenPauseMenu();
                }
                break;

            case PauseState.PauseMenu:
                // Estamos en el menú de pausa, resumir
                ResumeGame();
                break;

            case PauseState.Settings:
                // Estamos en settings, volver al menú de pausa
                OpenPauseMenu();
                break;
        }
    }

    // ─── Navegación entre paneles ────────────────────────────────

    private void OpenPauseMenu()
    {
        // Cambiar estado del juego a Pause si no lo está
        if (GameManager.Instance.CurrentGameState != GameManager.GameState.Pause)
        {
            GameManager.Instance.SetGameState(GameManager.GameState.Pause);
        }

        currentPauseState = PauseState.PauseMenu;

        // Mostrar panel de pausa, ocultar settings
        if (pausePanel != null) pausePanel.SetActive(true);
        if (settingsPanel != null) settingsPanel.SetActive(false);

        // Seleccionar el primer botón para navegación con gamepad
        SelectUIElement(pausePanelFirstSelected);
    }

    private void OpenSettings()
    {
        currentPauseState = PauseState.Settings;

        // Mostrar settings, ocultar pausa
        if (pausePanel != null) pausePanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);

        // Seleccionar el primer botón de settings
        SelectUIElement(settingsPanelFirstSelected);
    }

    private void ResumeGame()
    {
        currentPauseState = PauseState.None;

        // Ocultar todos los paneles
        if (pausePanel != null) pausePanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);

        // Restaurar el estado previo a la pausa (Gameplay o Cinematic)
        GameManager.Instance.SetGameState(stateBeforePause);

        // Limpiar selección de UI
        ClearUISelection();
    }

    // ─── Handlers de botones ─────────────────────────────────────

    private void OnResumeClicked()
    {
        ResumeGame();
    }

    private void OnSettingsClicked()
    {
        OpenSettings();
    }

    private void OnBackClicked()
    {
        OpenPauseMenu();
    }

    // ─── Sincronización con GameManager ──────────────────────────

    private void HandleGameStateChanged(GameManager.GameState previousState, GameManager.GameState newState)
    {
        // Si el juego vuelve a Gameplay/Cinematic, o entra en GameOver/Menu desde otro lugar
        // (no desde este manager), asegurarse de cerrar los paneles. En GameOver el panel
        // de Game Over toma el control y la pausa debe quedar inerte.
        if ((newState == GameManager.GameState.Gameplay
          || newState == GameManager.GameState.Cinematic
          || newState == GameManager.GameState.GameOver
          || newState == GameManager.GameState.Menu)
            && currentPauseState != PauseState.None)
        {
            currentPauseState = PauseState.None;
            if (pausePanel != null) pausePanel.SetActive(false);
            if (settingsPanel != null) settingsPanel.SetActive(false);
            ClearUISelection();
        }

        // Si entra en pausa desde otro lugar (ej: alt+tab en GameManager),
        // abrir el menú de pausa y guardar el estado previo
        if (newState == GameManager.GameState.Pause && currentPauseState == PauseState.None)
        {
            stateBeforePause = previousState;
            OpenPauseMenu();
        }
    }

    // ─── Utilidades de UI ────────────────────────────────────────

    private void SelectUIElement(Selectable element)
    {
        if (eventSystem == null)
        {
            eventSystem = EventSystem.current;
        }

        if (eventSystem != null && element != null)
        {
            eventSystem.SetSelectedGameObject(element.gameObject);
        }
    }

    private void ClearUISelection()
    {
        if (eventSystem == null)
        {
            eventSystem = EventSystem.current;
        }

        if (eventSystem != null)
        {
            eventSystem.SetSelectedGameObject(null);
        }
    }
}