using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Manager del puzzle de antorchas con telekinesis.
/// El jugador agarra el TorchProjectile con telekinesis, lo lanza como misil guiado,
/// y debe encender todas las antorchas con el mismo proyectil sin impactar geometría.
///
/// Hereda de PuzzleBase:
/// - Init()        → registra antorchas, inicializa estado.
/// - ResetPuzzle() → apaga todas las antorchas.
/// - Solve()       → base.Solve() ejecuta IPuzzleSolve + OnSolved() devuelve control al jugador.
/// - Error()       → base.Error() ejecuta IPuzzleError + OnErrored() apaga antorchas.
///
/// SETUP:
/// - Colocar en un GameObject vacío de la escena junto a un componente IPuzzleSolve
///   (ej: CrumblingPlatformRearmSolve para rearmar las plataformas del puzzle).
/// - Asignar todas las PuzzleTorch en la lista torches.
/// - Las antorchas referencian a este puzzle en su campo parentPuzzle.
/// - Asignar el TorchProjectile en projectile (se respawnea tras cada fallo).
/// - Con initOnStart activado el puzzle queda activo desde Start; desactivarlo
///   si se inicia con un PuzzleActivatorInteractable.
/// </summary>
public class TorchFirePuzzle : PuzzleBase
{
    [Header("Antorchas")]
    [Tooltip("Lista de todas las antorchas que deben encenderse para resolver el puzzle.")]
    [SerializeField] private PuzzleTorch[] torches;

    [Header("Proyectil")]
    [Tooltip("Proyectil de fuego del puzzle. Se respawnea en su pose inicial tras cada fallo.")]
    [SerializeField] private TorchProjectile projectile;

    [Tooltip("Segundos de espera antes de respawnear el proyectil tras un fallo.")]
    [SerializeField] private float projectileRespawnDelay = 1f;

    [Header("Activación")]
    [Tooltip("Si es true, el puzzle se inicializa solo en Start. Desactivar si se inicia con un PuzzleActivatorInteractable.")]
    [SerializeField] private bool initOnStart = true;

    /// <summary>
    /// Se dispara cuando el puzzle es resuelto.
    /// TorchProjectile se suscribe para saber cuándo entrar en estado Dead.
    /// </summary>
    public event Action OnPuzzleSolvedEvent;

    // ─── Estado del puzzle ────────────────────────────────────────

    private int litCount;
    private bool isActive;

    public bool IsActive => isActive;

    // ─── Ciclo de vida (PuzzleBase) ───────────────────────────────

    private void Start()
    {
        if (initOnStart)
            Init();
    }

    /// <summary>
    /// Inicializa el puzzle. Se llama solo desde Start (initOnStart) o desde
    /// un trigger de área/interactable cuando el jugador entra en la zona.
    /// </summary>
    public override void Init()
    {
        if (IsSolved)
            return;

        litCount = 0;
        isActive = true;

        // Asegurar que todas las antorchas estén apagadas al iniciar
        ExtinguishAll();

        Debug.Log($"[TorchFirePuzzle] Puzzle iniciado. Antorchas a encender: {torches.Length}");
    }

    /// <summary>
    /// Resetea el puzzle tras un fallo: apaga todas las antorchas sin desactivar el puzzle.
    /// El respawn del proyectil lo maneja OnErrored con su propio delay.
    /// </summary>
    public override void ResetPuzzle()
    {
        litCount = 0;
        ExtinguishAll();

        Debug.Log("[TorchFirePuzzle] Puzzle reseteado. Todas las antorchas apagadas.");
    }

    // ─── Notificaciones desde antorchas y proyectil ───────────────

    /// <summary>
    /// Llamado por PuzzleTorch cuando el proyectil la impacta.
    /// Enciende esa antorcha y verifica si el puzzle está resuelto.
    /// </summary>
    public void OnTorchHit(PuzzleTorch torch)
    {
        if (!isActive || IsSolved)
            return;

        torch.Light();
        litCount++;

        Debug.Log($"[TorchFirePuzzle] Antorcha encendida. Progreso: {litCount}/{torches.Length}");

        if (litCount >= torches.Length)
        {
            // Todas encendidas — resolver puzzle
            isActive = false;
            Solve();
        }
    }

    /// <summary>
    /// Llamado por TorchProjectile cuando impacta geometría (fallo).
    /// Ejecuta la lógica de error de PuzzleBase y resetea el estado visual.
    /// </summary>
    public void OnProjectileFailed()
    {
        if (IsSolved)
            return;

        // Puzzle sin inicializar: no hay intento que fallar, pero igual se
        // respawnea el proyectil para no dejarlo desactivado sin retorno.
        if (!isActive)
        {
            if (projectile != null)
                StartCoroutine(RespawnProjectileAfterDelay());
            return;
        }

        Debug.Log("[TorchFirePuzzle] Intento fallido (impacto o magia agotada). Reseteando puzzle.");
        Error();
    }

    /// <summary>
    /// Llamado por TorchProjectile al ser soltado sin lanzar (ej: la magia se
    /// agotó durante el hold). El proyectil cae con física donde esté y, tras
    /// el delay, vuelve a su pose inicial para que el puzzle nunca se quede
    /// sin proyectil alcanzable (podría caer a un barranco o zona inaccesible).
    /// No cuenta como intento fallido: no hay Error() ni reset de antorchas
    /// (durante el hold no puede haber antorchas encendidas).
    /// </summary>
    public void OnProjectileDropped()
    {
        if (IsSolved || projectile == null)
            return;

        StartCoroutine(RespawnProjectileAfterDelay());
    }

    // ─── Hooks de PuzzleBase ──────────────────────────────────────

    /// <summary>
    /// Hook post-resolución. Aquí el TorchProjectile ya notificó al puzzle,
    /// y el proyectil mismo se encarga de devolver la cámara y movilidad al jugador.
    /// Este hook puede usarse para efectos adicionales (SFX, VFX de celebración, etc.).
    /// </summary>
    protected override void OnSolved()
    {
        Debug.Log("[TorchFirePuzzle] ¡Puzzle resuelto! Todas las antorchas encendidas.");

        // Notificar al proyectil para que entre en Dead y devuelva la cámara/movilidad
        OnPuzzleSolvedEvent?.Invoke();

        // Aquí puedes agregar SFX de victoria, partículas, etc.
    }

    /// <summary>
    /// Hook post-error. Apaga todas las antorchas, resetea el progreso
    /// y respawnea el proyectil para permitir un nuevo intento.
    /// </summary>
    protected override void OnErrored()
    {
        ResetPuzzle();

        if (projectile != null)
            StartCoroutine(RespawnProjectileAfterDelay());
        else
            Debug.LogWarning($"[{name}] No hay projectile asignado — el puzzle no puede reintentarse.", this);
    }

    private IEnumerator RespawnProjectileAfterDelay()
    {
        yield return new WaitForSeconds(projectileRespawnDelay);

        if (!IsSolved)
            projectile.ResetToSpawn();
    }

    // ─── Utilidades ───────────────────────────────────────────────

    private void ExtinguishAll()
    {
        if (torches == null)
            return;

        for (int i = 0; i < torches.Length; i++)
        {
            if (torches[i] != null)
                torches[i].Extinguish();
        }
    }

    // ─── Debug ────────────────────────────────────────────────────

    private void OnDrawGizmosSelected()
    {
        if (torches == null)
            return;

        Gizmos.color = Color.yellow;
        for (int i = 0; i < torches.Length; i++)
        {
            if (torches[i] != null)
                Gizmos.DrawLine(transform.position, torches[i].transform.position);
        }
    }
}