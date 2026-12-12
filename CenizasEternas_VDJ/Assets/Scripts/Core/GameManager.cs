using System;
using UnityEngine;

/// <summary>
/// Gestiona únicamente el estado global del juego.
/// No controla al jugador, cámara ni ningún sistema de gameplay directamente.
/// Se comunica con el resto de sistemas a través de eventos.
/// </summary>
public class GameManager : MonoBehaviour
{
    public enum GameState { Menu, Gameplay, Pause, GameOver, Cinematic }

    public static GameManager Instance { get; private set; }

    /// <summary>
    /// Se dispara cada vez que cambia el estado global del juego.
    /// Los parámetros son (estadoAnterior, estadoNuevo).
    /// </summary>
    public static event Action<GameState, GameState> OnGameStateChanged;

    [SerializeField] private GameState initialState = GameState.Menu;

    private GameState currentGameState;
    private GameState previousGameState;

    // ─── Referencia al jugador (registro dinámico) ──────────────────────
    private Transform playerTransform;

    public GameState CurrentGameState => currentGameState;
    public GameState PreviousGameState => previousGameState;

    /// <summary>
    /// Referencia al transform del jugador. Puede ser null en escenas sin jugador (menú, carga).
    /// El jugador se registra/desregistra automáticamente al entrar/salir de escena.
    /// </summary>
    public Transform PlayerTransform => playerTransform;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Ya existe un GameManager persistente (DontDestroyOnLoad) que viene de la
            // escena anterior. Este es el GameManager de la escena recién cargada: se
            // destruye para no duplicar el singleton, PERO antes propaga su initialState
            // al superviviente. Así cada escena impone su estado base (menú = Menu,
            // escenas de juego = Gameplay) aunque su propio GameManager se autodestruya.
            // Sin esto, al entrar a jugar desde el menú el estado se quedaba en Menu
            // (y la pausa no funcionaba, porque requiere estar en Gameplay/Cinematic).
            Instance.SetGameState(initialState);
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        currentGameState = initialState;
        previousGameState = initialState;
    }

    // ─── Registro del jugador ───────────────────────────────────────────

    /// <summary>
    /// Registra al jugador en el GameManager. Llamado por PlayerController al activarse.
    /// </summary>
    public void RegisterPlayer(Transform player)
    {
        playerTransform = player;
    }

    /// <summary>
    /// Desregistra al jugador del GameManager. Llamado por PlayerController al desactivarse.
    /// Solo limpia si el jugador que se desregistra es el actualmente registrado.
    /// </summary>
    public void UnregisterPlayer(Transform player)
    {
        if (playerTransform == player)
            playerTransform = null;
    }

    /// <summary>
    /// Cambia el estado global del juego.
    /// Ignora transiciones al mismo estado actual.
    /// </summary>
    public void SetGameState(GameState newState)
    {
        if (newState == currentGameState)
            return;

        previousGameState = currentGameState;
        currentGameState = newState;

        HandleStateEnter(newState);
        OnGameStateChanged?.Invoke(previousGameState, newState);
    }

    /// <summary>
    /// Lógica interna al entrar a cada estado.
    /// Aquí se manejan cosas como timeScale, cursor y audio.
    /// </summary>
    private void HandleStateEnter(GameState state)
    {
        switch (state)
        {
            case GameState.Gameplay:
                Time.timeScale = 1f;
                AudioListener.pause = false;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                break;

            case GameState.Pause:
                Time.timeScale = 0f;
                AudioListener.pause = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                break;

            case GameState.Menu:
                Time.timeScale = 1f;
                AudioListener.pause = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                break;

            case GameState.GameOver:
                Time.timeScale = 0f;
                AudioListener.pause = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                break;

            case GameState.Cinematic:
                Time.timeScale = 1f;
                AudioListener.pause = false;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                break;
        }
    }

    /// <summary>
    /// Maneja la pérdida de foco de la ventana.
    /// Si estamos en gameplay, pausa automáticamente.
    /// </summary>
    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus && currentGameState == GameState.Gameplay)
        {
            SetGameState(GameState.Pause);
        }
    }
}