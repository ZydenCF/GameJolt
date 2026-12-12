using System.Collections;
using UnityEngine;

/// <summary>
/// Acción de resolución que rearma las plataformas desmoronables asociadas a un puzzle.
/// Al ejecutarse (PuzzleBase.Solve → IPuzzleSolve.Execute), llama a Rearm() en cada
/// CrumblingPlatformTest asignada, disparando su animación de armado. Tras rearmarse,
/// las plataformas retoman su comportamiento normal de colapso al ser pisadas.
///
/// Solo reacciona a la resolución del puzzle — los fallos de intento
/// (PuzzleBase.Error / OnErrored) nunca pasan por aquí.
///
/// SETUP:
/// - Colocar en el mismo GameObject que el PuzzleBase (ej: TorchFirePuzzle).
/// - Asignar en platforms las plataformas con startDisarmed activado.
/// </summary>
public class CrumblingPlatformRearmSolve : MonoBehaviour, IPuzzleSolve
{
    [Header("Plataformas")]
    [Tooltip("Plataformas desarmadas (startDisarmed) que se rearman al resolver el puzzle.")]
    [SerializeField] private CrumblingPlatformTest[] platforms;

    [Header("Timing")]
    [Tooltip("Segundos de espera entre el rearm de cada plataforma. 0 = todas al mismo tiempo (comportamiento anterior).")]
    [SerializeField] private float delayBetweenPlatforms = 0.15f;

    // [Cambio] Antes rearmaba todas las plataformas en el mismo frame:
    // public void Execute()
    // {
    //     if (platforms == null || platforms.Length == 0)
    //     {
    //         Debug.LogWarning($"[{name}] CrumblingPlatformRearmSolve: no hay plataformas asignadas.", this);
    //         return;
    //     }
    //
    //     for (int i = 0; i < platforms.Length; i++)
    //     {
    //         if (platforms[i] != null)
    //             platforms[i].Rearm();
    //     }
    // }
    public void Execute()
    {
        if (platforms == null || platforms.Length == 0)
        {
            Debug.LogWarning($"[{name}] CrumblingPlatformRearmSolve: no hay plataformas asignadas.", this);
            return;
        }

        StartCoroutine(RearmSequence());
    }

    /// <summary>
    /// Rearma las plataformas una por una, esperando delayBetweenPlatforms
    /// segundos entre cada una en vez de dispararlas todas en el mismo frame.
    /// </summary>
    private IEnumerator RearmSequence()
    {
        for (int i = 0; i < platforms.Length; i++)
        {
            if (platforms[i] != null)
                platforms[i].Rearm();

            // No esperar después de la última: evita un delay "colgado" al final.
            bool isLast = i == platforms.Length - 1;
            if (!isLast && delayBetweenPlatforms > 0f)
                yield return new WaitForSeconds(delayBetweenPlatforms);
        }
    }
}