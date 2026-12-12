using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Objeto rompible que aguanta un único golpe e integra con el sistema de vida
/// (BaseHealth → IDamageable), por lo que es golpeable por cualquier sistema
/// que dañe IDamageable (ej: PlayerCombat).
///
/// Al morir (1 golpe):
///   - Desactiva isKinematic en una lista de Rigidbodies para que las piezas
///     caigan por física.
///   - Apaga un GameObject distintivo (típicamente el modelo "íntegro" antes
///     de romperse).
///   - Tras un breve settle, las piezas se hunden lentamente hacia abajo y se
///     destruyen al terminar (opcional).
///
/// SETUP EN INSPECTOR:
/// 1. Añadir este componente al GameObject root del objeto rompible.
/// 2. Asegurarse que el root (o un hijo) tenga un Collider en alguna layer
///    incluida en PlayerCombat.damageableLayers (PlayerCombat usa
///    GetComponentInParent&lt;IDamageable&gt; al detectar hits).
/// 3. Asignar el modelo íntegro a intactVisual (se SetActive(false) al romper).
/// 4. Asignar los Rigidbodies de las piezas a piecesToRelease (cada uno arranca
///    isKinematic = true y se vuelve no-kinematic al romper).
/// </summary>
public class BreakableObject : BaseHealth
{
    [Header("Piezas a soltar")]
    [Tooltip("Rigidbodies cuyo isKinematic se desactiva al romper, dejándolos caer por física.")]
    [SerializeField] private Rigidbody[] piecesToRelease;

    [Header("Visual íntegro")]
    [Tooltip("GameObject único que se desactiva al romper (típicamente el modelo entero sin daño).")]
    [SerializeField] private GameObject intactVisual;

    [Header("Hundimiento de piezas")]
    [Tooltip("Tiempo que las piezas siguen físicas tras romper (para que aterricen) antes de empezar a hundirse.")]
    [SerializeField] private float settleDelay = 1.5f;

    [Tooltip("Velocidad del hundimiento en unidades del mundo por segundo (eje Y negativo).")]
    [SerializeField] private float sinkSpeed = 0.15f;

    [Tooltip("Distancia vertical total que cada pieza recorre hundiéndose desde su posición tras el settle.")]
    [SerializeField] private float sinkDistance = 1.5f;

    [Tooltip("Si está activo, destruye los GameObjects de las piezas cuando terminan de hundirse.")]
    [SerializeField] private bool destroyPiecesWhenSunk = true;

    [Header("Audio (Opcional)")]
    [Tooltip("Sonido al romperse. AudioSource temporal (PlayAtPoint), sobrevive a la desactivación/destrucción del objeto.")]
    [SerializeField] private AudioEventSO breakSound;

    [Header("VFX (Opcional)")]
    [Tooltip("Prefab de partículas (ej: Crystal Break) que se instancia al romperse el cristal.")]
    [SerializeField] private GameObject breakEffectPrefab;

    [Tooltip("Desplazamiento aplicado a la posición de spawn del VFX de rotura, relativo a este GameObject.")]
    [SerializeField] private Vector3 breakEffectOffset = Vector3.zero;

    [Header("Fragmentos de cristal (dispersión + vuelo hacia el jugador)")]
    [Tooltip("Prefab del fragmento de cristal pequeño que sale volando al romper. Se le añade automáticamente el componente ScatterHomingFlight.")]
    [SerializeField] private GameObject fragmentPrefab;

    [Tooltip("Cantidad de fragmentos a instanciar al romper.")]
    [SerializeField] private int fragmentCount = 3;

    [Tooltip("Punto desde el que se instancian los fragmentos. Si se deja vacío, se usa la posición de este GameObject.")]
    [SerializeField] private Transform fragmentSpawnPoint;

    [Tooltip("Configuración de dispersión y vuelo hacia el jugador, compartida con el sistema de loot de EnemyHealth.")]
    [SerializeField] private ScatterHomingSettings fragmentFlightSettings = new ScatterHomingSettings();

    [Tooltip("Se invoca en cada fragmento al llegar al jugador. Útil para sumar recurso, sonido o VFX de recolección.")]
    [SerializeField] private UnityEvent onFragmentArrivedAtPlayer;

    protected override void Awake()
    {
        // Contrato fijo: estos objetos siempre caen al primer golpe.
        // Forzamos el valor incluso si el inspector tiene otro número heredado de BaseHealth.
        maxHealth = 1;
        base.Awake();
    }

    protected override void Die()
    {
        // Orden importante:
        // 1. Detachar y soltar piezas ANTES de apagar el visual íntegro, porque
        //    si intactVisual es este mismo GameObject (o un ancestro), las piezas
        //    se desactivarían en cascada y dejarían de simular física.
        // 2. Spawnear el runner del hundimiento sobre un GO independiente para
        //    que la corutina sobreviva aunque este componente quede inactive.
        // 3. Apagar el visual al final.

        // Sonido de rotura primero: PlayAtPoint usa un AudioSource temporal que sobrevive
        // aunque este GameObject quede inactive tras HideIntactVisual (intactVisual puede
        // ser este mismo objeto/ancestro).
        if (breakSound != null)
            breakSound.PlayAtPoint(transform.position);

        // VFX de rotura (ej: Crystal Break), en la posición del cristal.
        if (breakEffectPrefab != null)
            VfxUtility.SpawnAutoDestroyingEffect(breakEffectPrefab, transform.position + breakEffectOffset, breakEffectPrefab.transform.rotation);

        ReleaseAndDetachPieces();
        SpawnPieceSinker();
        SpawnFragments();
        HideIntactVisual();

        // Dispara OnDied para que otros sistemas (audio, VFX, score) puedan reaccionar.
        base.Die();
    }

    private void SpawnFragments()
    {
        if (fragmentPrefab == null || fragmentCount <= 0)
            return;

        Transform player = fragmentFlightSettings.FindPlayerTransform();
        Vector3 origin = fragmentSpawnPoint != null ? fragmentSpawnPoint.position : transform.position;

        for (int i = 0; i < fragmentCount; i++)
        {
            GameObject fragmentGO = Instantiate(fragmentPrefab, origin, Random.rotation);

            ScatterHomingFlight flight = fragmentGO.GetComponent<ScatterHomingFlight>();
            if (flight == null)
                flight = fragmentGO.AddComponent<ScatterHomingFlight>();

            Vector3 direction = fragmentFlightSettings.RandomScatterDirection();
            float distance = fragmentFlightSettings.RandomScatterDistance();

            flight.Launch(origin, direction, distance, fragmentFlightSettings, player, onFragmentArrivedAtPlayer);
        }
    }

    private void ReleaseAndDetachPieces()
    {
        if (piecesToRelease == null)
            return;

        for (int i = 0; i < piecesToRelease.Length; i++)
        {
            Rigidbody rb = piecesToRelease[i];
            if (rb == null)
                continue;

            // Reparentar al root de la escena conservando la pose mundial. Así las
            // piezas sobreviven a cualquier SetActive(false) que ocurra en su antigua
            // jerarquía (típicamente cuando intactVisual == este mismo GameObject).
            rb.transform.SetParent(null, worldPositionStays: true);
            rb.isKinematic = false;
        }
    }

    private void SpawnPieceSinker()
    {
        if (piecesToRelease == null || piecesToRelease.Length == 0)
            return;

        // GameObject independiente para hostear la corutina del hundimiento.
        // No es hijo de nada: vive en la raíz de la escena y se autodestruye al terminar.
        GameObject host = new GameObject($"{name}_PieceSinker");
        BreakablePieceSinker sinker = host.AddComponent<BreakablePieceSinker>();
        sinker.Begin(piecesToRelease, settleDelay, sinkSpeed, sinkDistance, destroyPiecesWhenSunk);
    }

    private void HideIntactVisual()
    {
        if (intactVisual == null)
            return;

        intactVisual.SetActive(false);
    }
}

/// <summary>
/// Helper interno que ejecuta la corutina de hundimiento en su propio GameObject.
/// Se separa del BreakableObject para que el hundimiento siga corriendo aunque el
/// breakable (o el GameObject que lo contiene) quede inactive tras el break.
/// </summary>
internal class BreakablePieceSinker : MonoBehaviour
{
    public void Begin(Rigidbody[] pieces, float settleDelay, float sinkSpeed, float sinkDistance, bool destroyWhenSunk)
    {
        StartCoroutine(SinkRoutine(pieces, settleDelay, sinkSpeed, sinkDistance, destroyWhenSunk));
    }

    private IEnumerator SinkRoutine(Rigidbody[] pieces, float settleDelay, float sinkSpeed, float sinkDistance, bool destroyWhenSunk)
    {
        // Esperar a que las piezas terminen de caer/rebotar por física.
        yield return new WaitForSeconds(settleDelay);

        // Pasar a kinematic y cachear posiciones de partida del hundimiento.
        // Kinematic permite atravesar el suelo sin que la física las empuje hacia arriba.
        Transform[] pieceTransforms = new Transform[pieces.Length];
        Vector3[] startPositions = new Vector3[pieces.Length];

        for (int i = 0; i < pieces.Length; i++)
        {
            Rigidbody rb = pieces[i];
            if (rb == null)
                continue;

            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;

            pieceTransforms[i] = rb.transform;
            startPositions[i] = rb.transform.position;
        }

        // Hundir aplicando el mismo offset acumulado a todas las piezas para
        // mantener su disposición relativa tras el settle.
        float traveled = 0f;
        while (traveled < sinkDistance)
        {
            traveled = Mathf.Min(traveled + sinkSpeed * Time.deltaTime, sinkDistance);
            Vector3 offset = Vector3.down * traveled;

            for (int i = 0; i < pieceTransforms.Length; i++)
            {
                Transform t = pieceTransforms[i];
                if (t == null)
                    continue;

                t.position = startPositions[i] + offset;
            }

            yield return null;
        }

        if (destroyWhenSunk)
        {
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i] != null)
                    Destroy(pieces[i].gameObject);
            }
        }

        Destroy(gameObject);
    }
}