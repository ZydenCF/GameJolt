using UnityEngine;

/// <summary>
/// Interactuable que activa/inicia un puzzle cuando el jugador interactúa con él.
/// Genérico: referencia PuzzleBase para funcionar con cualquier tipo de puzzle.
/// 
/// Opcionalmente rota hacia el jugador mientras espera ser activado (lookAtPlayer).
/// Una vez activado (initDone), deja de rotar y se deshabilita la interacción
/// hasta que el puzzle lo reactive (ej: tras un fallo).
/// </summary>
[DisallowMultipleComponent]
public class PuzzleActivatorInteractable : InteractableBase
{
    // ─── Configuración ────────────────────────────────────────────

    [Header("Puzzle")]
    [SerializeField] private PuzzleBase puzzle;

    [Header("Look At Player")]
    [SerializeField] private bool lookAtPlayer = true;
    [SerializeField, Min(0.1f)] private float lookAtSpeed = 2f;

    [Header("Audio (Opcional)")]
    [Tooltip("Sonido al interactuar con el botón de activación del puzzle.")]
    [SerializeField] private AudioEventSO activationSound;

    // ─── Estado interno ───────────────────────────────────────────

    private bool initDone;
    private Transform playerTransform;

    public bool InitDone
    {
        get => initDone;
        set => initDone = value;
    }

    // ─── Inicialización ───────────────────────────────────────────

    private void Start()
    {
        // Obtener referencia al jugador vía GameManager (persistente entre escenas)
        if (GameManager.Instance != null)
            playerTransform = GameManager.Instance.PlayerTransform;
    }

    // ─── Update ───────────────────────────────────────────────────

    private void Update()
    {
        // Rotar hacia el jugador solo si está habilitado y el puzzle no se ha iniciado aún
        if (!lookAtPlayer || initDone) return;
        if (playerTransform == null) return;

        Vector3 direction = playerTransform.position - transform.position;
        direction.y = 0f; // Solo rotación horizontal

        if (direction.sqrMagnitude < 0.001f) return;

        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * lookAtSpeed);
    }

    // ─── Interacción ──────────────────────────────────────────────

    public override bool CanInteract(PlayerInteractor interactor)
    {
        if (!base.CanInteract(interactor)) return false;

        // No interactuar si el puzzle ya fue resuelto
        if (puzzle != null && puzzle.IsSolved) return false;

        return true;
    }

    protected override void OnInteract(PlayerInteractor interactor)
    {
        if (puzzle == null)
            puzzle = GetComponentInParent<PuzzleBase>();

        if (puzzle == null)
        {
            Debug.LogError($"[{name}] No se encontró PuzzleBase para activar.", this);
            return;
        }

        if (puzzle.IsSolved) return;

        activationSound?.PlayAtPoint(transform.position);

        initDone = true;
        puzzle.Init();
    }
}
