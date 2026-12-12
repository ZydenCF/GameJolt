using System.Collections;
using UnityEngine;

/// <summary>
/// Handler de resolución que mueve un objeto desde su posición actual
/// hasta la posición de un Transform de destino, usando interpolación
/// con AnimationCurve configurable.
///
/// Se usa como componente IPuzzleSolve en un puzzle que, al resolverse,
/// desplaza un objeto del punto A al punto B (puertas, plataformas que
/// revelan caminos, estatuas que se mueven, etc.).
///
/// NOTA: Solo mueve posición (worldspace). No toca rotación ni escala.
/// </summary>
[DisallowMultipleComponent]
public class MoveObjectSolve : MonoBehaviour, IPuzzleSolve
{
    // ─── Referencias ──────────────────────────────────────────────

    [Header("Referencias")]
    [Tooltip("Objeto que se moverá al resolver el puzzle.")]
    [SerializeField] private Transform objectToMove;

    [Tooltip("Transform de destino. Se usará su posición en worldspace al momento de ejecutar.")]
    [SerializeField] private Transform destination;

    // ─── Configuración de movimiento ──────────────────────────────

    [Header("Movimiento")]
    [Tooltip("Duración total del movimiento en segundos.")]
    [SerializeField, Min(0.01f)] private float duration = 2f;

    [Tooltip("Curva de interpolación del movimiento (X: tiempo normalizado, Y: progreso).")]
    [SerializeField] private AnimationCurve movementCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    // ─── Estado interno ───────────────────────────────────────────

    private Coroutine movementRoutine;

    // ─── IPuzzleSolve ─────────────────────────────────────────────

    public void Execute()
    {
        // Validación de referencias antes de ejecutar
        if (objectToMove == null)
        {
            Debug.LogError($"[{name}] MoveObjectSolve: 'objectToMove' no asignado.", this);
            return;
        }

        if (destination == null)
        {
            Debug.LogError($"[{name}] MoveObjectSolve: 'destination' no asignado.", this);
            return;
        }

        // Si ya había un movimiento en curso, lo detenemos para evitar duplicados
        if (movementRoutine != null)
            StopCoroutine(movementRoutine);

        movementRoutine = StartCoroutine(MoveRoutine());
    }

    // ─── Movimiento ───────────────────────────────────────────────

    private IEnumerator MoveRoutine()
    {
        // Cacheamos la posición inicial AQUÍ (no en Awake) porque el objeto
        // podría haberse movido antes de que el puzzle se resuelva
        Vector3 startPosition = objectToMove.position;
        Vector3 endPosition = destination.position;

        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            // t normalizado entre 0 y 1
            float t = Mathf.Clamp01(elapsed / duration);

            // Evaluación de la curva para obtener el progreso interpolado
            float curveValue = movementCurve.Evaluate(t);

            objectToMove.position = Vector3.LerpUnclamped(startPosition, endPosition, curveValue);

            yield return null;
        }

        // Snap final al destino para evitar drift por floating point
        objectToMove.position = endPosition;
        movementRoutine = null;
    }

    // ─── Gizmos ───────────────────────────────────────────────────

    private void OnDrawGizmosSelected()
    {
        if (objectToMove == null || destination == null)
            return;

        // Línea del recorrido
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(objectToMove.position, destination.position);

        // Punto de inicio (objeto)
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(objectToMove.position, 0.3f);

        // Punto de destino
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(destination.position, 0.3f);
    }
}