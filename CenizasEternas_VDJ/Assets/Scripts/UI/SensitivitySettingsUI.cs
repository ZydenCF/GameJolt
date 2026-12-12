using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Componente UI para controlar la sensibilidad de cámara.
/// Conecta un slider del panel de settings con el CameraController.
/// El valor se persiste en PlayerPrefs (clave CameraController.SENSITIVITY_PREF_KEY)
/// y se aplica como multiplicador sobre los valores base del CameraController.
///
/// SETUP:
/// 1. Colocar este componente en el SettingsPanel (o un hijo).
/// 2. Crear un slider en el panel y asignarlo en el inspector.
/// 3. Min/Max/WholeNumbers del slider se configuran automáticamente en OnEnable.
/// </summary>
public class SensitivitySettingsUI : MonoBehaviour
{
    [Header("Slider")]
    [SerializeField] private Slider sensitivitySlider;

    [Header("Rango del Multiplicador")]
    [Tooltip("Multiplicador mínimo de sensibilidad (1 = valor base del CameraController).")]
    [SerializeField] private float minMultiplier = 0.1f;

    [Tooltip("Multiplicador máximo de sensibilidad.")]
    [SerializeField] private float maxMultiplier = 3f;

    private void OnEnable()
    {
        if (sensitivitySlider == null)
            return;

        sensitivitySlider.minValue = minMultiplier;
        sensitivitySlider.maxValue = maxMultiplier;
        sensitivitySlider.wholeNumbers = false;

        LoadCurrentValue();
        sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
    }

    private void OnDisable()
    {
        if (sensitivitySlider != null)
        {
            sensitivitySlider.onValueChanged.RemoveListener(OnSensitivityChanged);
        }
    }

    /// <summary>
    /// Sincroniza el slider con el multiplicador guardado.
    /// Se llama en OnEnable para que cada vez que se abra el panel
    /// el slider refleje el estado real.
    /// </summary>
    public void LoadCurrentValue()
    {
        if (sensitivitySlider == null)
            return;

        float saved = PlayerPrefs.GetFloat(
            CameraController.SENSITIVITY_PREF_KEY,
            CameraController.DEFAULT_SENSITIVITY_MULTIPLIER);

        sensitivitySlider.SetValueWithoutNotify(Mathf.Clamp(saved, minMultiplier, maxMultiplier));
    }

    private void OnSensitivityChanged(float value)
    {
        // Persistir siempre, incluso si no hay cámara en escena (ej: menú principal).
        PlayerPrefs.SetFloat(CameraController.SENSITIVITY_PREF_KEY, value);

        CameraController cameraController = FindObjectOfType<CameraController>();
        if (cameraController != null)
        {
            cameraController.SetSensitivityMultiplier(value);
        }
    }
}
