using UnityEngine;
using UnityEngine.VFX;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Spawnea burbujas de lava (VFX) de forma aleatoria reutilizando un pool fijo.
/// Nunca hay más de <see cref="poolSize"/> burbujas activas a la vez: si todas
/// están ocupadas, el ciclo de spawn se salta hasta que alguna se libere.
/// </summary>
public class RandomBubble : MonoBehaviour
{
    [Header("VFX")]
    [Tooltip("GameObject con el componente VisualEffect (la burbuja de lava).")]
    public GameObject prefabToSpawn;

    [Header("Pool")]
    [Tooltip("Cantidad máxima de burbujas activas en simultáneo.")]
    [Min(1)] public int poolSize = 4;

    [Header("Área de spawn")]
    public float areaWidth = 5f;
    public float areaDepth = 5f;

    [Header("Tiempos")]
    [Min(0f)] public float minDelay = 5f;
    [Min(0f)] public float maxDelay = 12f;

    [Tooltip("Tope de seguridad (segundos). Duración real del 'Lava Bubble.vfx' ≈ 3s " +
             "(1s de spawn + 2s del lifetime más largo); se deja un pequeño margen para que " +
             "nunca corte la última partícula. La liberación real la marca aliveParticleCount.")]
    [Min(0.1f)] public float maxLifetime = 3.5f;

    // Margen inicial para que el VFX alcance a emitir partículas antes de
    // chequear si terminó (evita liberarlo en el primer frame).
    private const float StartupGrace = 0.2f;

    private readonly List<PooledBubble> pool = new List<PooledBubble>();

    private class PooledBubble
    {
        public GameObject go;
        public Transform tr;
        public VisualEffect vfx;
        public bool inUse;
    }

    private void Awake()
    {
        if (prefabToSpawn == null)
        {
            Debug.LogError($"{nameof(RandomBubble)}: 'prefabToSpawn' no asignado.", this);
            enabled = false;
            return;
        }

        // Pre-instanciar todo el pool una sola vez (cero Instantiate/GC en runtime).
        for (int i = 0; i < poolSize; i++)
        {
            GameObject go = Instantiate(prefabToSpawn, transform.position, Quaternion.identity);
            go.name = $"{prefabToSpawn.name} (Pool {i})";
            go.SetActive(false);

            pool.Add(new PooledBubble
            {
                go = go,
                tr = go.transform,
                vfx = go.GetComponent<VisualEffect>(),
                inUse = false
            });
        }
    }

    private void Start()
    {
        StartCoroutine(SpawnRoutine());
    }

    private IEnumerator SpawnRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(minDelay, maxDelay));
            TrySpawnBubble();
        }
    }

    private void TrySpawnBubble()
    {
        PooledBubble bubble = GetAvailableBubble();
        if (bubble == null)
            return; // Pool lleno: no se spawnea hasta que se libere una burbuja.

        float randomX = Random.Range(-areaWidth * 0.5f, areaWidth * 0.5f);
        float randomY = Random.Range(0.3f, 0.4f);
        float randomZ = Random.Range(-areaDepth * 0.5f, areaDepth * 0.5f);

        bubble.tr.position = transform.position + new Vector3(randomX, randomY, randomZ);
        bubble.inUse = true;
        bubble.go.SetActive(true);

        // Reinicia la simulación y reenvía el evento inicial (OnPlay).
        if (bubble.vfx != null)
            bubble.vfx.Reinit();

        StartCoroutine(ReleaseWhenDone(bubble));
    }

    private PooledBubble GetAvailableBubble()
    {
        for (int i = 0; i < pool.Count; i++)
        {
            if (!pool[i].inUse)
                return pool[i];
        }
        return null;
    }

    private IEnumerator ReleaseWhenDone(PooledBubble bubble)
    {
        float elapsed = 0f;

        // Espera a que las partículas se extingan, con tope de seguridad.
        while (elapsed < maxLifetime)
        {
            elapsed += Time.deltaTime;

            if (bubble.vfx == null)
            {
                // Sin VFX no hay forma de medir: usa el tope como duración fija.
                yield return new WaitForSeconds(Mathf.Max(0f, maxLifetime - elapsed));
                break;
            }

            if (elapsed >= StartupGrace && bubble.vfx.aliveParticleCount == 0)
                break;

            yield return null;
        }

        ReleaseBubble(bubble);
    }

    private void ReleaseBubble(PooledBubble bubble)
    {
        if (bubble.vfx != null)
            bubble.vfx.Stop();

        bubble.go.SetActive(false);
        bubble.inUse = false;
    }

    private void OnDestroy()
    {
        // Las instancias del pool están en la raíz (sin padre): límpialas.
        for (int i = 0; i < pool.Count; i++)
        {
            if (pool[i].go != null)
                Destroy(pool[i].go);
        }
        pool.Clear();
    }
}
