using System.Collections;
using UnityEngine;

/// <summary>
/// Bola lanzable para puzzles. Implementa IGrabbable para integración directa
/// con TelekinesisSystem. Notifica a cualquier puzzle que implemente IBallConsumer
/// cuando se consume (impacto o expiración de tiempo de vida).
///
/// Ciclo de vida:
/// 1. SpawnAt() → aparece en punto de respawn, kinematic, con animación de escala.
/// 2. El jugador la agarra con telekinesis → OnGrab().
/// 3. El jugador la lanza → OnThrow() → se activa el timer de vida.
/// 4. Impacta algo (o expira el timer) → Consume() → notifica al puzzle.
///
/// SETUP:
/// 1. Requiere Rigidbody y Collider.
/// 2. Debe estar en layer "Grabbable" para detección por TelekinesisSystem.
/// 3. El puzzle asigna la referencia vía BindPuzzle().
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class PuzzleBall : MonoBehaviour, IGrabbable
{
    // ─── Configuración ──────────────────────────────────────────

    [Header("Vida")]
    [SerializeField, Min(0.1f)] private float lifeTimeSeconds = 5f;

    [Header("Lanzamiento")]
    [Tooltip("Multiplicador de fuerza de lanzamiento específico para esta bola.")]
    [SerializeField] private float throwForceMultiplier = 1f;

    [Tooltip("Si está activo, la bola rota hacia la dirección de lanzamiento.")]
    [SerializeField] private bool rotateOnThrow = true;

    [Header("Spawn")]
    [SerializeField, Min(0.01f)] private float spawnDuration = 0.25f;
    [SerializeField] private AnimationCurve spawnCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);

    [Header("Colisiones")]
    [Tooltip("Tag del jugador que NO consumirá la bola al colisionar.")]
    [SerializeField] private string playerTag = "Player";

    [Header("VFX (Opcional)")]
    [Tooltip("Prefab de VFX con varios ParticleSystem hijos (ej: VFX Explo), instanciado en la posición de la bola al consumirse (impacto, drop, o expiración de vida).")]
    [SerializeField] private GameObject explosionEffectPrefab;

    // ─── Estado interno ─────────────────────────────────────────

    private Transform _t;
    private Rigidbody _rb;
    // Cacheamos TODOS los colliders en la jerarquía (root + hijos) para soportar
    // prefabs con compound colliders o con el collider colgando del mesh hijo.
    private Collider[] _colliders;
    private Vector3 _initialScale = Vector3.one;

    private IBallConsumer _consumer;
    private bool _isGrabbed;
    private bool _hasLaunched;
    private bool _consumed;
    private float _deathTime;
    private Coroutine _spawnRoutine;

    // ─── IGrabbable ─────────────────────────────────────────────

    public bool IsGrabbed => _isGrabbed;
    public Transform Transform => _t;
    public Rigidbody Rigidbody => _rb;
    public Vector3 OriginalScale => _initialScale;

    // ─── Unity Lifecycle ────────────────────────────────────────

    private void Awake()
    {
        _t = transform;
        _initialScale = _t.localScale;
        _rb = GetComponent<Rigidbody>();
        // includeInactive: true por si algún collider está en un hijo desactivado al boot
        _colliders = GetComponentsInChildren<Collider>(includeInactive: true);
    }

    /// <summary>
    /// Habilita/deshabilita TODOS los colliders del prefab de una sola pasada.
    /// Centraliza el toggle para los distintos estados (spawn, grab, throw, drop).
    /// </summary>
    private void SetCollidersEnabled(bool isEnabled)
    {
        if (_colliders == null) return;

        for (int i = 0; i < _colliders.Length; i++)
        {
            if (_colliders[i] != null)
                _colliders[i].enabled = isEnabled;
        }
    }

    private void Update()
    {
        if (_consumed) return;
        if (!_hasLaunched) return;

        // Tiempo de vida post-lanzamiento
        if (Time.time >= _deathTime)
        {
            Consume();
        }
    }

    // ─── API pública para el puzzle ─────────────────────────────

    /// <summary>
    /// Vincula esta bola a un puzzle que consume bolas.
    /// </summary>
    public void BindPuzzle(IBallConsumer consumer)
    {
        if (consumer == null) return;
        _consumer = consumer;
    }

    /// <summary>
    /// Configura el tiempo de vida post-lanzamiento desde el puzzle.
    /// </summary>
    public void ConfigureLifetime(float lifeTime)
    {
        lifeTimeSeconds = Mathf.Max(0.1f, lifeTime);
    }

    /// <summary>
    /// Respawnea la bola en un punto dado, con animación de escala.
    /// La bola queda kinematic esperando ser agarrada por telekinesis.
    /// </summary>
    public void SpawnAt(Transform respawnPoint)
    {
        if (respawnPoint == null) return;

        gameObject.SetActive(true);

        _consumed = false;
        _isGrabbed = false;
        _hasLaunched = false;
        _deathTime = 0f;

        if (_rb != null)
        {
            _rb.isKinematic = true;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
        }

        // Desactivar colisión mientras está en spawn (evitar colisiones falsas)
        SetCollidersEnabled(false);

        _t.position = respawnPoint.position;
        _t.rotation = respawnPoint.rotation;

        PlaySpawnAnimation();
    }

    /// <summary>
    /// Desactiva la bola inmediatamente sin notificar al puzzle.
    /// Usado por el puzzle al resolver o limpiar.
    /// </summary>
    public void DisableImmediate()
    {
        _consumed = true;
        _isGrabbed = false;
        _hasLaunched = false;
        gameObject.SetActive(false);
    }

    // ─── IGrabbable — Callbacks de TelekinesisSystem ────────────

    /// <summary>
    /// Llamado por TelekinesisSystem al agarrar la bola.
    /// Desactiva física para que el sistema posicione la bola en el hold point.
    /// </summary>
    public void OnGrab()
    {
        _isGrabbed = true;

        if (_rb != null)
        {
            _rb.isKinematic = true;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
        }

        // Desactivar colisión para evitar empujar al jugador durante hold
        SetCollidersEnabled(false);
    }

    /// <summary>
    /// Llamado por TelekinesisSystem al lanzar la bola.
    /// Reactiva física, aplica fuerza, e inicia el timer de vida.
    /// </summary>
    public void OnThrow(Vector3 direction, float force)
    {
        _isGrabbed = false;
        _hasLaunched = true;
        _deathTime = Time.time + lifeTimeSeconds;

        // Reactivar física
        if (_rb != null)
            _rb.isKinematic = false;

        // Reactivar colisión
        SetCollidersEnabled(true);

        // Rotar hacia la dirección de lanzamiento
        if (rotateOnThrow && direction.sqrMagnitude > 0.01f)
            _t.rotation = Quaternion.LookRotation(direction);

        // Aplicar fuerza de lanzamiento
        if (_rb != null)
        {
            float finalForce = force * throwForceMultiplier;
            _rb.AddForce(direction * finalForce, ForceMode.Impulse);
        }
    }

    /// <summary>
    /// Llamado por TelekinesisSystem al soltar la bola sin lanzar
    /// (por falta de magia o salir del modo apuntado).
    /// Se consume inmediatamente — una bola dropeada se pierde.
    /// </summary>
    public void OnDrop()
    {
        _isGrabbed = false;

        // Reactivar física para que caiga
        if (_rb != null)
            _rb.isKinematic = false;

        SetCollidersEnabled(true);

        // Una bola dropeada se considera consumida (recurso perdido)
        Consume();
    }

    // ─── Detección de colisiones post-lanzamiento ───────────────

    private void OnCollisionEnter(Collision collision)
    {
        if (_consumed) return;
        if (!_hasLaunched) return;

        // No consumir si choca con el jugador
        if (!string.IsNullOrEmpty(playerTag) && collision.collider.CompareTag(playerTag))
            return;

        Consume();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_consumed) return;
        if (!_hasLaunched) return;

        // No consumir si choca con el jugador
        if (!string.IsNullOrEmpty(playerTag) && other.CompareTag(playerTag))
            return;

        Consume();
    }

    // ─── Consumo ────────────────────────────────────────────────

    private void Consume()
    {
        if (_consumed) return;
        _consumed = true;

        PlayExplosionEffect();

        gameObject.SetActive(false);

        _consumer?.NotifyBallConsumed(this);
    }

    /// <summary>
    /// Instancia el VFX de explosión (ej: VFX Explo) en la posición actual de
    /// la bola, justo antes de desactivarla. Reproduce todos sus ParticleSystem
    /// hijos vía VfxUtility.SpawnAutoDestroyingMultiEffect.
    /// </summary>
    private void PlayExplosionEffect()
    {
        if (explosionEffectPrefab == null)
            return;

        VfxUtility.SpawnAutoDestroyingMultiEffect(explosionEffectPrefab, _t.position, explosionEffectPrefab.transform.rotation);
    }

    // ─── Animación de Spawn ─────────────────────────────────────

    private void PlaySpawnAnimation()
    {
        if (_spawnRoutine != null) StopCoroutine(_spawnRoutine);
        _spawnRoutine = StartCoroutine(SpawnRoutine());
    }

    private IEnumerator SpawnRoutine()
    {
        if (_t == null) yield break;

        float duration = Mathf.Max(0.01f, spawnDuration);
        float elapsed = 0f;

        _t.localScale = Vector3.zero;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / duration);
            float curved = spawnCurve != null ? spawnCurve.Evaluate(normalized) : normalized;
            _t.localScale = Vector3.LerpUnclamped(Vector3.zero, _initialScale, curved);
            yield return null;
        }

        _t.localScale = _initialScale;

        // Activar colisión al terminar la animación de spawn (lista para ser agarrada)
        SetCollidersEnabled(true);
    }
}