using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Puzzle que se activa al recibir el impacto de un objeto lanzado con telekinesis.
/// Gestiona un pool de PuzzleBalls con respawn para evitar soft-locks.
///
/// Flujo:
/// 1. Init() → vincula y respawnea todas las bolas en sus puntos.
/// 2. El jugador agarra una bola con telekinesis y la lanza al trigger.
/// 3. Al detectar impacto → Solve() → inicia timer de duración.
/// 4. Si el timer expira → Error() → reset con delay.
/// 5. Si el jugador consume todas las bolas sin activar el puzzle → Error() → reset con delay.
///
/// Dos condiciones de fallo:
/// - Fallo por timer: se activó el puzzle pero expiró el tiempo.
/// - Fallo por recursos: no quedan bolas disponibles y el puzzle no fue activado.
///
/// SETUP:
/// 1. Colocar en un GameObject con un Collider marcado como Trigger.
/// 2. Agregar un componente IPuzzleSolve (ej: ConstructionSolve).
/// 3. (Opcional) Agregar un componente IPuzzleError para la acción de reversión.
/// 4. Asignar las bolas y sus puntos de respawn (deben coincidir por índice).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public class TelekinesisImpactPuzzle : PuzzleBase, IBallConsumer
{
    // ─── Configuración ──────────────────────────────────────────

    [Header("Timer")]
    [Tooltip("Tiempo en segundos antes de que se ejecute Error() tras activarse.")]
    [SerializeField, Min(0.1f)] private float timerDuration = 10f;

    [Header("Bolas lanzables")]
    [SerializeField] private List<PuzzleBall> balls = new List<PuzzleBall>();

    [Tooltip("Posiciones de respawn para cada bola. Deben coincidir por índice.")]
    [SerializeField] private List<Transform> ballRespawnPoints = new List<Transform>();

    [Header("Opciones")]
    [SerializeField] private bool autoInitOnStart = false;

    [Tooltip("Tiempo de vida de cada bola después de ser lanzada.")]
    [SerializeField, Min(0.1f)] private float ballLifeTimeSeconds = 5f;

    [Tooltip("Delay antes de resetear el puzzle tras un fallo.")]
    [SerializeField, Min(0f)] private float resetDelaySeconds = 1f;

    // ─── Estado interno ─────────────────────────────────────────

    private int _remainingBalls;
    private bool _isTimerRunning;
    private Coroutine _timerCoroutine;
    private Coroutine _resetCoroutine;

    // ─── Unity Lifecycle ────────────────────────────────────────

    private void Start()
    {
        if (autoInitOnStart && !IsSolved)
        {
            Init();
        }
    }

    // ─── PuzzleBase ─────────────────────────────────────────────

    public override void Init()
    {
        if (IsSolved) return;

        CancelPendingReset();
        StopTimer();

        BindBalls();
        ResetBalls();
    }

    public override void ResetPuzzle()
    {
        if (IsSolved) return;

        CancelPendingReset();
        StopTimer();
        SetSolved(false);

        ResetBalls();
    }

    // ─── IBallConsumer ──────────────────────────────────────────

    /// <summary>
    /// Llamado por una PuzzleBall cuando se consume (impacto o expiración).
    /// Si no quedan bolas y el puzzle no está activo → fallo por recursos.
    /// </summary>
    public void NotifyBallConsumed(PuzzleBall ball)
    {
        if (ball == null) return;
        if (IsSolved) return;

        _remainingBalls = Mathf.Max(0, _remainingBalls - 1);

        // Si el timer ya está corriendo, el puzzle fue activado — 
        // el fallo por timer se encarga de ese caso.
        if (_isTimerRunning) return;

        // Fallo por recursos: no quedan bolas y el puzzle no fue activado
        if (_remainingBalls <= 0)
        {
            Error();
        }
    }

    // ─── Detección de impacto ───────────────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        // Ignorar si el timer ya está corriendo (un solo uso por ciclo)
        if (_isTimerRunning) return;

        // Solo reaccionar a objetos con Rigidbody + IGrabbable
        if (!other.attachedRigidbody) return;
        if (other.GetComponent<IGrabbable>() == null) return;

        Activate();
    }

    // ─── Activación ─────────────────────────────────────────────

    private void Activate()
    {
        Solve();
        StartTimer();
    }

    // ─── Timer de duración ──────────────────────────────────────

    private void StartTimer()
    {
        StopTimer();
        _isTimerRunning = true;
        _timerCoroutine = StartCoroutine(TimerRoutine());
    }

    private void StopTimer()
    {
        if (_timerCoroutine != null)
        {
            StopCoroutine(_timerCoroutine);
            _timerCoroutine = null;
        }

        _isTimerRunning = false;
    }

    private IEnumerator TimerRoutine()
    {
        yield return new WaitForSeconds(timerDuration);

        _timerCoroutine = null;
        _isTimerRunning = false;

        Error();
    }

    // ─── Gestión de bolas ───────────────────────────────────────

    private void BindBalls()
    {
        foreach (PuzzleBall ball in balls)
        {
            if (ball == null) continue;
            ball.BindPuzzle(this);
        }
    }

    private void ResetBalls()
    {
        _remainingBalls = 0;

        int count = Mathf.Min(balls.Count, ballRespawnPoints.Count);

        for (int i = 0; i < count; i++)
        {
            PuzzleBall ball = balls[i];
            Transform respawn = ballRespawnPoints[i];

            if (ball == null || respawn == null) continue;

            ball.ConfigureLifetime(ballLifeTimeSeconds);
            ball.SpawnAt(respawn);
            _remainingBalls++;
        }

        // Bolas sin respawn point se mantienen desactivadas
        for (int i = count; i < balls.Count; i++)
        {
            if (balls[i] == null) continue;
            balls[i].DisableImmediate();
        }
    }

    private void DisableAllBalls()
    {
        foreach (PuzzleBall ball in balls)
        {
            if (ball == null) continue;
            ball.DisableImmediate();
        }
    }

    // ─── Hooks ──────────────────────────────────────────────────

    protected override void OnErrored()
    {
        base.OnErrored();

        if (IsSolved) return;

        CancelPendingReset();
        _resetCoroutine = StartCoroutine(DelayedResetRoutine());
    }

    private IEnumerator DelayedResetRoutine()
    {
        float delay = Mathf.Max(0f, resetDelaySeconds);

        if (delay > 0f)
            yield return new WaitForSeconds(delay);

        if (!IsSolved)
        {
            ResetPuzzle();
        }

        _resetCoroutine = null;
    }

    private void CancelPendingReset()
    {
        if (_resetCoroutine != null)
        {
            StopCoroutine(_resetCoroutine);
            _resetCoroutine = null;
        }
    }

    // ─── Gizmos ─────────────────────────────────────────────────

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Collider col = GetComponent<Collider>();
        if (col == null) return;

        // Naranja = timer activo, Verde = listo, Rojo = sin bolas
        if (_isTimerRunning)
            Gizmos.color = new Color(1f, 0.5f, 0f, 0.3f);
        else if (_remainingBalls <= 0 && Application.isPlaying)
            Gizmos.color = new Color(1f, 0f, 0f, 0.3f);
        else
            Gizmos.color = new Color(0f, 1f, 0f, 0.3f);

        Gizmos.matrix = transform.localToWorldMatrix;

        if (col is BoxCollider bc)
            Gizmos.DrawCube(bc.center, bc.size);
        else if (col is SphereCollider sc)
            Gizmos.DrawSphere(sc.center, sc.radius);
    }

    private void OnValidate()
    {
        // Asegurar que el collider sea trigger en editor
        Collider col = GetComponent<Collider>();
        if (col != null && !col.isTrigger)
            col.isTrigger = true;
    }
#endif
}