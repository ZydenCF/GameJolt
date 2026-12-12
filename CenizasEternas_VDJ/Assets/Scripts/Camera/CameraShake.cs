using UnityEngine;

/// <summary>
/// Componente de shake para la cámara. Se aplica como offset local
/// post-posicionamiento, sin interferir con la lógica de CameraController.
/// Usa Perlin Noise para movimiento orgánico sin saltos bruscos.
///
/// SETUP:
/// - Colocar en el mismo GameObject que CameraController.
/// - Llamar Shake(duration, magnitude) desde cualquier sistema.
/// </summary>
public class CameraShake : MonoBehaviour
{
    [Header("Configuración por defecto")]
    [Tooltip("Frecuencia del Perlin Noise. Más alto = vibración más rápida.")]
    [SerializeField] private float defaultFrequency = 25f;

    // ─── Estado interno ──────────────────────────────────────────

    private float shakeDuration;
    private float shakeMagnitude;
    private float shakeFrequency;
    private float shakeTimer;

    // Semilla random para que cada shake sea diferente
    private float seedX;
    private float seedY;

    // ─── Lifecycle ───────────────────────────────────────────────

    private void LateUpdate()
    {
        if (shakeTimer <= 0f)
            return;

        shakeTimer -= Time.unscaledDeltaTime;

        // Factor de decaimiento: el shake pierde intensidad conforme termina
        float decayFactor = shakeTimer / shakeDuration;

        // Perlin Noise para movimiento suave y orgánico
        float noiseTime = Time.unscaledTime * shakeFrequency;
        float offsetX = (Mathf.PerlinNoise(seedX + noiseTime, 0f) - 0.5f) * 2f;
        float offsetY = (Mathf.PerlinNoise(0f, seedY + noiseTime) - 0.5f) * 2f;

        Vector3 shakeOffset = new Vector3(offsetX, offsetY, 0f) * (shakeMagnitude * decayFactor);

        // Aplicar offset en espacio local de la cámara
        transform.localPosition += transform.TransformDirection(shakeOffset);

        // Limpiar al terminar
        if (shakeTimer <= 0f)
        {
            shakeTimer = 0f;
        }
    }

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Dispara un shake con duración y magnitud específicas.
    /// Si ya hay un shake activo, lo reemplaza solo si el nuevo es más intenso.
    /// </summary>
    /// <param name="duration">Duración en segundos del shake.</param>
    /// <param name="magnitude">Amplitud máxima del desplazamiento.</param>
    public void Shake(float duration, float magnitude)
    {
        Shake(duration, magnitude, defaultFrequency);
    }

    /// <summary>
    /// Dispara un shake con duración, magnitud y frecuencia específicas.
    /// Si ya hay un shake activo, lo reemplaza solo si el nuevo es más intenso.
    /// </summary>
    /// <param name="duration">Duración en segundos del shake.</param>
    /// <param name="magnitude">Amplitud máxima del desplazamiento.</param>
    /// <param name="frequency">Frecuencia del Perlin Noise.</param>
    public void Shake(float duration, float magnitude, float frequency)
    {
        // Si ya hay un shake más fuerte activo, no lo interrumpimos
        float remainingIntensity = shakeTimer > 0f ? shakeMagnitude * (shakeTimer / shakeDuration) : 0f;

        if (magnitude < remainingIntensity)
            return;

        shakeDuration = duration;
        shakeMagnitude = magnitude;
        shakeFrequency = frequency;
        shakeTimer = duration;

        // Semillas únicas para este shake
        seedX = Random.Range(0f, 1000f);
        seedY = Random.Range(0f, 1000f);
    }

    /// <summary>
    /// Detiene el shake inmediatamente.
    /// </summary>
    public void StopShake()
    {
        shakeTimer = 0f;
    }

    /// <summary>Indica si hay un shake activo.</summary>
    public bool IsShaking => shakeTimer > 0f;
}