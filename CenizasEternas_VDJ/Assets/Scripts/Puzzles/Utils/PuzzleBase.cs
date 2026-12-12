using UnityEngine;

/// <summary>
/// Clase base abstracta para todos los puzzles del juego.
/// Coordina el ciclo de vida: Init → (jugador interactúa) → Solve/Error → ResetPuzzle.
/// 
/// Requiere un componente IPuzzleSolve en el mismo GameObject para la acción de resolución.
/// IPuzzleError es opcional — si no existe, Error() solo ejecuta OnErrored().
/// 
/// SETUP:
/// 1. Crear una clase derivada (ej: SequenceMemoryPuzzle).
/// 2. Agregar un componente que implemente IPuzzleSolve (ej: ConstructionSolve).
/// 3. (Opcional) Agregar un componente que implemente IPuzzleError.
/// </summary>
[DisallowMultipleComponent]
public abstract class PuzzleBase : MonoBehaviour
{
    // ─── Estado ───────────────────────────────────────────────────

    [SerializeField] private bool isSolved = false;

    [Header("Audio (Opcional)")]
    [Tooltip("Sonido global al resolver cualquier puzzle. Se reproduce en la posición del puzzle.")]
    [SerializeField] private AudioEventSO solveSound;
    [Tooltip("Sonido global al fallar cualquier puzzle. Se reproduce en la posición del puzzle.")]
    [SerializeField] private AudioEventSO errorSound;

    private IPuzzleSolve solveHandler;
    private IPuzzleError errorHandler;

    public bool IsSolved => isSolved;
    protected IPuzzleSolve SolveHandler => solveHandler;
    protected IPuzzleError ErrorHandler => errorHandler;

    // ─── Inicialización ───────────────────────────────────────────

    protected virtual void Awake()
    {
        CacheHandlers();
    }

    private void CacheHandlers()
    {
        if (!TryGetComponent(out solveHandler))
            Debug.LogError($"[{name}] No se encontró un componente que implemente IPuzzleSolve.", this);

        // IPuzzleError es opcional — no todos los puzzles necesitan un handler de error dedicado
        TryGetComponent(out errorHandler);
    }

    // ─── Ciclo de vida del puzzle ─────────────────────────────────

    /// <summary>
    /// Inicializa el puzzle al comenzar (genera secuencia, muestra showcase, etc.).
    /// </summary>
    public abstract void Init();

    /// <summary>
    /// Reinicia el puzzle tras un fallo (resetea progreso pero mantiene el puzzle activo).
    /// Nombre explícito para evitar colisión con MonoBehaviour.Reset().
    /// </summary>
    public abstract void ResetPuzzle();

    /// <summary>
    /// Marca el puzzle como resuelto y ejecuta el handler de resolución.
    /// El estado isSolved se marca SIEMPRE, independiente de si existe un handler.
    /// </summary>
    public virtual void Solve()
    {
        isSolved = true;

        solveSound?.PlayAtPoint(transform.position);

        if (solveHandler != null)
            solveHandler.Execute();
        else
            Debug.LogWarning($"[{name}] Solve() llamado pero no hay IPuzzleSolve asignado.", this);

        OnSolved();
    }

    /// <summary>
    /// Ejecuta la lógica de error/fallo del puzzle.
    /// Si no hay IPuzzleError, solo ejecuta el hook OnErrored().
    /// </summary>
    public virtual void Error()
    {
        errorSound?.PlayAtPoint(transform.position);

        // IPuzzleError es opcional — ejecutar si existe
        errorHandler?.Execute();

        OnErrored();
    }

    // ─── Hooks para clases derivadas ──────────────────────────────

    /// <summary>Hook post-resolución (animaciones, SFX adicionales, UI, etc.).</summary>
    protected virtual void OnSolved() { }

    /// <summary>Hook post-error (animaciones de fallo, reseteo visual, etc.).</summary>
    protected virtual void OnErrored() { }

    // ─── Utilidades protegidas ────────────────────────────────────

    /// <summary>
    /// Permite a las clases derivadas resetear el estado de resolución
    /// (ej: puzzles que se pueden repetir).
    /// </summary>
    protected void SetSolved(bool value) => isSolved = value;
}
