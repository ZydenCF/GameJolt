using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public class PuzzleHeadArmable : MonoBehaviour
{
    [Header("Puzzle")]
    [SerializeField] private PuzzleCabezas puzzle;

    [Header("Daño")]
    [SerializeField] private string damageTag = "Damage";

    [Header("Cabeza principal")]
    [Tooltip("El mesh completo de la cabeza (Monolito-low). Se desactiva al explotar y se reactiva al resetear.")]
    [SerializeField] private GameObject headMesh;

    [Header("Spawn")]
    [SerializeField, Min(0.01f)] private float spawnDuration = 0.25f;
    [SerializeField] private AnimationCurve spawnCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);

    [Header("VFX (Opcional)")]
    [Tooltip("Prefab de partículas (ej: Crumble Rocks Sphere) que se instancia al romperse la cabeza.")]
    [SerializeField] private GameObject breakEffectPrefab;

    [Tooltip("Desplazamiento aplicado a la posición de spawn del VFX de rotura, relativo al centro de la cabeza.")]
    [SerializeField] private Vector3 breakEffectOffset = Vector3.zero;

    // ─── Referencias cacheadas ──────────────────────────────────

    private Transform _t;
    private Vector3 _initialScale = Vector3.one;
    private bool _destroyed;
    private Coroutine _spawnRoutine;

    private HeadFragment[] _fragments;
    private int _fragmentsReturning;

    // ─── Lifecycle ──────────────────────────────────────────────

    private void Awake()
    {
        _t = transform;
        _initialScale = _t.localScale;

        if (puzzle == null)
            puzzle = GetComponentInParent<PuzzleCabezas>();

        // Los fragmentos son hijos del root (Cabeza Clava Puzzle 2), no de Monolito-low.
        // Subimos al padre inmediato SOLO si no es PuzzleCabezas, para no cruzar
        // al root del puzzle y recoger fragmentos de otras cabezas.
        Transform parent = _t.parent;
        Transform searchRoot = (parent != null && parent.GetComponent<PuzzleCabezas>() == null)
            ? parent
            : _t;
        _fragments = searchRoot.GetComponentsInChildren<HeadFragment>(includeInactive: true);

        for (int i = 0; i < _fragments.Length; i++)
        {
            _fragments[i].Init(OnFragmentReturned);
        }
    }

    // ─── API pública ────────────────────────────────────────────

    public void BindPuzzle(PuzzleCabezas newPuzzle)
    {
        if (newPuzzle == null) return;
        puzzle = newPuzzle;
    }

    /// <summary>
    /// Ordena a todos los fragmentos activos que se hundan y desaparezcan.
    /// Llamado por PuzzleCabezas.OnSolved() después de un WaitForFixedUpdate,
    /// para que la física procese las fuerzas del Explode antes del sink.
    /// </summary>
    public void SinkFragments()
    {
        for (int i = 0; i < _fragments.Length; i++)
        {
            if (_fragments[i].gameObject.activeSelf)
                _fragments[i].Sink();
        }
    }

    public void ResetHead()
    {
        _destroyed = false;

        // Si hay fragmentos activos (explotados), iniciar retorno animado
        bool anyExploded = false;

        for (int i = 0; i < _fragments.Length; i++)
        {
            if (_fragments[i].gameObject.activeSelf)
            {
                anyExploded = true;
                break;
            }
        }

        if (anyExploded)
        {
            StartFragmentReturn();
        }
        else
        {
            // Primera vez o fragmentos ya desactivados: activar cabeza directamente
            ActivateHeadMesh();
        }
    }

    // ─── Detección del jugador ──────────────────────────────────

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.collider.CompareTag(damageTag))
        {
            HandleHit(collision.GetContact(0).point);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag(damageTag))
        {
            HandleHit(other.transform.position);
        }
    }

    // ─── Lógica de impacto ──────────────────────────────────────

    private void HandleHit(Vector3 impactPoint)
    {
        if (_destroyed) return;
        _destroyed = true;

        // Desactivar la cabeza principal
        if (headMesh != null)
            headMesh.SetActive(false);

        // Explotar fragmentos desde el centro de la cabeza
        Vector3 headCenter = _t.position;

        // VFX de rotura (ej: Crumble Rocks Sphere), en el centro de la cabeza.
        if (breakEffectPrefab != null)
            VfxUtility.SpawnAutoDestroyingEffect(breakEffectPrefab, headCenter + breakEffectOffset, breakEffectPrefab.transform.rotation);

        for (int i = 0; i < _fragments.Length; i++)
        {
            _fragments[i].Explode(headCenter);
        }

        if (puzzle != null)
            puzzle.NotifyHeadDestroyed(this);
    }

    // ─── Reset de fragmentos ─────────────────────────────────────

    private void StartFragmentReturn()
    {
        _fragmentsReturning = 0;

        for (int i = 0; i < _fragments.Length; i++)
        {
            if (_fragments[i].gameObject.activeSelf)
            {
                _fragmentsReturning++;
                _fragments[i].ReturnToOrigin();
            }
        }

        // Caso borde: ningún fragmento activo tras la verificación
        if (_fragmentsReturning == 0)
        {
            ActivateHeadMesh();
        }
    }

    /// <summary>
    /// Callback llamado por cada HeadFragment al terminar su animación de retorno.
    /// Cuando todos terminan, reactiva la cabeza principal.
    /// </summary>
    private void OnFragmentReturned()
    {
        _fragmentsReturning--;

        if (_fragmentsReturning <= 0)
        {
            ActivateHeadMesh();
        }
    }

    // ─── Activación de cabeza principal ─────────────────────────

    private void ActivateHeadMesh()
    {
        if (headMesh != null)
            headMesh.SetActive(true);

        PlaySpawnAnimation();
    }

    // ─── Animación de spawn ──────────────────────────────────────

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
            float u = Mathf.Clamp01(elapsed / duration);
            float k = spawnCurve != null ? spawnCurve.Evaluate(u) : u;
            _t.localScale = Vector3.LerpUnclamped(Vector3.zero, _initialScale, k);
            yield return null;
        }

        _t.localScale = _initialScale;
        _spawnRoutine = null;
    }
}