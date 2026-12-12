using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Feedback de pantalla al recibir daño: destella una viñeta roja en los bordes
/// de la cámara (el típico "flash de hit" de los juegos de acción).
///
/// Se apoya en el post-processing de URP. Crea en runtime su propio Volume global
/// con un override de Vignette, así no hace falta montar perfiles a mano en el editor.
///
/// En reposo el Volume tiene weight = 0, por lo que NO interfiere con otras viñetas
/// artísticas que ya existan en la escena. Solo "sube" durante el destello de daño.
///
/// Requiere que el componente Volume del renderer/cámara tenga Post Processing activado.
/// Engancha con <see cref="PlayerHealth.OnDamaged"/>, que solo se dispara cuando el daño
/// realmente entra (después del chequeo de i-frames).
/// </summary>
public class DamageVignette : MonoBehaviour
{
    [Header("Referencias")]
    [Tooltip("PlayerHealth a vigilar. Si se deja vacío, se busca en este GameObject.")]
    [SerializeField] private PlayerHealth playerHealth;

    [Header("Aspecto de la viñeta")]
    [Tooltip("Color del destello de daño.")]
    [SerializeField] private Color vignetteColor = new Color(0.7f, 0f, 0f, 1f);

    [Tooltip("Intensidad de la viñeta en su punto máximo (0 = nada, 1 = bordes totalmente cubiertos).")]
    [Range(0f, 1f)]
    [SerializeField] private float vignetteIntensity = 0.55f;

    [Tooltip("Suavidad del degradado de la viñeta.")]
    [Range(0.01f, 1f)]
    [SerializeField] private float vignetteSmoothness = 0.35f;

    [Header("Animación del destello")]
    [Tooltip("Peso máximo de la mezcla durante el destello (1 = efecto completo).")]
    [Range(0f, 1f)]
    [SerializeField] private float peakWeight = 1f;

    [Tooltip("Tiempo de aparición hasta el pico (segundos). 0 = instantáneo.")]
    [SerializeField] private float fadeInDuration = 0.04f;

    [Tooltip("Tiempo que se mantiene el pico antes de desvanecerse (segundos).")]
    [SerializeField] private float holdDuration = 0.05f;

    [Tooltip("Tiempo de desvanecimiento del pico a cero (segundos).")]
    [SerializeField] private float fadeOutDuration = 0.4f;

    [Header("Avanzado")]
    [Tooltip("Prioridad del Volume. Alta para que el destello mande sobre otras viñetas.")]
    [SerializeField] private int volumePriority = 100;

    [Tooltip("Layer del GameObject del Volume. DEBE estar incluida en el 'Volume Layer Mask' " +
             "de la cámara. En este proyecto la cámara solo mira la layer Default (0), y el jugador " +
             "está en otra layer, por eso el Volume se crea en su propio objeto en esta layer.")]
    [SerializeField] private int volumeLayer = 0; // 0 = Default

    private GameObject volumeHost;
    private Volume damageVolume;
    private VolumeProfile damageProfile;
    private Vignette vignette;
    private Coroutine flashRoutine;

    private void Awake()
    {
        if (playerHealth == null)
            playerHealth = GetComponent<PlayerHealth>();

        CreateVolume();
    }

    private void OnEnable()
    {
        if (playerHealth != null)
            playerHealth.OnDamaged += HandleDamaged;
        else
            Debug.LogWarning($"[{nameof(DamageVignette)}] No se encontró PlayerHealth; la viñeta de daño no se activará.", this);
    }

    private void OnDisable()
    {
        if (playerHealth != null)
            playerHealth.OnDamaged -= HandleDamaged;

        if (flashRoutine != null)
        {
            StopCoroutine(flashRoutine);
            flashRoutine = null;
        }

        if (damageVolume != null)
            damageVolume.weight = 0f;
    }

    private void OnDestroy()
    {
        // El perfil se crea en runtime: hay que destruirlo a mano para evitar leaks.
        if (damageProfile != null)
        {
            if (vignette != null)
                Destroy(vignette);

            Destroy(damageProfile);
        }

        // El GameObject del Volume normalmente muere con el jugador (es su hijo),
        // pero lo destruimos por si se elimina solo este componente.
        if (volumeHost != null)
            Destroy(volumeHost);
    }

    /// <summary>
    /// Crea el Volume global y su override de Vignette en runtime.
    /// </summary>
    private void CreateVolume()
    {
        damageProfile = ScriptableObject.CreateInstance<VolumeProfile>();

        vignette = damageProfile.Add<Vignette>(overrides: true);
        vignette.color.Override(vignetteColor);
        vignette.intensity.Override(vignetteIntensity);
        vignette.smoothness.Override(vignetteSmoothness);

        // El Volume debe vivir en una layer incluida en el Volume Layer Mask de la cámara.
        // El jugador suele estar en otra layer (ej: Player), así que creamos un GameObject
        // dedicado en la layer correcta (Default por defecto) para que la cámara sí lo aplique.
        volumeHost = new GameObject("DamageVignette Volume");
        volumeHost.layer = volumeLayer;
        volumeHost.transform.SetParent(transform, false);

        damageVolume = volumeHost.AddComponent<Volume>();
        damageVolume.isGlobal = true;
        damageVolume.priority = volumePriority;
        damageVolume.weight = 0f; // En reposo no contribuye nada.
        damageVolume.profile = damageProfile;
    }

    private void HandleDamaged(DamageInfo damageInfo)
    {
        Flash();
    }

    /// <summary>
    /// Dispara el destello de viñeta roja. Reinicia el destello si ya había uno en curso.
    /// </summary>
    public void Flash()
    {
        if (damageVolume == null)
            return;

        if (flashRoutine != null)
            StopCoroutine(flashRoutine);

        flashRoutine = StartCoroutine(FlashRoutine());
    }

    private IEnumerator FlashRoutine()
    {
        // Aparición rápida hacia el pico (usamos tiempo no escalado para que
        // funcione aunque el juego esté en pausa, ej. al morir).
        float t = 0f;
        while (t < fadeInDuration)
        {
            t += Time.unscaledDeltaTime;
            damageVolume.weight = Mathf.Lerp(0f, peakWeight, t / fadeInDuration);
            yield return null;
        }
        damageVolume.weight = peakWeight;

        if (holdDuration > 0f)
            yield return new WaitForSecondsRealtime(holdDuration);

        // Desvanecimiento suave hasta cero.
        t = 0f;
        while (t < fadeOutDuration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / fadeOutDuration);
            damageVolume.weight = Mathf.Lerp(peakWeight, 0f, k);
            yield return null;
        }

        damageVolume.weight = 0f;
        flashRoutine = null;
    }
}
