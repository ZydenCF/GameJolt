using UnityEngine;

/// <summary>
/// Interactuable one-shot que muestra un texto en el canvas de tutorial del
/// HUD al ser recogido (en vez de reproducir un video, como
/// VideoCutsceneCollectible). Bloquea al jugador igual que VideoCutsceneManager
/// mientras el texto está visible: GameState.Cinematic (congela dash, salto,
/// ataque y las transiciones de animación del PlayerController) + DisableInput
/// (zerea move/look). Se libera cuando el jugador presiona Skip.
///
/// El skip usa OnSkipPressed (no OnInteractPressed) porque Skip es el único
/// input de acción que sigue disparando con el input deshabilitado — mismo
/// esquema que TutorialManager. Skip e Interactuar comparten la tecla E, así
/// que el prompt "Presioná E para continuar" sigue siendo válido.
///
/// Igual que TutorialManager, suprime el ducking de música al entrar en
/// Cinematic: los tutoriales de texto conservan la música de fondo.
///
/// A diferencia de VideoCutsceneCollectible, este objeto no delega a un
/// manager: habla directamente con GameHUD (ShowTutorialText/HideTutorialText,
/// ShowSkipPrompt/HideSkipPrompt).
///
/// SETUP:
/// 1. Igual que VideoCutsceneCollectible: collider trigger + InteractZone
///    (o lo que use tu InteractableBase para detección) en el objeto.
/// 2. Escribir el texto del tutorial en el campo Tutorial Text.
/// 3. Debe existir un GameHUD en la escena, con tutorialTextRoot/tutorialText
///    y skipPromptRoot/skipPromptText ya asignados en su propio Inspector.
/// </summary>
[DisallowMultipleComponent]
public class TextCutsceneCollectible : InteractableBase
{
    [Header("Texto")]
    [Tooltip("Texto que se muestra en el canvas de tutorial del HUD (GameHUD.ShowTutorialText).")]
    [SerializeField, TextArea(2, 5)] private string tutorialText;

    [Tooltip("Mensaje del prompt de skip (ej: 'Presioná E para continuar'). Se muestra vía GameHUD.ShowSkipPrompt.")]
    [SerializeField] private string skipPromptMessage = "Presioná E para continuar";

    [Tooltip("Segundos mínimos que el texto queda visible antes de aceptar el skip. Evita que el mismo input de Interactuar que recogió el objeto lo salte instantáneamente.")]
    [SerializeField] private float minReadTime = 0.3f;

    [Header("Rotación visual")]
    [SerializeField] private bool spin = true;
    [SerializeField] private Vector3 spinAxis = Vector3.up;
    [SerializeField] private float spinSpeed = 60f;

    [Tooltip("Transform a rotar. Si está vacío, rota este mismo GameObject.")]
    [SerializeField] private Transform spinTarget;

    [Header("Audio (Opcional)")]
    [Tooltip("Sonido al ser recolectado. Se reproduce en la posición del objeto y sobrevive a su desactivación.")]
    [SerializeField] private AudioEventSO collectSound;

    // ─── Estado interno ─────────────────────────────────────────

    private GameHUD gameHUD;
    private InputManager inputManager;

    private bool isReading;
    private float readEndTime;

    // ─── Lifecycle ────────────────────────────────────────────────

    private void Awake()
    {
        if (spinTarget == null) spinTarget = transform;
    }

    private void Start()
    {
        // No hay singleton en GameHUD, así que lo buscamos una vez en la escena
        // (incluye inactivos, por si el HUD arranca oculto por algún motivo).
        gameHUD = FindAnyObjectByType<GameHUD>(FindObjectsInactive.Include);
        inputManager = InputManager.Instance;

        if (gameHUD == null)
            Debug.LogWarning($"[{name}] No se encontró un GameHUD en la escena. El texto no va a poder mostrarse.", this);
    }

    private void Update()
    {
        if (!spin || spinTarget == null || isReading)
            return;

        spinTarget.Rotate(spinAxis, spinSpeed * Time.deltaTime, Space.Self);
    }

    private void OnDestroy()
    {
        // Red de seguridad: si el objeto se destruye a mitad de la lectura
        // (recarga de escena, salida al menú, etc.), restaurar input, ducking
        // y GameState, y no dejar el handler colgado.
        if (isReading)
        {
            EndReading();
            return;
        }

        GameManager.OnGameStateChanged -= HandleGameStateChangedWhileReading;

        if (inputManager != null)
            inputManager.OnSkipPressed -= HandleSkipPressed;
    }

    // ─── InteractableBase ───────────────────────────────────────

    public override bool CanInteract(PlayerInteractor interactor)
    {
        if (!base.CanInteract(interactor)) return false;
        return !string.IsNullOrEmpty(tutorialText);
    }

    protected override void OnInteract(PlayerInteractor interactor)
    {
        if (string.IsNullOrEmpty(tutorialText))
        {
            Debug.LogError($"[{name}] No tiene Tutorial Text asignado.", this);
            return;
        }

        // Congelar al jugador igual que VideoCutsceneManager/TutorialManager:
        // cortar la velocidad residual, deshabilitar el input (zerea move/look
        // y bloquea dash/salto/ataque) y entrar en Cinematic (el
        // PlayerController fuerza Idle y deja de evaluar transiciones).
        PlayerMotor playerMotor = interactor.GetComponent<PlayerMotor>();
        if (playerMotor != null)
            playerMotor.StopAllVelocity();

        if (inputManager != null)
            inputManager.DisableInput();

        // Los tutoriales de texto conservan la música: suprimir el ducking
        // automático antes de entrar en Cinematic (se restablece en EndReading).
        AudioManager.Instance?.SetCinematicDuckingSuppressed(true);
        GameManager.Instance.SetGameState(GameManager.GameState.Cinematic);

        if (gameHUD != null)
        {
            gameHUD.ShowTutorialText(tutorialText);

            if (!string.IsNullOrEmpty(skipPromptMessage))
                gameHUD.ShowSkipPrompt(skipPromptMessage);
        }

        // Sonido de recolección en la posición del objeto. Usa un AudioSource
        // temporal para que no se corte al desactivar este GameObject.
        if (collectSound != null)
        {
            collectSound.PlayAtPoint(transform.position);
        }

        // Empieza a "leer": el skip recién se acepta después de minReadTime,
        // usando Time.time en vez de una corutina, porque el GameObject se
        // desactiva más abajo (SetActive(false) frena cualquier corutina en
        // curso, pero la suscripción al evento sigue viva igual).
        isReading = true;
        readEndTime = Time.time + minReadTime;

        // OnSkipPressed y no OnInteractPressed: con el input deshabilitado,
        // OnInteractPressed deja de disparar y el jugador quedaría trabado.
        if (inputManager != null)
            inputManager.OnSkipPressed += HandleSkipPressed;

        // Si el estado sale de Cinematic hacia algo que no sea Pause (ej:
        // GameOver porque el jugador cayó a un DeathZone durante la lectura),
        // cerrar la lectura: el guard de HandleSkipPressed rechazaría el skip
        // para siempre y el texto quedaría pegado sobre esa pantalla.
        GameManager.OnGameStateChanged += HandleGameStateChangedWhileReading;

        SetEnabled(false);
        gameObject.SetActive(false);
    }

    // ─── Skip ─────────────────────────────────────────────────────

    private void HandleSkipPressed()
    {
        if (!isReading)
            return;

        if (Time.time < readEndTime)
            return;

        // Skip dispara siempre (no respeta IsInputEnabled), incluso con el
        // juego pausado. Ignorarlo fuera de Cinematic para que presionar E en
        // el menú de pausa no cierre la lectura ni pise el estado Pause.
        if (GameManager.Instance != null
            && GameManager.Instance.CurrentGameState != GameManager.GameState.Cinematic)
            return;

        EndReading();
    }

    /// <summary>
    /// Cierra la lectura si el juego sale de Cinematic hacia un estado
    /// terminal (GameOver, Menu). Pause es transitorio: PauseManager restaura
    /// Cinematic al reanudar, así que la lectura sigue viva.
    /// </summary>
    private void HandleGameStateChangedWhileReading(GameManager.GameState previousState, GameManager.GameState newState)
    {
        if (!isReading)
            return;

        if (newState == GameManager.GameState.Cinematic
         || newState == GameManager.GameState.Pause)
            return;

        EndReading();
    }

    /// <summary>
    /// Oculta el texto y el prompt, restaura el input y el ducking de música,
    /// vuelve a Gameplay y desuscribe los handlers.
    /// </summary>
    private void EndReading()
    {
        isReading = false;

        GameManager.OnGameStateChanged -= HandleGameStateChangedWhileReading;

        if (inputManager != null)
        {
            inputManager.OnSkipPressed -= HandleSkipPressed;
            inputManager.EnableInput();
        }

        if (gameHUD != null)
        {
            gameHUD.HideTutorialText();
            gameHUD.HideSkipPrompt();
        }

        AudioManager.Instance?.SetCinematicDuckingSuppressed(false);

        // Restaurar Gameplay sólo si seguimos en Cinematic: si esto corre
        // desde OnDestroy durante una salida al menú, no pisar ese estado.
        if (GameManager.Instance != null
            && GameManager.Instance.CurrentGameState == GameManager.GameState.Cinematic)
        {
            GameManager.Instance.SetGameState(GameManager.GameState.Gameplay);
        }
    }
}
