using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Componente reutilizable que ejecuta la secuencia visual de muerte de un enemigo.
/// Ejecuta en paralelo:
/// - Un lanzamiento parabólico hacia atrás-arriba respecto a la dirección del golpe.
/// - Un lerp del shader property "_DissolveAmount" sobre todos los renderers/slots.
/// Al completar el dissolve, invoca el callback OnDissolveCompleted para que el dueño destruya el GameObject.
///
/// Este componente NO se encarga de:
/// - Detener la state machine (eso lo hace el dueño antes de llamar StartDeathSequence).
/// - Deshabilitar colliders (eso lo hace el dueño).
/// - Destruir el GameObject (eso lo hace el dueño al recibir el callback).
/// </summary>
public class EnemyDeathDissolve : MonoBehaviour
{
    // ─── Configuración del lanzamiento parabólico ───────────────────────
    [Header("Lanzamiento")]
    [Tooltip("Fuerza horizontal aplicada en la dirección opuesta al golpe.")]
    [SerializeField] private float launchHorizontalForce = 8f;

    [Tooltip("Fuerza vertical aplicada al iniciar el lanzamiento.")]
    [SerializeField] private float launchVerticalForce = 10f;

    [Tooltip("Gravedad aplicada durante el vuelo (debe ser negativa).")]
    [SerializeField] private float gravityWhileFlying = -20f;

    [Tooltip("Velocidad de rotación (tumble) del cuerpo durante el vuelo, en grados por segundo.")]
    [SerializeField] private float tumbleSpeed = 360f;

    [Tooltip("Duración total del lanzamiento. Tras este tiempo, el enemigo deja de moverse pero el dissolve continúa.")]
    [SerializeField] private float launchDuration = 0.8f;

    // ─── Configuración del dissolve ─────────────────────────────────────
    [Header("Dissolve")]
    [Tooltip("Renderers afectados por el dissolve. Se aplicará a todos sus slots de material.")]
    [SerializeField] private Renderer[] renderers;

    [Tooltip("Duración total del lerp del _DissolveAmount de 0 a 1.")]
    [SerializeField] private float dissolveDuration = 1.5f;

    // ─── Hash del shader property ───────────────────────────────────────
    private static readonly int DissolveAmountId = Shader.PropertyToID("_DissolveAmount");

    // ─── Estado interno ─────────────────────────────────────────────────
    private MaterialPropertyBlock propertyBlock;
    private bool isRunning;

    // ─── Eventos ────────────────────────────────────────────────────────
    /// <summary>
    /// Se dispara cuando el dissolve termina (no cuando termina el lanzamiento).
    /// El suscriptor es responsable de destruir el GameObject.
    /// </summary>
    public event Action OnDissolveCompleted;

    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();
    }

    /// <summary>
    /// Inicia la secuencia de muerte. Si ya está en ejecución, ignora la llamada.
    /// </summary>
    /// <param name="hitDirection">Dirección del golpe que mató al enemigo. Se usará el opuesto + componente vertical para el lanzamiento. Si es Vector3.zero, se usa -transform.forward como fallback.</param>
    public void StartDeathSequence(Vector3 hitDirection)
    {
        if (isRunning)
            return;

        isRunning = true;

        // Calcular dirección de lanzamiento: opuesta al golpe, con fallback si no hay dirección válida
        Vector3 launchDirection = ResolveLaunchDirection(hitDirection);

        // Iniciar ambas corutinas en paralelo
        StartCoroutine(LaunchRoutine(launchDirection));
        StartCoroutine(DissolveRoutine());
    }

    /// <summary>
    /// Calcula la dirección horizontal del lanzamiento.
    /// Si la dirección del golpe es válida, retorna su opuesto normalizado en plano XZ.
    /// Si no, retorna -transform.forward (sale hacia atrás de donde miraba).
    /// </summary>
    private Vector3 ResolveLaunchDirection(Vector3 hitDirection)
    {
        Vector3 horizontalHit = new Vector3(hitDirection.x, 0f, hitDirection.z);

        if (horizontalHit.sqrMagnitude < 0.01f)
            return -transform.forward;

        return -horizontalHit.normalized;
    }

    // ═══════════════════════════════════════════════════════════════════
    // CORUTINA: LANZAMIENTO PARABÓLICO
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Mueve el transform en una trayectoria parabólica simulada manualmente,
    /// aplicando velocidad inicial y gravedad. También aplica rotación tipo "tumble".
    /// </summary>
    private IEnumerator LaunchRoutine(Vector3 launchDirection)
    {
        // Velocidad inicial: combinación de impulso horizontal y vertical
        Vector3 velocity = launchDirection * launchHorizontalForce + Vector3.up * launchVerticalForce;

        // Eje de rotación: perpendicular a la dirección de lanzamiento (eje X local proyectado al mundo)
        // Esto hace que el cuerpo gire "hacia atrás" al volar, como si fuera empujado de cabeza
        Vector3 tumbleAxis = Vector3.Cross(Vector3.up, launchDirection).normalized;

        // Fallback si la dirección de lanzamiento fuera vertical (poco probable pero seguro)
        if (tumbleAxis.sqrMagnitude < 0.01f)
            tumbleAxis = transform.right;

        float elapsed = 0f;

        while (elapsed < launchDuration)
        {
            float dt = Time.deltaTime;

            // Aplicar gravedad a la velocidad
            velocity.y += gravityWhileFlying * dt;

            // Mover transform
            transform.position += velocity * dt;

            // Aplicar rotación tipo tumble
            transform.Rotate(tumbleAxis, tumbleSpeed * dt, Space.World);

            elapsed += dt;
            yield return null;
        }
    }

    // ═══════════════════════════════════════════════════════════════════
    // CORUTINA: DISSOLVE
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Lerpea el _DissolveAmount de 0 a 1 sobre todos los slots de material
    /// de todos los renderers configurados, usando MaterialPropertyBlock (zero allocations).
    /// </summary>
    private IEnumerator DissolveRoutine()
    {
        if (renderers == null || renderers.Length == 0)
        {
            Debug.LogWarning($"[EnemyDeathDissolve:{name}] No hay renderers asignados. El dissolve no se aplicará.");
            OnDissolveCompleted?.Invoke();
            yield break;
        }

        float elapsed = 0f;

        while (elapsed < dissolveDuration)
        {
            float t = elapsed / dissolveDuration;
            ApplyDissolveAmount(t);

            elapsed += Time.deltaTime;
            yield return null;
        }

        // Asegurar que termine exactamente en 1
        ApplyDissolveAmount(1f);

        OnDissolveCompleted?.Invoke();
    }

    /// <summary>
    /// Aplica el valor de dissolve a todos los slots de material de todos los renderers
    /// mediante MaterialPropertyBlock. No genera allocations ni instancia materiales.
    /// </summary>
    private void ApplyDissolveAmount(float amount)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];

            if (renderer == null)
                continue;

            // Iterar cada slot de material del renderer (sharedMaterials no aloca cuando solo se lee la cuenta vía sharedMaterials.Length una vez, pero para evitarlo del todo cacheamos)
            int materialCount = renderer.sharedMaterials.Length;

            for (int slot = 0; slot < materialCount; slot++)
            {
                // GetPropertyBlock con índice lee el block actual del slot (no aloca)
                renderer.GetPropertyBlock(propertyBlock, slot);
                propertyBlock.SetFloat(DissolveAmountId, amount);
                renderer.SetPropertyBlock(propertyBlock, slot);
            }
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// Helper para auto-rellenar los renderers desde el editor con un clic derecho en el componente.
    /// </summary>
    [ContextMenu("Auto-asignar Renderers (hijos)")]
    private void AutoAssignRenderers()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}