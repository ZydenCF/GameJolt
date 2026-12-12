using System.Collections;
using UnityEngine;

/// <summary>
/// Orquestador del Evento 1.
///
/// Fases:
///   1. El jugador entra al trigger de inicio.
///   2. Se activa el EventFlybyObject (viaja de A a B y se apaga).
///   3. Se fuerza el colapso permanente de las CrumblingPlatforms asignadas.
///   4. Comienza la lluvia de estalactitas desde arriba del jugador.
///   5. El jugador sale al trigger de fin → se detiene la lluvia.
///
/// SETUP:
/// - Poner este script en un GameObject vacío.
/// - Asignar en Inspector: triggerStart (BoxCollider trigger), triggerEnd (BoxCollider trigger),
///   flybyObject, crumblePlatforms[], stalactitePrefab, areaCorners[4], playerTransform.
/// - El stalactitePrefab debe tener StalactiteHazard adjunto.
/// - areaCorners[] son 4 Transforms (GameObjects vacíos) que definen un cuadrilátero convexo
///   en el orden A→B→C→D recorriendo el perímetro. Su Y promedio define la altura de spawn.
/// - triggerStart y triggerEnd deben ser hijos o estar en GameObjects separados con tag "EventTrigger"
///   (o manejamos el tag desde aquí, ver OnTriggerEnter).
/// </summary>
public class LevelEvent1 : MonoBehaviour
{
    // ─── Trigger de inicio ───────────────────────────────────────

    [Header("Triggers de zona")]
    [Tooltip("BoxCollider trigger que inicia el evento al entrar el jugador.")]
    [SerializeField] private Collider triggerStart;

    [Tooltip("BoxCollider trigger que termina la lluvia al salir el jugador.")]
    [SerializeField] private Collider triggerEnd;

    // ─── Fase 1: Flyby ───────────────────────────────────────────

    [Header("Fase 1 – Flyby")]
    [Tooltip("Objeto que viaja de A a B al inicio del evento.")]
    [SerializeField] private EventFlybyObject flybyObject;

    // ─── Fase 2: Crumble permanente ──────────────────────────────

    [Header("Fase 2 – Plataformas")]
    [Tooltip("Plataformas que colapsan permanentemente al iniciar el evento.")]
    [SerializeField] private CrumblingPlatform[] crumblePlatforms;

    // ─── Fase 3: Estalactitas ────────────────────────────────────

    [Header("Fase 3 – Estalactitas")]
    [Tooltip("Prefab de la estalactita. Debe tener StalactiteHazard.")]
    [SerializeField] private GameObject stalactitePrefab;

    [Tooltip("Tamaño del pool de estalactitas. Define el máximo simultáneo en pantalla.")]
    [SerializeField] private int poolSize = 10;

    [Tooltip("Segundos entre cada spawn de estalactita.")]
    [SerializeField] private float spawnInterval = 0.8f;

    [Header("Área de spawn (4 esquinas en orden A→B→C→D)")]
    [Tooltip("4 Transforms que definen un cuadrilátero convexo en el mundo. La Y promedio marca la altura de spawn.")]
    [SerializeField] private Transform[] areaCorners = new Transform[4];

    [Tooltip("Altura adicional sobre la Y promedio del área desde la que caen las estalactitas.")]
    [SerializeField] private float spawnHeightOffset = 0f;

    [Header("Distribución (pesos por zona)")]
    [Tooltip("Peso del spawn directamente encima del jugador.")]
    [SerializeField, Range(0f, 1f)] private float weightOverhead = 0.3f;

    [Tooltip("Peso del spawn cerca del jugador (dentro del área).")]
    [SerializeField, Range(0f, 1f)] private float weightNearPlayer = 0.4f;

    [Tooltip("Peso del spawn en cualquier punto del área completa.")]
    [SerializeField, Range(0f, 1f)] private float weightFullArea = 0.3f;

    [Tooltip("Radio XZ de la zona 'directamente encima' del jugador.")]
    [SerializeField] private float overheadRadius = 1.5f;

    [Tooltip("Radio XZ de la zona 'cerca del jugador'.")]
    [SerializeField] private float nearPlayerRadius = 4f;

    [Header("Camera Shake")]
    [Tooltip("Referencia al CameraShake para sacudir la cámara al iniciar el evento.")]
    [SerializeField] private CameraShake cameraShake;

    [Tooltip("Duración del shake al iniciar el evento.")]
    [SerializeField] private float shakeDuration = 0.4f;

    [Tooltip("Magnitud del shake al iniciar el evento.")]
    [SerializeField] private float shakeMagnitude = 0.3f;

    // ─── Música ──────────────────────────────────────────────────

    [Header("Música del evento")]
    [Tooltip("Música que suena mientras dura el evento. Reemplaza con crossfade la música de fondo al iniciar.")]
    [SerializeField] private MusicTrackSO eventMusic;

    [Tooltip("Música al terminar el evento. Si se deja vacío, se restaura la música que sonaba antes de empezar.")]
    [SerializeField] private MusicTrackSO endMusic;

    [Header("Referencias")]
    [Tooltip("Transform del jugador.")]
    [SerializeField] private Transform playerTransform;

    // ─── Estado interno ──────────────────────────────────────────

    private enum EventState
    {
        Idle,
        Active,
        Finished
    }

    private EventState currentState = EventState.Idle;

    // Pool de estalactitas
    private GameObject[] stalactitePool;
    private int poolIndex;

    // Corrutina del spawner
    private Coroutine spawnCoroutine;

    // Música que sonaba antes del evento, para restaurarla al terminar
    private MusicTrackSO previousMusic;

    // ─── Lifecycle ───────────────────────────────────────────────

    private void Awake()
    {
        InitPool();
    }

    // ─── Detección de triggers ───────────────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        // El trigger de este GameObject es el de inicio
        if (currentState == EventState.Idle)
        {
            StartEvent();
        }
    }

    /// <summary>
    /// Llamado por EventTriggerRelay adjunto al triggerEnd cuando el jugador lo activa.
    /// </summary>
    public void OnPlayerExitedZone()
    {
        if (currentState != EventState.Active)
            return;

        StopStalactiteRain();
        RestoreMusic();
        currentState = EventState.Finished;
    }

    /// <summary>
    /// Al terminar el evento reproduce la pista de fin si está asignada; si no,
    /// restaura la música que sonaba antes de iniciar el evento.
    /// </summary>
    private void RestoreMusic()
    {
        if (AudioManager.Instance == null)
            return;

        MusicTrackSO trackToPlay = endMusic != null ? endMusic : previousMusic;
        if (trackToPlay != null)
        {
            AudioManager.Instance.PlayMusic(trackToPlay);
        }
    }

    // ─── Flujo del evento ────────────────────────────────────────

    private void StartEvent()
    {
        currentState = EventState.Active;

        // Cambio de música: guardar la actual para restaurarla al terminar y
        // hacer crossfade a la música del evento.
        if (eventMusic != null && AudioManager.Instance != null)
        {
            previousMusic = AudioManager.Instance.CurrentMusicTrack;
            AudioManager.Instance.PlayMusic(eventMusic);
        }

        // Shake de cámara al iniciar el evento
        if (cameraShake != null)
        {
            cameraShake.Shake(shakeDuration, shakeMagnitude);
        }

        // Fase 1: activar flyby
        if (flybyObject != null)
        {
            flybyObject.gameObject.SetActive(true);
        }

        // Fase 2: colapso permanente de plataformas
        if (crumblePlatforms != null)
        {
            for (int i = 0; i < crumblePlatforms.Length; i++)
            {
                if (crumblePlatforms[i] != null)
                {
                    crumblePlatforms[i].ForceCollapsePermanent();
                }
            }
        }

        // Fase 3: iniciar lluvia de estalactitas
        spawnCoroutine = StartCoroutine(StalactiteSpawnLoop());
    }

    private void StopStalactiteRain()
    {
        if (spawnCoroutine != null)
        {
            StopCoroutine(spawnCoroutine);
            spawnCoroutine = null;
        }

        // Desactivar estalactitas activas restantes
        for (int i = 0; i < stalactitePool.Length; i++)
        {
            if (stalactitePool[i] != null && stalactitePool[i].activeSelf)
            {
                stalactitePool[i].SetActive(false);
            }
        }
    }

    // ─── Pool ────────────────────────────────────────────────────

    private void InitPool()
    {
        if (stalactitePrefab == null)
            return;

        stalactitePool = new GameObject[poolSize];

        for (int i = 0; i < poolSize; i++)
        {
            stalactitePool[i] = Instantiate(stalactitePrefab, transform);
            stalactitePool[i].SetActive(false);
        }
    }

    private GameObject GetPooledStalactite()
    {
        // Búsqueda circular en el pool
        for (int i = 0; i < poolSize; i++)
        {
            int index = (poolIndex + i) % poolSize;

            if (!stalactitePool[index].activeSelf)
            {
                poolIndex = (index + 1) % poolSize;
                return stalactitePool[index];
            }
        }

        // Pool lleno — reusar el más antiguo (circular)
        GameObject oldest = stalactitePool[poolIndex];
        oldest.SetActive(false);
        poolIndex = (poolIndex + 1) % poolSize;
        return oldest;
    }

    // ─── Spawner ─────────────────────────────────────────────────

    private IEnumerator StalactiteSpawnLoop()
    {
        WaitForSeconds wait = new WaitForSeconds(spawnInterval);

        while (true)
        {
            SpawnStalactite();
            yield return wait;
        }
    }

    private void SpawnStalactite()
    {
        if (playerTransform == null)
            return;

        if (!AreaIsValid())
            return;

        GameObject stalactite = GetPooledStalactite();
        if (stalactite == null)
            return;

        Vector3 spawnPosition = SampleSpawnPosition();
        stalactite.transform.position = spawnPosition;
        stalactite.SetActive(true);
    }

    // ─── Distribución por zonas ──────────────────────────────────

    private enum SpawnZone
    {
        Overhead,
        NearPlayer,
        FullArea
    }

    private Vector3 SampleSpawnPosition()
    {
        SpawnZone zone = PickZone();

        Vector3 xz;
        switch (zone)
        {
            case SpawnZone.Overhead:
                xz = SampleOverhead();
                break;
            case SpawnZone.NearPlayer:
                xz = SampleNearPlayer();
                break;
            default:
                xz = SampleQuadUniform();
                break;
        }

        float baseY = GetAreaAverageY();
        return new Vector3(xz.x, baseY + spawnHeightOffset, xz.z);
    }

    private SpawnZone PickZone()
    {
        float total = weightOverhead + weightNearPlayer + weightFullArea;
        if (total <= 0f)
            return SpawnZone.FullArea;

        float roll = Random.value * total;
        if (roll < weightOverhead)
            return SpawnZone.Overhead;
        if (roll < weightOverhead + weightNearPlayer)
            return SpawnZone.NearPlayer;
        return SpawnZone.FullArea;
    }

    private Vector3 SampleOverhead()
    {
        Vector2 c = Random.insideUnitCircle * overheadRadius;
        Vector3 candidate = new Vector3(
            playerTransform.position.x + c.x,
            0f,
            playerTransform.position.z + c.y
        );

        // Si el jugador está fuera del área, fallback al sample uniforme del quad
        return IsInsideAreaXZ(candidate) ? candidate : SampleQuadUniform();
    }

    private Vector3 SampleNearPlayer()
    {
        Vector2 c = Random.insideUnitCircle * nearPlayerRadius;
        Vector3 candidate = new Vector3(
            playerTransform.position.x + c.x,
            0f,
            playerTransform.position.z + c.y
        );

        return IsInsideAreaXZ(candidate) ? candidate : SampleQuadUniform();
    }

    private Vector3 SampleQuadUniform()
    {
        // Bilinear interp: P(u,v) = lerp(lerp(A,B,u), lerp(D,C,u), v)
        float u = Random.value;
        float v = Random.value;
        Vector3 ab = Vector3.Lerp(areaCorners[0].position, areaCorners[1].position, u);
        Vector3 dc = Vector3.Lerp(areaCorners[3].position, areaCorners[2].position, u);
        return Vector3.Lerp(ab, dc, v);
    }

    // ─── Área (cuadrilátero) ─────────────────────────────────────

    private bool AreaIsValid()
    {
        if (areaCorners == null || areaCorners.Length < 4)
            return false;

        for (int i = 0; i < 4; i++)
        {
            if (areaCorners[i] == null)
                return false;
        }

        return true;
    }

    private float GetAreaAverageY()
    {
        return (areaCorners[0].position.y
              + areaCorners[1].position.y
              + areaCorners[2].position.y
              + areaCorners[3].position.y) * 0.25f;
    }

    private bool IsInsideAreaXZ(Vector3 worldPoint)
    {
        Vector2 p = ToXZ(worldPoint);
        Vector2 a = ToXZ(areaCorners[0].position);
        Vector2 b = ToXZ(areaCorners[1].position);
        Vector2 c = ToXZ(areaCorners[2].position);
        Vector2 d = ToXZ(areaCorners[3].position);

        // Quad convexo: el punto está dentro si queda al mismo lado de las 4 aristas
        float s1 = Cross2D(b - a, p - a);
        float s2 = Cross2D(c - b, p - b);
        float s3 = Cross2D(d - c, p - c);
        float s4 = Cross2D(a - d, p - d);

        bool allPositive = s1 >= 0f && s2 >= 0f && s3 >= 0f && s4 >= 0f;
        bool allNegative = s1 <= 0f && s2 <= 0f && s3 <= 0f && s4 <= 0f;
        return allPositive || allNegative;
    }

    private static Vector2 ToXZ(Vector3 v) => new Vector2(v.x, v.z);

    private static float Cross2D(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    // ─── Debug ───────────────────────────────────────────────────

    private void OnDrawGizmos()
    {
        // Dibujar el cuadrilátero del área si las 4 esquinas están asignadas
        if (AreaIsValid())
        {
            Vector3 a = areaCorners[0].position;
            Vector3 b = areaCorners[1].position;
            Vector3 c = areaCorners[2].position;
            Vector3 d = areaCorners[3].position;

            Gizmos.color = new Color(0.8f, 0.1f, 0.1f, 0.8f);
            Gizmos.DrawLine(a, b);
            Gizmos.DrawLine(b, c);
            Gizmos.DrawLine(c, d);
            Gizmos.DrawLine(d, a);

            Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.9f);
            Gizmos.DrawWireSphere(a, 0.25f);
            Gizmos.DrawWireSphere(b, 0.25f);
            Gizmos.DrawWireSphere(c, 0.25f);
            Gizmos.DrawWireSphere(d, 0.25f);
        }

        if (playerTransform == null)
            return;

        // Zona "directamente encima" (radio chico)
        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.7f);
        Gizmos.DrawWireSphere(playerTransform.position, overheadRadius);

        // Zona "cerca del jugador" (radio mediano)
        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.5f);
        Gizmos.DrawWireSphere(playerTransform.position, nearPlayerRadius);
    }
}