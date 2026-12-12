using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class PuzzleCabezas : PuzzleBase, IBallConsumer
{
    [Header("Cabezas a destruir")]
    [SerializeField] private List<PuzzleHeadArmable> heads = new List<PuzzleHeadArmable>();

    [Header("Bolas lanzables")]
    [SerializeField] private List<PuzzleBall> balls = new List<PuzzleBall>();

    [Tooltip("Posiciones de respawn para cada bola. Deben matchear por índice.")]
    [SerializeField] private List<Transform> ballRespawnPoints = new List<Transform>();

    [Header("Opciones")]
    [SerializeField] private bool autoInitOnStart = false;
    [SerializeField, Min(0.1f)] private float ballLifeTimeSeconds = 5f;
    [SerializeField, Min(0f)] private float resetDelaySeconds = 1f;

    [Tooltip("Segundos de espera tras resolver el puzzle antes de hundir los fragmentos. " +
             "Debe ser suficiente para que la física procese el Explode de la última cabeza.")]
    [SerializeField, Min(0f)] private float sinkStartDelay = 0.1f;

    private int _remainingHeads;
    private int _remainingBalls;
    private bool _wasSolved;
    private Coroutine _resetRoutine;

    private void Start()
    {
        if (autoInitOnStart && !IsSolved)
        {
            Init();
        }
    }

    public override void Init()
    {
        // Si ya fue resuelto, no volvemos a iniciar
        if (_wasSolved || IsSolved) return;

        CancelPendingReset();
        _wasSolved = false;

        BindChildren();
        ResetHeads();
        ResetBalls();
    }

    public override void ResetPuzzle()
    {
        // Si ya fue resuelto, no se resetea nunca más
        if (_wasSolved || IsSolved) return;

        CancelPendingReset();
        _wasSolved = false;

        ResetHeads();
        ResetBalls();
    }

    private void BindChildren()
    {
        foreach (PuzzleHeadArmable head in heads)
        {
            if (head == null) continue;
            head.BindPuzzle(this);
        }

        foreach (PuzzleBall ball in balls)
        {
            if (ball == null) continue;
            ball.BindPuzzle(this);
        }
    }

    private void ResetHeads()
    {
        _remainingHeads = 0;

        foreach (PuzzleHeadArmable head in heads)
        {
            if (head == null) continue;

            head.ResetHead();
            _remainingHeads++;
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

    /// <summary>
    /// Llamado por una cabeza cuando es destruida.
    /// </summary>
    public void NotifyHeadDestroyed(PuzzleHeadArmable head)
    {
        if (head == null) return;
        if (_wasSolved) return;

        _remainingHeads = Mathf.Max(0, _remainingHeads - 1);

        // Regla: SI NO QUEDAN CABEZAS, SE RESUELVE SIEMPRE,
        // da igual cuántas bolas queden (incluso 0).
        if (_remainingHeads <= 0)
        {
            _wasSolved = true;
            CancelPendingReset();

            Solve();
            DisableAllBalls();
        }
    }

    /// <summary>
    /// Llamado por una bola cuando se consume (impacto o tiempo).
    /// </summary>
    public void NotifyBallConsumed(PuzzleBall ball)
    {
        if (ball == null) return;
        if (_wasSolved) return;

        _remainingBalls = Mathf.Max(0, _remainingBalls - 1);

        // Condición de fallo: no hay bolas Y aún quedan cabezas
        if (_remainingBalls <= 0 && _remainingHeads > 0)
        {
            Error();
        }
    }

    protected override void OnSolved()
    {
        base.OnSolved();

        _wasSolved = true;
        CancelPendingReset();

        // Hundir fragmentos con un WaitForFixedUpdate para que la física procese
        // las fuerzas del último Explode() antes de forzar kinematic en las piezas.
        // La coroutine vive en PuzzleCabezas porque los Monolito-low quedan inactivos
        // tras el hit y no pueden hostear coroutines.
        StartCoroutine(SinkAllFragmentsRoutine());
    }

    private IEnumerator SinkAllFragmentsRoutine()
    {
        // Esperar varios FixedUpdates para garantizar que la física procesó
        // las fuerzas del Explode de la última cabeza antes de hundir los fragmentos
        yield return new WaitForSeconds(sinkStartDelay);

        foreach (PuzzleHeadArmable head in heads)
        {
            if (head == null) continue;
            head.SinkFragments();
        }
    }

    protected override void OnErrored()
    {
        base.OnErrored();

        if (_wasSolved) return;

        CancelPendingReset();
        _resetRoutine = StartCoroutine(DelayedResetRoutine());
    }

    private IEnumerator DelayedResetRoutine()
    {
        float delay = Mathf.Max(0f, resetDelaySeconds);

        if (delay > 0f)
            yield return new WaitForSeconds(delay);

        if (!_wasSolved)
        {
            ResetPuzzle();
        }

        _resetRoutine = null;
    }

    private void CancelPendingReset()
    {
        if (_resetRoutine != null)
        {
            StopCoroutine(_resetRoutine);
            _resetRoutine = null;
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
}