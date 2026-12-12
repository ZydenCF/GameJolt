using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Handler de resolución que activa MovingPlatforms secuencialmente.
/// Se usa como componente IPuzzleSolve en un puzzle que,
/// al resolverse, "construye" un camino de plataformas móviles.
/// 
/// Si no se asignan plataformas en el inspector, busca en hijos automáticamente.
/// </summary>
[DisallowMultipleComponent]
public class ConstructionSolve : MonoBehaviour, IPuzzleSolve
{
    [SerializeField] private List<MovingPlatform> movingPlatforms = new();
    [SerializeField, Min(0f)] private float delayBetweenPlatforms = 0.5f;

    private void Awake()
    {
        // Auto-buscar si no se asignaron en inspector
        if (movingPlatforms == null || movingPlatforms.Count == 0)
            movingPlatforms = new List<MovingPlatform>(GetComponentsInChildren<MovingPlatform>());

        // Desactivar todas las plataformas al inicio
        for (int i = 0; i < movingPlatforms.Count; i++)
        {
            MovingPlatform platform = movingPlatforms[i];
            if (platform != null)
                platform.CanMove = false;
        }
    }

    public void Execute()
    {
        StopAllCoroutines();
        StartCoroutine(EnablePlatformsSequentiallyRoutine());
    }

    private IEnumerator EnablePlatformsSequentiallyRoutine()
    {
        if (movingPlatforms == null || movingPlatforms.Count == 0)
            yield break;

        for (int i = 0; i < movingPlatforms.Count; i++)
        {
            MovingPlatform platform = movingPlatforms[i];
            if (platform != null)
                platform.CanMove = true;

            // Delay entre cada plataforma (excepto después de la última)
            if (delayBetweenPlatforms > 0f && i < movingPlatforms.Count - 1)
                yield return new WaitForSeconds(delayBetweenPlatforms);
        }
    }
}
