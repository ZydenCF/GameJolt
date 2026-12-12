using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Fragmento de una cabeza de puzzle. Maneja la explosión física, la animación
/// de retorno al origen (puzzle fallido) y el hundimiento (puzzle resuelto).
///
/// SETUP:
/// - Requiere Rigidbody configurado como kinematic, sin gravedad (estado de reposo).
/// - PuzzleHeadArmable llama a Init() para registrar el callback de retorno.
/// - El GameObject debe estar desactivado al inicio; se activa en Explode().
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class HeadFragment : MonoBehaviour
{
    [Header("Explosión")]
    [Tooltip("Fuerza radial aplicada desde el centro de la cabeza al explotar.")]
    [SerializeField] private float explosionForce = 5f;

    [Tooltip("Fuerza vertical adicional aplicada al explotar (efecto de vuelo hacia arriba).")]
    [SerializeField] private float upwardForce = 2f;

    [Tooltip("Torque aleatorio máximo aplicado al explotar (rotación en vuelo).")]
    [SerializeField] private float randomTorque = 3f;

    [Header("Retorno (puzzle fallido)")]
    [Tooltip("Duración de la animación de retorno al origen.")]
    [SerializeField, Min(0.1f)] private float returnDuration = 0.8f;

    [Tooltip("Curva de retorno. Recomendado: ease-in acelerado para efecto de absorción.")]
    [SerializeField] private AnimationCurve returnCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Scale Punch al llegar")]
    [Tooltip("Escala máxima durante el punch antes de desactivarse.")]
    [SerializeField] private float punchScale = 1.2f;

    [Tooltip("Duración del scale punch.")]
    [SerializeField, Min(0.01f)] private float punchDuration = 0.15f;

    [Header("Hundimiento (puzzle resuelto)")]
    [Tooltip("Tiempo que el fragmento permanece en el suelo antes de empezar a hundirse.")]
    [SerializeField, Min(0f)] private float settleDelay = 1.5f;

    [Tooltip("Velocidad de hundimiento en unidades por segundo (eje Y negativo).")]
    [SerializeField] private float sinkSpeed = 0.15f;

    [Tooltip("Distancia vertical total que recorre hundiéndose desde su posición tras el settle.")]
    [SerializeField] private float sinkDistance = 1.5f;

    // ─── Referencias cacheadas ──────────────────────────────────

    private Transform _t;
    private Rigidbody _rb;

    // Padre original (ej: el objeto que tiene MovingPlatform). Se cachea acá
    // porque Explode() desparenta al fragmento para que la física de la
    // explosión/caída no se vea arrastrada si ese padre se mueve -- y
    // ReturnRoutine() necesita volver a parentear ANTES de animar de vuelta,
    // ya que _originPosition está cacheada en espacio local relativo a este
    // padre (ver Awake más abajo).
    private Transform _originalParent;

    // ─── Estado de origen ───────────────────────────────────────

    private Vector3 _originPosition;
    private Quaternion _originRotation;
    private Vector3 _originScale;

    // ─── Estado interno ─────────────────────────────────────────

    private bool _isExploded;
    private Coroutine _activeRoutine;

    // ─── Callback ───────────────────────────────────────────────

    // Llamado al terminar la animación de retorno; PuzzleHeadArmable lo usa para el contador
    private Action _onReturnComplete;

    // ─── Lifecycle ──────────────────────────────────────────────

    private void Awake()
    {
        _t = transform;
        _rb = GetComponent<Rigidbody>();
        _originalParent = _t.parent;

        // Cachear estado de origen antes de cualquier movimiento físico
        _originPosition = _t.localPosition;
        _originRotation = _t.localRotation;
        _originScale = _t.localScale;
    }

    private void OnEnable()
    {
        // Awake no corre en GOs desactivados hasta su primera activación.
        // OnEnable garantiza el estado de reposo cada vez que el fragmento se activa,
        // pero solo si aún no ha sido lanzado (Explode lo activará con física real).
        if (_rb == null || _isExploded) return;

        _rb.isKinematic = true;
        _rb.useGravity = false;
    }

    // ─── API pública ────────────────────────────────────────────

    /// <summary>
    /// Registra el callback que PuzzleHeadArmable escucha para el contador de retorno.
    /// Llamado por PuzzleHeadArmable.Awake() durante la inicialización.
    /// </summary>
    public void Init(Action onReturnComplete)
    {
        _onReturnComplete = onReturnComplete;
    }

    /// <summary>
    /// Activa el fragmento y aplica física de explosión radial desde el centro de la cabeza.
    /// </summary>
    public void Explode(Vector3 headCenter)
    {
        // Marcar como explotado ANTES de SetActive para que OnEnable no fuerce kinematic
        // Marcar ANTES de SetActive para que OnEnable no fuerce kinematic
        Debug.Log($"[{gameObject.name}] Explode | _isExploded antes: {_isExploded} | active: {gameObject.activeSelf}");

        _isExploded = true;

        // SetActive primero para garantizar que Awake corrió y _t/_rb están cacheados.
        // Los GOs desactivados no corren Awake hasta su primera activación.
        // StopActiveRoutine va después porque no puede detener coroutines en GOs inactivos.
        gameObject.SetActive(true);

        StopActiveRoutine();

        // Desparentar del padre original (ej: un objeto con MovingPlatform):
        // una vez que el fragmento explota y cae, no debe seguir moviéndose con
        // la plataforma -- solo la cabeza intacta debería moverse con ella.
        // worldPositionStays:true preserva la posición/rotación mundial actual,
        // así no hay salto visual en el momento del desparentado.
        _t.SetParent(null, worldPositionStays: true);

        // Resetear escala por si PunchRoutine o SinkRoutine la dejaron modificada
        _t.localScale = _originScale;

        Debug.Log($"[{gameObject.name}] Explode post-setup | kinematic: {_rb.isKinematic} | gravity: {_rb.useGravity} | velocity: {_rb.linearVelocity}");
        // Limpiar estado del Rigidbody antes de aplicar fuerzas —
        // un Sink o ReturnRoutine previo puede haberlo dejado kinematic o con velocidad sucia
        _rb.isKinematic = false;
        _rb.useGravity = true;
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;

        // Dirección radial desde el centro de la cabeza hacia el fragmento
        Vector3 radialDirection = (_t.position - headCenter).normalized;

        // Agregar componente vertical para que vuelen hacia arriba antes de caer
        Vector3 force = radialDirection * explosionForce + Vector3.up * upwardForce;
        _rb.AddForce(force, ForceMode.Impulse);

        // Torque aleatorio para rotación en vuelo
        Vector3 torque = UnityEngine.Random.insideUnitSphere * randomTorque;
        _rb.AddTorque(torque, ForceMode.Impulse);
        Debug.Log($"[{gameObject.name}] Explode fuerza aplicada | force: {force} | radial: {radialDirection}");
    }

    /// <summary>
    /// Inicia la animación de retorno al origen. Llamado cuando el puzzle falla.
    /// Al terminar notifica via callback a PuzzleHeadArmable.
    /// </summary>
    public void ReturnToOrigin()
    {
        StopActiveRoutine();
        _activeRoutine = StartCoroutine(ReturnRoutine());
    }

    /// <summary>
    /// Inicia el hundimiento del fragmento. Llamado cuando el puzzle se resuelve.
    /// El fragmento espera settleDelay, luego se hunde y se desactiva.
    /// Solo actúa si el fragmento está activo y explotado — ignora fragmentos
    /// que están en ReturnRoutine o ya desactivados.
    /// </summary>
    public void Sink()
    {
        // Solo hundir fragmentos que están físicamente en la escena tras explotar
        if (!gameObject.activeSelf || !_isExploded) return;

        StopActiveRoutine();

        // Detener física antes de hundir para que no rebote contra el suelo
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;
        _rb.isKinematic = true;
        _rb.useGravity = false;

        _activeRoutine = StartCoroutine(SinkRoutine());
    }

    // ─── Coroutines ─────────────────────────────────────────────

    private IEnumerator ReturnRoutine()
    {
        // Detener física para tomar control manual de la posición
        _rb.isKinematic = true;
        _rb.useGravity = false;
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;

        // Volver a parentear ANTES de leer localPosition: _originPosition está
        // cacheada en espacio local relativo a _originalParent (ver Awake), así
        // que sin esto el lerp de abajo animaría hacia un destino sin sentido
        // (o el fragmento quedaría desparentado para siempre). worldPositionStays
        // preserva dónde está ahora mismo, así no hay salto visual al reparentar.
        if (_originalParent != null && _t.parent != _originalParent)
            _t.SetParent(_originalParent, worldPositionStays: true);

        Vector3 startPosition = _t.localPosition;
        Quaternion startRotation = _t.localRotation;

        float elapsed = 0f;
        float duration = Mathf.Max(0.1f, returnDuration);

        // Fase 1: lerp de posición y rotación hacia el origen
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / duration);
            float curved = returnCurve != null ? returnCurve.Evaluate(normalized) : normalized;

            _t.localPosition = Vector3.Lerp(startPosition, _originPosition, curved);
            _t.localRotation = Quaternion.Lerp(startRotation, _originRotation, curved);

            yield return null;
        }

        // Asegurar posición exacta al terminar el lerp
        _t.localPosition = _originPosition;
        _t.localRotation = _originRotation;

        // Fase 2: scale punch antes de desactivarse
        yield return StartCoroutine(PunchRoutine());

        // Desactivar y notificar a PuzzleHeadArmable
        _isExploded = false;
        gameObject.SetActive(false);

        _onReturnComplete?.Invoke();
        _activeRoutine = null;
    }

    private IEnumerator SinkRoutine()
    {
        // Esperar a que el fragmento termine de asentarse en el suelo
        yield return new WaitForSeconds(settleDelay);

        Vector3 startPosition = _t.position;
        float traveled = 0f;

        // Hundir gradualmente en el eje Y hasta alcanzar sinkDistance
        while (traveled < sinkDistance)
        {
            traveled = Mathf.Min(traveled + sinkSpeed * Time.deltaTime, sinkDistance);
            _t.position = startPosition + Vector3.down * traveled;
            yield return null;
        }

        _isExploded = false;
        _activeRoutine = null;
        gameObject.SetActive(false);
    }

    private IEnumerator PunchRoutine()
    {
        float elapsed = 0f;
        float halfTime = punchDuration * 0.5f;

        // Crecer hasta punchScale
        while (elapsed < halfTime)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / halfTime);
            _t.localScale = Vector3.Lerp(_originScale, _originScale * punchScale, t);
            yield return null;
        }

        elapsed = 0f;

        // Volver a la escala original
        while (elapsed < halfTime)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / halfTime);
            _t.localScale = Vector3.Lerp(_originScale * punchScale, _originScale, t);
            yield return null;
        }

        _t.localScale = _originScale;
    }

    // ─── Helpers ────────────────────────────────────────────────

    private void StopActiveRoutine()
    {
        if (_activeRoutine != null)
        {
            StopCoroutine(_activeRoutine);
            _activeRoutine = null;
        }
    }
}