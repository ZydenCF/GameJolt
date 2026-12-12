using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Cualquier objeto que pueda ser "recolectado" directamente por código, sin
/// depender de que un Collider trigger llegue a superponerse con el jugador.
/// Lo implementan los pickups (ej: ScorePickup) para que ScatterHomingFlight
/// pueda dispararlos apenas termina su vuelo hacia el jugador.
/// </summary>
public interface ICollectible
{
    // [Cambio 02/07] Firma anterior, sin parámetro. Se cambió para poder
    // informarle al pickup quién lo recolectó (necesario para HealthPickup/
    // ManaPickup, que necesitan curar/recargar a alguien específico).
    // void Collect();
    void Collect(GameObject collector);
}

/// <summary>
/// Parámetros de una secuencia de "dispersión + vuelo hacia el jugador".
/// Es un [Serializable] plano (no un MonoBehaviour) para poder exponerlo como
/// un solo campo agrupado en el Inspector de cualquier script dueño (ej:
/// BreakableObject para fragmentos de cristal, EnemyHealth para loot al morir),
/// en vez de repetir una docena de campos sueltos en cada uno.
/// </summary>
[System.Serializable]
public class ScatterHomingSettings
{
    [Header("Dispersión")]
    [Tooltip("Distancia mínima que recorre cada objeto en su dispersión inicial.")]
    public float scatterMinDistance = 1f;

    [Tooltip("Distancia máxima que recorre cada objeto en su dispersión inicial.")]
    public float scatterMaxDistance = 3f;

    [Tooltip("Velocidad de la dispersión, en unidades del mundo por segundo. Más alto = sale disparado como una explosión; más bajo = flota hacia afuera.")]
    public float scatterSpeed = 12f;

    [Tooltip("Duración mínima de la dispersión, en segundos, sin importar qué tan alto sea Scatter Speed. Evita que una distancia muy corta se sienta como un teletransporte instantáneo.")]
    public float minScatterDuration = 0.08f;

    [Tooltip("Curva de easing de la dispersión (eje X = progreso 0-1, eje Y = fracción de la distancia recorrida). Por defecto arranca rápido y frena (ease-out), como una explosión perdiendo impulso.")]
    public AnimationCurve scatterEase = new AnimationCurve(new Keyframe(0f, 0f, 2.5f, 2.5f), new Keyframe(1f, 1f, 0f, 0f));

    [Tooltip("Sesgo hacia arriba de la dirección de dispersión (0 = totalmente al azar en la esfera, 1 = siempre hacia arriba). Evita que salga disparado hacia el suelo.")]
    [Range(0f, 1f)]
    public float scatterUpwardBias = 0.3f;

    [Header("Vuelo hacia el jugador")]
    [Tooltip("Tag usado para encontrar al jugador (destino del vuelo/homing).")]
    public string playerTag = "Player";

    [Tooltip("Tiempo de espera tras terminar la dispersión antes de empezar a volar hacia el jugador.")]
    public float homingDelay = 0.2f;

    [Tooltip("Velocidad inicial de vuelo hacia el jugador, en unidades del mundo por segundo.")]
    public float homingSpeed = 12f;

    [Tooltip("Cuánto aumenta la velocidad de homing por segundo mientras vuela (efecto de 'succión' progresiva). 0 = velocidad constante.")]
    public float homingAcceleration = 8f;

    [Tooltip("Distancia a la que se considera que el objeto llegó al jugador: se recolecta (si aplica), se dispara el evento de llegada, y se destruye.")]
    public float homingArriveDistance = 0.4f;

    [Tooltip("Velocidad de rotación (grados/seg) aplicada durante todo el vuelo, solo para darle vida visual.")]
    public float spinSpeed = 180f;

    /// <summary>Busca el Transform del jugador según playerTag. Null si no lo encuentra.</summary>
    public Transform FindPlayerTransform()
    {
        if (string.IsNullOrEmpty(playerTag))
            return null;

        GameObject playerGO = GameObject.FindGameObjectWithTag(playerTag);
        return playerGO != null ? playerGO.transform : null;
    }

    /// <summary>Dirección de dispersión al azar, mezclada con Vector3.up según scatterUpwardBias.</summary>
    public Vector3 RandomScatterDirection()
    {
        Vector3 randomDir = Random.onUnitSphere;
        Vector3 biased = Vector3.Lerp(randomDir, Vector3.up, scatterUpwardBias);
        return biased.normalized;
    }

    /// <summary>Distancia de dispersión al azar entre scatterMinDistance y scatterMaxDistance.</summary>
    public float RandomScatterDistance()
    {
        return Random.Range(scatterMinDistance, scatterMaxDistance);
    }
}

/// <summary>
/// Componente reutilizable que ejecuta, sobre el GameObject al que se agrega,
/// una secuencia de "dispersión + vuelo hacia el jugador":
///
///   1) Dispersión: se mueve desde el punto de origen hasta origen + dirección*distancia
///      (dirección al azar, distancia controlable vía ScatterHomingSettings),
///      siguiendo una curva de easing, con duración calculada a partir de
///      scatterSpeed (unidades/seg) y la distancia de este objeto en particular.
///   2) Homing: tras un breve delay, vuela hacia el Transform del jugador (con
///      velocidad y aceleración configurables) hasta llegar, momento en el que
///      recolecta (si el objeto implementa ICollectible), invoca el evento de
///      llegada, y se destruye.
///
/// Ambas fases mueven el transform directamente (no usan física). Si el objeto
/// trae un Rigidbody, se neutraliza (kinematic + sin gravedad) para que la
/// física no pelee con el movimiento manual. Si trae un componente que
/// implementa ICollectible (ej: ScorePickup) y además es un Behaviour (ej:
/// cualquier MonoBehaviour), se desactiva durante el vuelo para que su propio
/// Update() (bobbing, rotación, etc.) no pelee por el transform, y se llama a
/// Collect() directamente al llegar al jugador.
///
/// Se usa tanto desde BreakableObject (fragmentos de cristal) como desde
/// EnemyHealth (loot al morir): cualquier dueño llama a Launch(...) tras
/// agregar este componente a la instancia recién creada.
/// </summary>
public class ScatterHomingFlight : MonoBehaviour
{
    private ICollectible collectible;

    private void Awake()
    {
        // Si el prefab trae un Rigidbody, lo neutralizamos por completo: este
        // componente controla la posición a mano durante todo el vuelo
        // (dispersión + homing), así que la física no debe tocarlo en ningún
        // momento o pelea con nuestros Vector3.Lerp/MoveTowards y lo tira al
        // piso apenas dejamos de escribir la posición cada frame (ej: durante
        // homingDelay).
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        // El prefab puede traer un componente ICollectible (ej: ScorePickup) con
        // su propio bobbing/rotación, pensado para un ítem quieto en el piso. Lo
        // desactivamos durante el vuelo para que su Update() no pelee por el
        // transform.position, pero guardamos la referencia para llamar a
        // Collect() directamente al llegar al jugador (ver FlightRoutine), sin
        // depender de que el trigger físico llegue a detectar la colisión con
        // algo que viene volando rápido.
        collectible = GetComponent<ICollectible>();
        if (collectible is Behaviour behaviour)
            behaviour.enabled = false;
    }

    /// <summary>
    /// Arranca la secuencia de vuelo. origin/direction/distance definen el
    /// punto de dispersión; settings trae el resto de la configuración
    /// (velocidades, curva, homing); target es el Transform del jugador
    /// (puede ser null: en ese caso el objeto se dispersa y se autodestruye
    /// sin volar hacia nada); onArrived es opcional, para hooks extra del dueño.
    /// </summary>
    public void Launch(Vector3 origin, Vector3 direction, float distance, ScatterHomingSettings settings, Transform target, UnityEvent onArrived)
    {
        StartCoroutine(FlightRoutine(origin, direction, distance, settings, target, onArrived));
    }

    private IEnumerator FlightRoutine(Vector3 origin, Vector3 direction, float distance, ScatterHomingSettings settings, Transform target, UnityEvent onArrived)
    {
        Vector3 scatterTarget = origin + direction * distance;

        // Duración basada en velocidad: este objeto tarda distance/scatterSpeed
        // segundos en llegar a su punto de dispersión, así que con scatterSpeed
        // alto todos "explotan" con el mismo impulso en vez de tardar lo mismo
        // sin importar qué tan lejos les tocó ir. minScatterDuration evita que
        // una distancia muy corta se sienta como un salto instantáneo.
        float scatterDuration = Mathf.Max(distance / Mathf.Max(settings.scatterSpeed, 0.0001f), settings.minScatterDuration);

        // --- Fase 1: dispersión hacia afuera ---
        if (scatterDuration > 0f)
        {
            float elapsed = 0f;
            while (elapsed < scatterDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / scatterDuration);
                float eased = settings.scatterEase != null ? settings.scatterEase.Evaluate(t) : t;
                transform.position = Vector3.Lerp(origin, scatterTarget, eased);
                Spin(settings.spinSpeed);
                yield return null;
            }
        }
        transform.position = scatterTarget;

        // --- Espera antes de volar hacia el jugador ---
        if (settings.homingDelay > 0f)
        {
            float waited = 0f;
            while (waited < settings.homingDelay)
            {
                waited += Time.deltaTime;
                Spin(settings.spinSpeed);
                yield return null;
            }
        }

        // Si no se encontró jugador (tag mal puesto, nivel sin jugador, etc.),
        // no hay hacia dónde volar: dejamos el objeto un momento y lo destruimos
        // para no acumular basura en la escena.
        if (target == null)
        {
            yield return new WaitForSeconds(2f);
            Destroy(gameObject);
            yield break;
        }

        // --- Fase 2: vuelo (homing) hacia el jugador ---
        float currentSpeed = settings.homingSpeed;
        while (target != null && Vector3.Distance(transform.position, target.position) > settings.homingArriveDistance)
        {
            currentSpeed += settings.homingAcceleration * Time.deltaTime;
            transform.position = Vector3.MoveTowards(transform.position, target.position, currentSpeed * Time.deltaTime);
            Spin(settings.spinSpeed);
            yield return null;
        }

        // Recolección: si el objeto implementa ICollectible, lo llamamos
        // directamente (suma puntos/vida/mana, sonido, evento) sin depender de
        // que el trigger físico llegue a superponerse con el jugador.
        // collectible?.Collect(); // [Cambio 02/07] firma vieja, ver nota en la interfaz
        collectible?.Collect(target != null ? target.gameObject : null);

        onArrived?.Invoke();
        Destroy(gameObject);
    }

    private void Spin(float spinSpeed)
    {
        if (spinSpeed == 0f)
            return;

        transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
    }
}