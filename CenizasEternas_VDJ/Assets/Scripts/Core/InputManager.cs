using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Wrapper sobre la clase generada GameControls.
/// Centraliza toda la interacción con el Input System y expone
/// eventos de C# puros para que ningún otro sistema dependa del Input System directamente.
/// </summary>
public class InputManager : MonoBehaviour
{
    public static InputManager Instance { get; private set; }

    private GameControls gameControls;

    // Previene que una instancia duplicada (que será destruida) ejecute OnEnable/OnDisable
    private bool isBeingDestroyed;

    // ─── Eventos de Player ───────────────────────────────────────

    /// <summary>Movimiento continuo (Vector2 normalizado).</summary>
    public event Action<Vector2> OnMoveInput;

    /// <summary>Delta del mouse/stick derecho para la cámara.</summary>
    public event Action<Vector2> OnLookInput;

    /// <summary>Se dispara al presionar el botón de salto.</summary>
    public event Action OnJumpPressed;

    /// <summary>Se dispara al soltar el botón de salto.</summary>
    public event Action OnJumpReleased;

    /// <summary>Se dispara al presionar el botón de ataque.</summary>
    public event Action OnAttackPressed;

    /// <summary>Se dispara al presionar el botón de dash.</summary>
    public event Action OnDashPressed;

    /// <summary>Se dispara al presionar el botón de interacción.</summary>
    public event Action OnInteractPressed;

    /// <summary>Se dispara al presionar el toggle de telekinesis.</summary>
    public event Action OnTelekinesisTogglePressed;

    // ─── Eventos de Game ─────────────────────────────────────────

    /// <summary>Se dispara al presionar pausa.</summary>
    public event Action OnPausePressed;

    /// <summary>Se dispara al presionar skip (cinemáticas, tutoriales).</summary>
    public event Action OnSkipPressed;

    // ─── Estado de lectura continua ──────────────────────────────

    /// <summary>Input de movimiento actual, leído cada frame.</summary>
    public Vector2 MoveInput { get; private set; }

    /// <summary>Input de cámara actual, leído cada frame.</summary>
    public Vector2 LookInput { get; private set; }

    /// <summary>Indica si el botón de salto está siendo mantenido (para planeo).</summary>
    public bool IsJumpHeld { get; private set; }

    /// <summary>
    /// Indica si el botón de skip está siendo mantenido (para hold-to-skip de cinemáticas).
    /// Lee el estado de actuación crudo, así funciona aunque el input esté deshabilitado.
    /// </summary>
    public bool IsSkipHeld => gameControls != null && gameControls.Game.Skip.IsPressed();

    /// <summary>Indica si el input está habilitado para el gameplay.</summary>
    public bool IsInputEnabled { get; private set; } = true;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Marcar como duplicado para que OnEnable/OnDisable no interfieran con el singleton
            isBeingDestroyed = true;
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        gameControls = new GameControls();
    }

    private void OnEnable()
    {
        if (isBeingDestroyed)
            return;

        gameControls.Player.Enable();
        gameControls.Game.Enable();
        SubscribeToActions();

        // Resetear estado de input al cargar cualquier escena nueva.
        // Como InputManager es DontDestroyOnLoad, flags como IsInputEnabled
        // pueden quedar sucios si la escena anterior no los restauró.
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        if (isBeingDestroyed)
            return;

        UnsubscribeFromActions();
        gameControls.Disable();

        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void OnDestroy()
    {
        gameControls?.Dispose();
    }

    private void Update()
    {
        if (!IsInputEnabled)
        {
            MoveInput = Vector2.zero;
            LookInput = Vector2.zero;
            return;
        }

        // Lectura continua para valores que se necesitan cada frame
        MoveInput = gameControls.Player.Move.ReadValue<Vector2>();
        LookInput = gameControls.Player.Look.ReadValue<Vector2>();

        // Notificar a los suscriptores
        OnMoveInput?.Invoke(MoveInput);
        OnLookInput?.Invoke(LookInput);
    }

    // ─── Reset al cargar escena ─────────────────────────────────

    /// <summary>
    /// Resetea el estado de input al cargar una escena nueva.
    /// Garantiza que flags sucios de la escena anterior no persistan.
    /// </summary>
    private void HandleSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        EnableInput();

        // Asegurar que los action maps estén habilitados
        gameControls.Player.Enable();
        gameControls.Game.Enable();
    }

    // ─── Control de Input ────────────────────────────────────────

    /// <summary>
    /// Habilita el input de gameplay.
    /// </summary>
    public void EnableInput()
    {
        IsInputEnabled = true;
    }

    /// <summary>
    /// Deshabilita el input de gameplay.
    /// Útil para pausa, cinemáticas, menús.
    /// </summary>
    public void DisableInput()
    {
        IsInputEnabled = false;
        MoveInput = Vector2.zero;
        LookInput = Vector2.zero;
        IsJumpHeld = false;
    }

    /// <summary>
    /// Habilita o deshabilita un ActionMap completo por nombre.
    /// Útil para bloquear Pause, Game o Player en situaciones específicas
    /// (ej: ApallimayEnemy deshabilita "Game" durante su ataque).
    /// </summary>
    public void SetActionMapEnabled(string mapName, bool enabled)
    {
        InputActionMap map = gameControls.asset.FindActionMap(mapName, throwIfNotFound: false);
        if (map == null)
        {
            Debug.LogWarning($"[InputManager] ActionMap '{mapName}' no encontrado.");
            return;
        }

        if (enabled)
            map.Enable();
        else
            map.Disable();
    }

    // ─── Suscripción a acciones ──────────────────────────────────

    private void SubscribeToActions()
    {
        // Player
        gameControls.Player.Jump.performed += HandleJumpPerformed;
        gameControls.Player.Jump.canceled += HandleJumpCanceled;
        gameControls.Player.Attack.performed += HandleAttackPerformed;
        gameControls.Player.Dash.performed += HandleDashPerformed;
        gameControls.Player.Interact.performed += HandleInteractPerformed;
        gameControls.Player.ToggleTelekinesis.performed += HandleTelekinesisTogglePerformed;

        // Game
        gameControls.Game.Pause.performed += HandlePausePerformed;
        gameControls.Game.Skip.performed += HandleSkipPerformed;
    }

    private void UnsubscribeFromActions()
    {
        // Player
        gameControls.Player.Jump.performed -= HandleJumpPerformed;
        gameControls.Player.Jump.canceled -= HandleJumpCanceled;
        gameControls.Player.Attack.performed -= HandleAttackPerformed;
        gameControls.Player.Dash.performed -= HandleDashPerformed;
        gameControls.Player.Interact.performed -= HandleInteractPerformed;
        gameControls.Player.ToggleTelekinesis.performed -= HandleTelekinesisTogglePerformed;

        // Game
        gameControls.Game.Pause.performed -= HandlePausePerformed;
        gameControls.Game.Skip.performed -= HandleSkipPerformed;
    }

    // ─── Handlers internos ───────────────────────────────────────

    private void HandleJumpPerformed(InputAction.CallbackContext context)
    {
        if (!IsInputEnabled) return;

        IsJumpHeld = true;
        OnJumpPressed?.Invoke();
    }

    private void HandleJumpCanceled(InputAction.CallbackContext context)
    {
        IsJumpHeld = false;
        OnJumpReleased?.Invoke();
    }

    private void HandleAttackPerformed(InputAction.CallbackContext context)
    {
        if (!IsInputEnabled) return;

        OnAttackPressed?.Invoke();
    }

    private void HandleDashPerformed(InputAction.CallbackContext context)
    {
        if (!IsInputEnabled) return;

        OnDashPressed?.Invoke();
    }

    private void HandleInteractPerformed(InputAction.CallbackContext context)
    {
        if (!IsInputEnabled) return;

        OnInteractPressed?.Invoke();
    }

    private void HandleTelekinesisTogglePerformed(InputAction.CallbackContext context)
    {
        if (!IsInputEnabled) return;

        OnTelekinesisTogglePressed?.Invoke();
    }

    private void HandlePausePerformed(InputAction.CallbackContext context)
    {
        // Pause siempre funciona, incluso con input deshabilitado
        OnPausePressed?.Invoke();
    }

    private void HandleSkipPerformed(InputAction.CallbackContext context)
    {
        // Skip siempre funciona, incluso con input deshabilitado (cinemáticas, tutoriales)
        OnSkipPressed?.Invoke();
    }
}