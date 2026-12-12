using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Puzzle tipo Simon Says: muestra una secuencia luminosa en plataformas
/// y el jugador debe repetirla en el orden correcto interactuando con cada una.
/// 
/// Flujo:
/// 1. El jugador interactúa con el PuzzleActivatorInteractable → llama a Init().
/// 2. Se genera una secuencia aleatoria y se muestra con pulsos de emisión (showcase).
/// 3. El jugador interactúa con las plataformas (SequencePlatformTrigger) en orden.
/// 4. Acierto total → Solve(). Error → Error() → ResetPuzzle().
/// 
/// Los efectos visuales usan _EmissionColor del material (HDR) con intensidades configurables.
/// Cada Renderer obtiene su propia instancia de material para evitar afectar sharedMaterial.
/// </summary>
[DisallowMultipleComponent]
public class SequenceMemoryPuzzle : PuzzleBase
{
    // ─── Configuración visual ─────────────────────────────────────

    [Header("Plataformas (renderers)")]
    [SerializeField] private List<Renderer> platformRenderers = new();

    [Header("Emission Intensity")]
    [SerializeField, Min(0f)] private float offIntensity = 0f;
    [SerializeField, Min(0f)] private float onIntensity = 5f;

    // ─── Configuración de secuencia ───────────────────────────────

    [Header("Secuencia")]
    [SerializeField, Min(1)] private int sequenceLength = 3;

    // ─── Configuración del showcase ───────────────────────────────

    [Header("Showcase (tipo Simon)")]
    [SerializeField, Min(0f)] private float preDelay = 0.35f;
    [SerializeField, Min(0f)] private float betweenStepsDelay = 0.15f;
    [SerializeField, Min(0.01f)] private float pulseUpDuration = 1.5f;
    [SerializeField, Min(0.01f)] private float pulseDownDuration = 1f;

    // ─── Referencias ──────────────────────────────────────────────

    [Header("Referencias")]
    [SerializeField] private PuzzleActivatorInteractable activator;

    // ─── Audio ────────────────────────────────────────────────────

    [Header("Audio (Opcional)")]
    [Tooltip("Un tono por paso de la secuencia (1º, 2º, 3º...). Suena en el showcase y al acertar el jugador. " +
             "Si la secuencia es más larga que la lista, los tonos se ciclan.")]
    [SerializeField] private List<AudioEventSO> stepTones = new();

    // ─── Shader property ──────────────────────────────────────────

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    // ─── Estado interno ───────────────────────────────────────────

    private readonly List<int> currentSequence = new();
    private readonly List<Material> materials = new();
    private readonly List<Color> baseEmissionColors = new();

    private int progressIndex;
    private bool isActive;
    private bool isShowcasing;

    /// <summary>Indica si el puzzle está esperando input del jugador.</summary>
    public bool IsActive => isActive;

    // ─── Inicialización ───────────────────────────────────────────

    protected override void Awake()
    {
        base.Awake();

        if (activator == null)
            activator = GetComponentInChildren<PuzzleActivatorInteractable>();

        CacheMaterialsAndEmissionBase();
        ApplyAllIntensities(offIntensity);

        isActive = false;
        isShowcasing = false;
    }

    // ─── Ciclo de vida del puzzle ─────────────────────────────────

    public override void Init()
    {
        if (IsSolved) return;

        StopAllCoroutines();
        progressIndex = 0;
        isActive = false;
        isShowcasing = true;

        BuildNewSequence();
        ApplyAllIntensities(offIntensity);

        if (activator != null)
            activator.SetEnabled(false);

        StartCoroutine(ShowcaseRoutine());
    }

    public override void ResetPuzzle()
    {
        StopAllCoroutines();

        isActive = false;
        isShowcasing = false;
        progressIndex = 0;

        if (activator != null)
            activator.InitDone = false;

        ApplyAllIntensities(offIntensity);

        // Reactivar el activador si el puzzle no está resuelto
        if (!IsSolved && activator != null)
            activator.SetEnabled(true);
    }

    // ─── Input de plataformas ─────────────────────────────────────

    /// <summary>
    /// Llamado por SequencePlatformTrigger cuando el jugador interactúa con una plataforma.
    /// Compara el índice con el esperado en la secuencia actual.
    /// </summary>
    public void HandlePlatformTriggered(int platformIndex)
    {
        if (!isActive || isShowcasing || IsSolved) return;
        if (platformIndex < 0 || platformIndex >= materials.Count) return;

        int expected = currentSequence[progressIndex];

        if (platformIndex == expected)
        {
            // Acierto: encender la plataforma, sonar el tono del paso y avanzar
            ApplyIntensity(platformIndex, onIntensity);
            PlayStepTone(progressIndex);
            progressIndex++;

            if (progressIndex >= currentSequence.Count)
            {
                isActive = false;
                Solve();
            }
        }
        else
        {
            // Fallo: ejecutar error
            isActive = false;
            Error();
        }
    }

    // ─── Hooks de PuzzleBase ──────────────────────────────────────

    protected override void OnSolved()
    {
        if (activator != null)
            activator.SetEnabled(false);

        // Animación final: encender todas las plataformas gradualmente
        StopAllCoroutines();
        StartCoroutine(AnimateAllToIntensityRoutine(onIntensity, pulseUpDuration));
    }

    protected override void OnErrored()
    {
        ResetPuzzle();
    }

    // ─── Sistema de emisión ───────────────────────────────────────

    /// <summary>
    /// Cachea las instancias de material y sus colores base de emisión normalizados.
    /// Cada Renderer obtiene su propia instancia (r.material) para evitar afectar sharedMaterial.
    /// </summary>
    private void CacheMaterialsAndEmissionBase()
    {
        materials.Clear();
        baseEmissionColors.Clear();

        foreach (Renderer r in platformRenderers)
        {
            if (r == null)
            {
                materials.Add(null);
                baseEmissionColors.Add(Color.black);
                continue;
            }

            // Instancia por renderer (evita afectar sharedMaterial global)
            Material mat = r.material;

            if (mat == null || !mat.HasProperty(EmissionColorId))
            {
                materials.Add(null);
                baseEmissionColors.Add(Color.black);
                continue;
            }

            // Asegurar que la emisión esté habilitada en el material
            mat.EnableKeyword("_EMISSION");

            Color baseEmission = mat.GetColor(EmissionColorId);

            // Normalizar a color base (0..1) preservando el tono.
            // Permite que la intensidad sea realmente escalable sin importar
            // si el material original venía con valores HDR altos.
            Color normalized = NormalizeEmission(baseEmission);

            materials.Add(mat);
            baseEmissionColors.Add(normalized);
        }
    }

    /// <summary>
    /// Normaliza un color HDR de emisión a un rango 0..1 preservando el tono.
    /// Si el color estaba completamente apagado, asume blanco como base neutra.
    /// </summary>
    private static Color NormalizeEmission(Color emissionColor)
    {
        float max = Mathf.Max(emissionColor.r, emissionColor.g, emissionColor.b);

        if (max <= 0.0001f)
            return Color.white;

        return emissionColor / max;
    }

    /// <summary>Aplica una intensidad de emisión a todas las plataformas.</summary>
    private void ApplyAllIntensities(float intensity)
    {
        for (int i = 0; i < materials.Count; i++)
            ApplyIntensity(i, intensity);
    }

    /// <summary>Aplica una intensidad de emisión a una plataforma específica.</summary>
    private void ApplyIntensity(int index, float intensity)
    {
        Material mat = materials[index];
        if (mat == null) return;

        Color baseColor = baseEmissionColors[index];
        mat.SetColor(EmissionColorId, baseColor * intensity);
    }

    // ─── Coroutines de animación ──────────────────────────────────

    /// <summary>Muestra la secuencia al jugador con pulsos de emisión.</summary>
    private IEnumerator ShowcaseRoutine()
    {
        ApplyAllIntensities(offIntensity);
        yield return new WaitForSeconds(preDelay);

        for (int i = 0; i < currentSequence.Count; i++)
        {
            int idx = currentSequence[i];
            PlayStepTone(i);
            yield return PulsePlatformRoutine(idx);
            yield return new WaitForSeconds(betweenStepsDelay);
        }

        // Showcase terminado → habilitar input del jugador
        progressIndex = 0;
        isShowcasing = false;
        isActive = true;
    }

    /// <summary>Pulso de encendido/apagado en una plataforma específica.</summary>
    private IEnumerator PulsePlatformRoutine(int index)
    {
        if (index < 0 || index >= materials.Count) yield break;
        if (materials[index] == null) yield break;

        yield return AnimateIntensityRoutine(index, offIntensity, onIntensity, pulseUpDuration);
        yield return AnimateIntensityRoutine(index, onIntensity, offIntensity, pulseDownDuration);

        // Asegurar estado final limpio
        ApplyIntensity(index, offIntensity);
    }

    /// <summary>Lerp de intensidad de emisión en una plataforma específica.</summary>
    private IEnumerator AnimateIntensityRoutine(int index, float from, float to, float duration)
    {
        if (duration <= 0f)
        {
            ApplyIntensity(index, to);
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float value = Mathf.Lerp(from, to, t);
            ApplyIntensity(index, value);
            yield return null;
        }

        ApplyIntensity(index, to);
    }

    /// <summary>Anima todas las plataformas hacia una intensidad objetivo (usado al resolver).</summary>
    private IEnumerator AnimateAllToIntensityRoutine(float targetIntensity, float duration)
    {
        if (duration <= 0f)
        {
            ApplyAllIntensities(targetIntensity);
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float intensity = Mathf.Lerp(offIntensity, targetIntensity, t);

            for (int i = 0; i < materials.Count; i++)
                ApplyIntensity(i, intensity);

            yield return null;
        }

        ApplyAllIntensities(targetIntensity);
    }

    // ─── Generación de secuencia ──────────────────────────────────

    /// <summary>
    /// Genera una secuencia aleatoria sin repetición usando Fisher-Yates parcial.
    /// La longitud se clampea al número de plataformas disponibles.
    /// </summary>
    private void BuildNewSequence()
    {
        currentSequence.Clear();

        int count = platformRenderers.Count;
        if (count <= 0) return;

        int length = Mathf.Clamp(sequenceLength, 1, count);

        // Bag shuffle parcial (solo sacamos 'length' elementos)
        List<int> bag = new(count);
        for (int i = 0; i < count; i++)
            bag.Add(i);

        for (int i = 0; i < length; i++)
        {
            int pickIndex = Random.Range(0, bag.Count);
            currentSequence.Add(bag[pickIndex]);
            bag.RemoveAt(pickIndex);
        }
    }

    // ─── Audio ────────────────────────────────────────────────────

    /// <summary>
    /// Reproduce el tono correspondiente a un paso de la secuencia (1º, 2º, 3º...).
    /// El sonido se posiciona en la plataforma de ese paso. Si hay menos tonos que
    /// pasos en la secuencia, los tonos se ciclan con módulo.
    /// </summary>
    private void PlayStepTone(int step)
    {
        if (stepTones.Count == 0 || step < 0) return;

        AudioEventSO tone = stepTones[step % stepTones.Count];
        if (tone == null) return;

        // Posicionar el tono en la plataforma de este paso (fallback: posición del puzzle).
        Vector3 position = transform.position;

        if (step < currentSequence.Count)
        {
            int platformIndex = currentSequence[step];
            if (platformIndex >= 0 && platformIndex < platformRenderers.Count
                && platformRenderers[platformIndex] != null)
            {
                position = platformRenderers[platformIndex].transform.position;
            }
        }

        tone.PlayAtPoint(position);
    }
}
