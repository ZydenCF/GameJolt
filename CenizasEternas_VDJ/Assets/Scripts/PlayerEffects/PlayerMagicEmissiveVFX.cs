using UnityEngine;

/// <summary>
/// Modula el emissive de un SkinnedMeshRenderer en función del porcentaje de magia
/// del jugador. La intensidad es proporcional al recurso:
///     magia 0%   → emissive 0 (apagado)
///     magia 100% → emissive maxIntensity (por defecto 5).
///
/// Vive separado de MagicSystem (lógica del recurso) y de los otros *VFX siguiendo
/// el mismo patrón que PlayerCombatVFX / PlayerDashVFX / PlayerGlideVFX.
///
/// SETUP EN INSPECTOR:
/// 1. Añadir este componente a un GameObject (puede ser el mismo del renderer o un padre).
/// 2. Asignar el SkinnedMeshRenderer objetivo en targetRenderer.
/// 3. Configurar el baseEmissionColor con el tono deseado (HDR).
/// 4. Dejar maxIntensity en 5 (o ajustar al rango de emissive deseado).
/// 5. Si solo se quieren afectar materiales específicos del renderer, llenar
///    materialIndices con los índices correspondientes; si está vacío, se aplica a todos.
/// </summary>
public class PlayerMagicEmissiveVFX : MonoBehaviour
{
    [Header("Renderer afectado")]
    [Tooltip("SkinnedMeshRenderer cuyo emissive se modula según la magia del jugador.")]
    [SerializeField] private SkinnedMeshRenderer targetRenderer;

    [Header("Configuración de Emissive")]
    [Tooltip("Color base del emissive. La intensidad se multiplica sobre este color. Soporta HDR.")]
    [ColorUsage(true, true)]
    [SerializeField] private Color baseEmissionColor = Color.white;

    [Tooltip("Intensidad máxima cuando la magia está al 100%. Con magia 0 el emissive llega a 0.")]
    [SerializeField] private float maxIntensity = 5f;

    [Tooltip("Índices de los materiales del renderer a afectar. Si está vacío, se aplica a todos los materiales.")]
    [SerializeField] private int[] materialIndices;

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private const string EmissionKeyword = "_EMISSION";

    private Material[] materialInstances;
    private MagicSystem magicSystem;

    private void Awake()
    {
        CacheMaterialInstances();
    }

    private void OnEnable()
    {
        TryBindMagicSystem();
    }

    private void Start()
    {
        // Reintento por si MagicSystem.Instance aún no estaba listo en OnEnable
        // (orden de ejecución de Awake entre componentes).
        if (magicSystem == null)
            TryBindMagicSystem();
    }

    private void OnDisable()
    {
        if (magicSystem != null)
        {
            magicSystem.OnMagicChanged -= HandleMagicChanged;
            magicSystem = null;
        }
    }

    // ─── Binding al MagicSystem ──────────────────────────────────

    private void TryBindMagicSystem()
    {
        if (magicSystem != null)
            return;

        magicSystem = MagicSystem.Instance;
        if (magicSystem == null)
            return;

        magicSystem.OnMagicChanged += HandleMagicChanged;

        // Sincronizar emissive con el estado actual de magia para evitar
        // un frame con el valor por defecto antes del primer cambio.
        ApplyEmission(magicSystem.MagicPercent);
    }

    // ─── Handlers ────────────────────────────────────────────────

    private void HandleMagicChanged(float current, float max)
    {
        if (max <= 0f)
            return;

        ApplyEmission(current / max);
    }

    // ─── Aplicación al material ──────────────────────────────────

    /// <summary>
    /// Aplica el color emissive final a todos los materiales cacheados.
    /// El color resultante es baseEmissionColor * (magicPercent * maxIntensity),
    /// lo que garantiza intensidad 0 cuando la magia es 0.
    /// </summary>
    private void ApplyEmission(float magicPercent)
    {
        if (materialInstances == null || materialInstances.Length == 0)
            return;

        float intensity = Mathf.Clamp01(magicPercent) * maxIntensity;
        Color finalColor = baseEmissionColor * intensity;

        for (int i = 0; i < materialInstances.Length; i++)
        {
            Material mat = materialInstances[i];
            if (mat == null)
                continue;

            mat.SetColor(EmissionColorId, finalColor);
        }
    }

    /// <summary>
    /// Cachea instancias de los materiales del renderer (.materials crea copias
    /// para no tocar los assets compartidos) y habilita el keyword de emission
    /// para que el shader respete los cambios de _EmissionColor en runtime.
    /// </summary>
    private void CacheMaterialInstances()
    {
        if (targetRenderer == null)
        {
            materialInstances = new Material[0];
            return;
        }

        Material[] all = targetRenderer.materials;

        if (materialIndices == null || materialIndices.Length == 0)
        {
            materialInstances = all;
        }
        else
        {
            materialInstances = new Material[materialIndices.Length];
            for (int i = 0; i < materialIndices.Length; i++)
            {
                int idx = materialIndices[i];
                if (idx >= 0 && idx < all.Length)
                    materialInstances[i] = all[idx];
            }
        }

        for (int i = 0; i < materialInstances.Length; i++)
        {
            Material mat = materialInstances[i];
            if (mat == null)
                continue;

            mat.EnableKeyword(EmissionKeyword);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
    }
}
