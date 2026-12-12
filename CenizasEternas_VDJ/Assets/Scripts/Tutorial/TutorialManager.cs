using System;
using UnityEngine;
using UnityEngine.Video;

/// <summary>
/// Singleton de escena que orquesta las secuencias de tutorial.
/// Centraliza las referencias compartidas (cámara, HUD, cartel)
/// para que los TutorialTrigger individuales solo contengan datos.
///
/// Flujo:
/// 1. El jugador interactúa con un TutorialTrigger, que llama StartTutorial().
/// 2. Se detiene al jugador y se bloquea el input.
/// 3. Se entra en GameState.Cinematic.
/// 4. El cartel se mueve por waypoints mirando al siguiente punto.
/// 5. Al llegar, rota hacia el jugador.
/// 6. La cámara enfoca el cartel: si el trigger trae cameraPose, va a esa pose exacta;
///    si no, calcula la pose automáticamente entre cartel y jugador.
/// 7. Se muestra prompt "Skip with E" y texto tutorial en HUD.
/// 8. El jugador presiona Skip → se limpia todo, cámara retorna suave, vuelve a Gameplay.
///
/// SETUP:
/// 1. Colocar en la escena (no DontDestroyOnLoad, es por escena).
/// 2. Asignar referencias en el Inspector.
/// </summary>
public class TutorialManager : MonoBehaviour
{
    public static TutorialManager Instance { get; private set; }

    [Header("Referencias")]
    [Tooltip("El cartel reutilizable de la escena.")]
    [SerializeField] private TutorialSign tutorialSign;

    [Tooltip("Controlador de cámara principal.")]
    [SerializeField] private CameraController cameraController;

    [Tooltip("HUD del juego para texto de tutorial y prompt de skip.")]
    [SerializeField] private GameHUD gameHUD;

    [Header("Configuración")]
    [Tooltip("Mensaje del prompt para skipear el tutorial.")]
    [SerializeField] private string skipPromptMessage = "Skip with \"E\"";

    // ─── Estado interno ─────────────────────────────────────────

    private bool isActive;
    private bool canSkip;
    private string pendingTutorialText;
    private Transform pendingCameraPose;
    private InputManager inputManager;

    // Referencia al motor del jugador para detenerlo
    private PlayerMotor playerMotor;
    private PlayerAnimator playerAnimator;

    /// <summary>Indica si hay un tutorial en curso.</summary>
    public bool IsActive => isActive;

    /// <summary>
    /// Se dispara cuando un tutorial termina por completo (cámara ya retornó
    /// a orbital, input restaurado, GameState de vuelta en Gameplay).
    /// Útil para que el TutorialTrigger libere su lock anti-spam.
    /// </summary>
    public event Action OnTutorialEnded;

    // ─── Lifecycle ──────────────────────────────────────────────

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning($"[TutorialManager] Instancia duplicada en '{gameObject.name}'. Destruyendo.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void OnEnable()
    {
        inputManager = InputManager.Instance;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        if (isActive)
        {
            CleanupTutorial();
        }
    }

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Inicia una secuencia de tutorial completa.
    /// Llamado por TutorialTrigger al ser interactuado por el jugador.
    /// </summary>
    /// <param name="cameraPose">
    /// Pose explícita (posición + rotación) para la cámara durante el tutorial.
    /// Si es null, la cámara se posiciona automáticamente entre el cartel y el jugador.
    /// </param>
    public void StartTutorial(VideoClip sprite, string text, Vector3[] waypoints, Transform player, Transform cameraPose = null)
    {
        if (isActive)
        {
            Debug.LogWarning("[TutorialManager] Ya hay un tutorial en curso. Ignorando.");
            return;
        }

        isActive = true;
        canSkip = false;
        pendingTutorialText = text;
        pendingCameraPose = cameraPose;

        Debug.Log($"[TutorialManager] Iniciando tutorial: '{text}'");

        // 1. Detener al jugador completamente y bloquear input
        StopAndFreezePlayer(player);

        // 2. Entrar en modo cinemática. Los tutoriales conservan la música de fondo:
        //    suprimir el ducking automático antes de entrar en Cinematic (se restablece
        //    al terminar el tutorial, incluido el camino de destrucción por seguridad).
        AudioManager.Instance?.SetCinematicDuckingSuppressed(true);
        GameManager.Instance.SetGameState(GameManager.GameState.Cinematic);

        // 3. Activar el cartel con video y waypoints.
        //    El cartel rotará hacia cameraPose al llegar (fallback al jugador).
        Transform signLookAtTarget = cameraPose != null ? cameraPose : player;
        tutorialSign.OnArrived += HandleSignArrived;
        tutorialSign.Activate(sprite, waypoints, signLookAtTarget);
    }

    // ─── Control del jugador ─────────────────────────────────────

    /// <summary>
    /// Detiene toda velocidad del jugador y deshabilita el input.
    /// </summary>
    private void StopAndFreezePlayer(Transform player)
    {
        playerMotor = player.GetComponent<PlayerMotor>();

        if (playerMotor != null)
        {
            playerMotor.StopAllVelocity();
        }

        // Forzar el Animator a Idle para evitar que se quede en la animación de correr
        playerAnimator = player.GetComponent<PlayerAnimator>();

        if (playerAnimator != null)
        {
            playerAnimator.ForceIdleState();
        }

        if (inputManager != null)
        {
            inputManager.DisableInput();
        }
    }

    /// <summary>
    /// Restaura el input del jugador al terminar el tutorial.
    /// </summary>
    private void UnfreezePlayer()
    {
        if (inputManager != null)
        {
            inputManager.EnableInput();
        }

        playerMotor = null;
        playerAnimator = null;
    }

    // ─── Handlers de secuencia ───────────────────────────────────

    /// <summary>
    /// El cartel llegó al último waypoint y rotó hacia el jugador.
    /// </summary>
    private void HandleSignArrived()
    {
        tutorialSign.OnArrived -= HandleSignArrived;

        Debug.Log("[TutorialManager] Cartel llegó. Iniciando focus de cámara.");

        cameraController.OnFocusReached += HandleCameraFocusReached;

        if (pendingCameraPose != null)
        {
            // Pose explícita configurada en el TutorialTrigger
            cameraController.StartFocusAtPose(pendingCameraPose);
        }
        else
        {
            // Fallback al cálculo automático centrado en el cartel
            cameraController.StartFocus(tutorialSign.transform);
        }
    }

    /// <summary>
    /// La cámara llegó al punto de focus.
    /// Mostramos prompt de skip + texto tutorial y habilitamos skip.
    /// </summary>
    private void HandleCameraFocusReached()
    {
        cameraController.OnFocusReached -= HandleCameraFocusReached;

        Debug.Log("[TutorialManager] Cámara enfocada. Mostrando tutorial.");

        // Mostrar prompt de skip en el HUD (separado del InteractionPromptUI)
        if (gameHUD != null)
        {
            gameHUD.ShowSkipPrompt(skipPromptMessage);
            gameHUD.ShowTutorialText(pendingTutorialText);
        }

        // Habilitar skip y suscribirse al input
        canSkip = true;

        if (inputManager != null)
        {
            inputManager.OnSkipPressed += HandleSkipInput;
        }
    }

    /// <summary>
    /// El jugador presionó Skip. Terminar el tutorial.
    /// </summary>
    private void HandleSkipInput()
    {
        if (!canSkip)
            return;

        Debug.Log("[TutorialManager] Tutorial skipeado por el jugador.");
        EndTutorial();
    }

    // ─── Finalización ────────────────────────────────────────────

    /// <summary>
    /// Termina la secuencia del tutorial y devuelve todo a su estado normal.
    /// El input del jugador NO se restaura aquí: se espera a que la cámara
    /// complete su retorno orbital para evitar que el jugador pueda moverse
    /// mientras la cámara todavía está viajando de vuelta.
    /// </summary>
    private void EndTutorial()
    {
        canSkip = false;

        // Desuscribirse del input de skip
        if (inputManager != null)
        {
            inputManager.OnSkipPressed -= HandleSkipInput;
        }

        // Ocultar UI de tutorial
        if (gameHUD != null)
        {
            gameHUD.HideSkipPrompt();
            gameHUD.HideTutorialText();
        }

        // Desactivar el cartel
        tutorialSign.Deactivate();

        // Sacar la cámara del modo focus; iniciará el retorno suave a orbital.
        // El unfreeze del jugador y el cambio a Gameplay ocurren en HandleCameraReturnCompleted.
        cameraController.OnReturnCompleted += HandleCameraReturnCompleted;
        cameraController.StopFocus();

        isActive = false;
        pendingTutorialText = null;
        pendingCameraPose = null;

        Debug.Log("[TutorialManager] Tutorial finalizado. Esperando retorno de cámara para liberar al jugador.");
    }

    /// <summary>
    /// La cámara completó su retorno a la posición orbital.
    /// Ahora es seguro restaurar el input y volver a Gameplay.
    /// </summary>
    private void HandleCameraReturnCompleted()
    {
        cameraController.OnReturnCompleted -= HandleCameraReturnCompleted;

        UnfreezePlayer();
        AudioManager.Instance?.SetCinematicDuckingSuppressed(false);
        GameManager.Instance.SetGameState(GameManager.GameState.Gameplay);

        Debug.Log("[TutorialManager] Cámara en orbital. Input del jugador restaurado.");

        // Notificar al trigger que disparó este tutorial para que libere su lock.
        OnTutorialEnded?.Invoke();
    }

    /// <summary>
    /// Limpieza de seguridad en caso de destrucción durante un tutorial activo.
    /// </summary>
    private void CleanupTutorial()
    {
        if (tutorialSign != null)
        {
            tutorialSign.OnArrived -= HandleSignArrived;
        }

        if (cameraController != null)
        {
            cameraController.OnFocusReached -= HandleCameraFocusReached;
            cameraController.OnReturnCompleted -= HandleCameraReturnCompleted;
        }

        if (inputManager != null)
        {
            inputManager.OnSkipPressed -= HandleSkipInput;
        }

        if (gameHUD != null)
        {
            gameHUD.HideSkipPrompt();
            gameHUD.HideTutorialText();
        }

        UnfreezePlayer();

        // El AudioManager es persistente: restablecer la supresión aquí evita dejarla
        // "pegada" si la escena se descarga a mitad de un tutorial (rompería el ducking
        // de videos en la escena siguiente).
        AudioManager.Instance?.SetCinematicDuckingSuppressed(false);

        bool wasActive = isActive;
        isActive = false;
        canSkip = false;

        // Si había un tutorial corriendo, notificar para que los triggers liberen su lock.
        if (wasActive)
            OnTutorialEnded?.Invoke();
    }
}