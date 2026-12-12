using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Gestiona el sistema de vida por nivel: intentos, checkpoints y respawn.
/// Singleton por nivel (no usa DontDestroyOnLoad).
/// </summary>
public class LevelManager : MonoBehaviour
{
    public static LevelManager Instance { get; private set; }

    [Header("Configuración de Nivel")]
    [Tooltip("Número de intentos al iniciar el nivel.")]
    [SerializeField] private int maxAttempts = 3;

    [Tooltip("Nombre de la escena del lobby/selección de nivel.")]
    [SerializeField] private string lobbySceneName = "LevelSelect";

    [Header("Respawn")]
    [Tooltip("Duración de invulnerabilidad después de respawnear.")]
    [SerializeField] private float respawnInvulnerabilityDuration = 2f;

    [Header("Bonus por Puntaje")]
    [Tooltip("Cada cuántos puntos se otorga 1 intento extra (ej: 100 = cada 100 puntos, como las monedas de Mario). 0 o menos desactiva el bonus.")]
    [SerializeField] private int scoreThresholdForExtraAttempt = 100;

    [Header("Referencias")]
    [Tooltip("Transform del jugador.")]
    [SerializeField] private Transform player;

    [Tooltip("Referencia al PlayerHealth.")]
    [SerializeField] private PlayerHealth playerHealth;

    [Tooltip("Referencia al RespawnUI.")]
    [SerializeField] private RespawnUI respawnUI;

    /// <summary>Se dispara cuando cambian los intentos. Parámetros: (intentosActuales, intentosMáximos).</summary>
    public event Action<int, int> OnAttemptsChanged;

    /// <summary>Se dispara cuando se activa un nuevo checkpoint.</summary>
    public event Action<Vector3> OnCheckpointActivated;

    /// <summary>Se dispara cuando el jugador hace respawn.</summary>
    public event Action OnPlayerRespawned;

    private int currentAttempts;
    private Vector3 currentCheckpointPosition;

    // Pose de cámara del checkpoint activo (ej: mirando el plano de lava desde
    // la zona correcta). Puede ser null si ese checkpoint no tiene una asignada.
    private Transform currentCheckpointCameraFocusPose;
    private bool isRespawning;

    // Cuántos "bloques" de scoreThresholdForExtraAttempt ya otorgaron su
    // intento extra. Se compara contra currentScore/threshold en cada cambio
    // de puntaje, así soporta saltos de puntaje mayores a un solo threshold
    // (ej: si de golpe se suman 250 puntos, se otorgan 2 intentos de una vez).
    private int scoreMilestonesGranted;

    // Cache del CharacterController para teletransporte
    private CharacterController playerCharacterController;
    private PlayerMotor playerMotor;
    private PlayerAnimator playerAnimator;

    public int CurrentAttempts => currentAttempts;
    public int MaxAttempts => maxAttempts;
    public Vector3 CurrentCheckpointPosition => currentCheckpointPosition;
    public Transform CurrentCheckpointCameraFocusPose => currentCheckpointCameraFocusPose;
    public bool IsRespawning => isRespawning;

    private void Awake()
    {
        // Singleton por nivel (no persiste entre escenas)
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        currentAttempts = maxAttempts;

        if (player != null)
        {
            // Guardar posición inicial como primer checkpoint
            currentCheckpointPosition = player.position;

            playerCharacterController = player.GetComponent<CharacterController>();
            playerMotor = player.GetComponent<PlayerMotor>();
            playerAnimator = player.GetComponent<PlayerAnimator>();
        }
    }

    private void OnEnable()
    {
        if (playerHealth != null)
        {
            playerHealth.OnDied += HandlePlayerDeath;
        }

        // [Cambio] La suscripción a ScoreManager.OnScoreChanged se movió a
        // Start() -- ScoreManager.Instance podía todavía ser null acá si su
        // Awake() no había corrido antes que este OnEnable (orden de scripts
        // no garantizado entre distintos objetos en la misma pasada de
        // Awake/OnEnable). Start() sí garantiza que todos los Awake/OnEnable
        // de la escena ya terminaron. Código anterior:
        // if (ScoreManager.Instance != null)
        // {
        //     scoreMilestonesGranted = scoreThresholdForExtraAttempt > 0
        //         ? ScoreManager.Instance.CurrentScore / scoreThresholdForExtraAttempt
        //         : 0;
        //     ScoreManager.Instance.OnScoreChanged += HandleScoreChanged;
        // }
    }

    private void Start()
    {
        if (ScoreManager.Instance == null)
        {
            Debug.LogWarning("[LevelManager] ScoreManager.Instance sigue NULL en Start(). Verificá que exista un ScoreManager en la escena. El bonus de intentos por puntaje no va a funcionar.", this);
            return;
        }

        // Sembrar el baseline con el puntaje actual (puede venir de una
        // partida anterior vía PlayerPrefs): evita re-otorgar de golpe
        // los intentos que ya se ganaron antes de este reinicio de nivel.
        scoreMilestonesGranted = scoreThresholdForExtraAttempt > 0
            ? ScoreManager.Instance.CurrentScore / scoreThresholdForExtraAttempt
            : 0;

        ScoreManager.Instance.OnScoreChanged += HandleScoreChanged;
    }

    private void OnDisable()
    {
        if (playerHealth != null)
        {
            playerHealth.OnDied -= HandlePlayerDeath;
        }

        if (ScoreManager.Instance != null)
        {
            ScoreManager.Instance.OnScoreChanged -= HandleScoreChanged;
        }
    }

    // ─── Checkpoints ─────────────────────────────────────────────

    /// <summary>
    /// Activa un nuevo checkpoint. Llamado por los triggers de Checkpoint.
    /// </summary>
    /// <param name="position">Posición de respawn.</param>
    /// <param name="cameraFocusPose">
    /// Pose de cámara asociada a este checkpoint (ej: mirando el plano de lava
    /// desde la zona correcta), usada por DeathZone al caer al vacío. Opcional:
    /// si un checkpoint no la asigna, queda en null y DeathZone simplemente no
    /// aplica el focus.
    /// </param>
    // [Cambio] Antes SetCheckpoint solo recibía la posición:
    // public void SetCheckpoint(Vector3 position)
    // {
    //     currentCheckpointPosition = position;
    //     OnCheckpointActivated?.Invoke(position);
    // }
    public void SetCheckpoint(Vector3 position, Transform cameraFocusPose = null)
    {
        currentCheckpointPosition = position;
        currentCheckpointCameraFocusPose = cameraFocusPose;
        OnCheckpointActivated?.Invoke(position);
    }

    // ─── Bonus por Puntaje ─────────────────────────────────────────

    /// <summary>
    /// Al cambiar el puntaje, chequea si se cruzó uno o más múltiplos de
    /// scoreThresholdForExtraAttempt y otorga esa cantidad de intentos extra
    /// (estilo "100 monedas = 1 vida" de Mario).
    /// </summary>
    private void HandleScoreChanged(int currentScore)
    {
        if (scoreThresholdForExtraAttempt <= 0)
            return;

        int milestonesReached = currentScore / scoreThresholdForExtraAttempt;

        if (milestonesReached <= scoreMilestonesGranted)
            return;

        int attemptsToGrant = milestonesReached - scoreMilestonesGranted;
        scoreMilestonesGranted = milestonesReached;

        currentAttempts += attemptsToGrant;
        OnAttemptsChanged?.Invoke(currentAttempts, maxAttempts);
    }

    // ─── Caída al vacío ──────────────────────────────────────────

    /// <summary>
    /// Llamado por DeathZone cuando el jugador cae al vacío.
    /// Aplica daño y respawnea en última posición de tierra.
    /// </summary>
    public void HandleVoidFall()
    {
        if (isRespawning)
            return;

        // Aplicar 1 de daño sin knockback
        DamageInfo voidDamage = new DamageInfo(1);
        playerHealth.TakeDamage(voidDamage);

        // Si sigue vivo, respawnear en última posición de tierra SIN resetear vida
        if (playerHealth.IsAlive)
        {
            StartCoroutine(RespawnAfterVoidFallCoroutine());
        }
        // Si murió, HandlePlayerDeath se encarga
    }

    // ─── Respawn por hazard (pared, trampa, etc.) ────────────────

    /// <summary>
    /// Llamado por zonas de peligro (PushWallDeathZone, trampas, etc.).
    /// Aplica daño y respawnea en el último checkpoint SIN resetear vida.
    /// </summary>
    public void HandleHazardRespawn(int damage = 1)
    {
        if (isRespawning)
            return;

        DamageInfo hazardDamage = new DamageInfo(damage);
        playerHealth.TakeDamage(hazardDamage);

        // Si sigue vivo, respawnear en el checkpoint sin resetear vida
        if (playerHealth.IsAlive)
        {
            StartCoroutine(RespawnAfterHazardCoroutine());
        }
        // Si murió, HandlePlayerDeath se encarga
    }

    /// <summary>
    /// Respawn en checkpoint después de contacto con hazard.
    /// NO resetea la vida, solo teletransporta y da invulnerabilidad.
    /// </summary>
    private IEnumerator RespawnAfterHazardCoroutine()
    {
        isRespawning = true;

        // Fade in (oscurecer)
        yield return respawnUI.FadeIn();

        // Teletransportar jugador al último checkpoint
        TeleportPlayer(currentCheckpointPosition);

        // Detener cualquier velocidad residual
        if (playerMotor != null)
        {
            playerMotor.StopAllVelocity();
        }

        // Aplicar invulnerabilidad post-respawn (sin resetear vida)
        playerHealth.SetTemporaryInvulnerability(respawnInvulnerabilityDuration);

        // Fade out (aclarar)
        yield return respawnUI.FadeOut();

        isRespawning = false;
        OnPlayerRespawned?.Invoke();
    }

    // ─── Muerte del jugador ──────────────────────────────────────

    private void HandlePlayerDeath()
    {
        currentAttempts--;
        OnAttemptsChanged?.Invoke(currentAttempts, maxAttempts);

        if (currentAttempts <= 0)
        {
            // Game Over
            StartCoroutine(GameOverCoroutine());
        }
        else
        {
            // Respawn en checkpoint con fade y mostrar intentos
            StartCoroutine(RespawnAtCheckpointCoroutine());
        }
    }

    // ─── Corrutinas de Respawn ───────────────────────────────────

    /// <summary>
    /// Respawn después de caer al vacío.
    /// NO resetea la vida, solo teletransporta al checkpoint y da invulnerabilidad.
    /// </summary>
    private IEnumerator RespawnAfterVoidFallCoroutine()
    {
        isRespawning = true;

        // Fade in (oscurecer)
        yield return respawnUI.FadeIn();

        // Teletransportar jugador al último checkpoint
        TeleportPlayer(currentCheckpointPosition);

        // Detener cualquier velocidad residual
        if (playerMotor != null)
        {
            playerMotor.StopAllVelocity();
        }

        // Aplicar invulnerabilidad post-respawn (sin resetear vida)
        playerHealth.SetTemporaryInvulnerability(respawnInvulnerabilityDuration);

        // Fade out (aclarar)
        yield return respawnUI.FadeOut();

        isRespawning = false;
        OnPlayerRespawned?.Invoke();
    }

    /// <summary>
    /// Respawn en checkpoint después de perder todos los corazones.
    /// SÍ resetea la vida a 3 corazones.
    /// </summary>
    private IEnumerator RespawnAtCheckpointCoroutine()
    {
        isRespawning = true;

        // Fade in (oscurecer)
        yield return respawnUI.FadeIn();

        // Mostrar intentos restantes con animación
        yield return respawnUI.ShowAttemptsRemaining(currentAttempts);

        // Esperar un momento para que se vea
        yield return new WaitForSecondsRealtime(0.5f);

        // Teletransportar jugador al checkpoint
        TeleportPlayer(currentCheckpointPosition);

        // Detener cualquier velocidad residual
        if (playerMotor != null)
        {
            playerMotor.StopAllVelocity();
        }

        // Resetear vida del jugador (recupera los 3 corazones)
        playerHealth.ResetHealth();

        // Rellenar la barra de magia al m�ximo
        MagicSystem.Instance?.RefillFull();

        // Aplicar invulnerabilidad post-respawn
        playerHealth.SetTemporaryInvulnerability(respawnInvulnerabilityDuration);

        // Fade out (aclarar)
        yield return respawnUI.FadeOut();

        isRespawning = false;
        OnPlayerRespawned?.Invoke();
    }

    private IEnumerator GameOverCoroutine()
    {
        isRespawning = true;

        // Fade in (oscurecer)
        yield return respawnUI.FadeIn();

        // Mostrar intentos (0) con animación
        yield return respawnUI.ShowAttemptsRemaining(0);

        // Esperar un momento
        yield return new WaitForSecondsRealtime(1f);

        // Mostrar panel de Game Over
        respawnUI.ShowGameOverPanel();

        // El panel de Game Over maneja los botones de Reintentar/Menú
    }

    // ─── Teletransporte ──────────────────────────────────────────

    private void TeleportPlayer(Vector3 position)
    {
        if (playerCharacterController != null)
        {
            // Desactivar CharacterController para poder mover el transform
            playerCharacterController.enabled = false;
            player.position = position;
            playerCharacterController.enabled = true;
        }
        else
        {
            player.position = position;
        }

        // Resetear el Animator a Idle mientras la pantalla está en negro (todos
        // los respawns teletransportan tras el FadeIn). Si el jugador murió
        // cayendo, el Animator quedó pegado en FallingAnim y sin esto reaparecería
        // reproduciendo la caída. Ver PlayerAnimator.ForceIdleState.
        if (playerAnimator != null)
        {
            playerAnimator.ForceIdleState();
        }
    }

    // ─── Acciones de UI ──────────────────────────────────────────

    /// <summary>
    /// Reinicia el nivel completo. Llamado por el botón "Reintentar".
    /// Fuerza el GameState a Gameplay antes de recargar para que
    /// el nuevo PlayerController arranque sincronizado.
    /// </summary>
    public void RestartLevel()
    {
        Time.timeScale = 1f;
        GameManager.Instance.SetGameState(GameManager.GameState.Gameplay);
        UnityEngine.SceneManagement.SceneManager.LoadScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name
        );
    }

    /// <summary>
    /// Vuelve al lobby. Llamado por el botón "Menú".
    /// Cambia el GameState a Menu antes de cargar la escena
    /// para que el GameManager quede en estado correcto.
    /// </summary>
    public void ReturnToLobby()
    {
        Time.timeScale = 1f;
        GameManager.Instance.SetGameState(GameManager.GameState.Menu);
        UnityEngine.SceneManagement.SceneManager.LoadScene(lobbySceneName);
    }
}