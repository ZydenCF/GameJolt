using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Componente UI para controlar los volúmenes de audio.
/// Conecta sliders del panel de settings con el AudioManager.
/// Los valores se persisten automáticamente en PlayerPrefs a través del AudioManager.
/// 
/// SETUP:
/// 1. Colocar este componente en el SettingsPanel (o un hijo).
/// 2. Crear 4 sliders en el panel (Master, Music, SFX, UI).
/// 3. Configurar cada slider: Min Value = 0, Max Value = 1, Whole Numbers = false.
/// 4. Asignar los sliders en el inspector de este componente.
/// </summary>
public class AudioSettingsUI : MonoBehaviour
{
    public static AudioSettingsUI Instance;

    [Header("Sliders")]
    [SerializeField] private Slider masterSlider;
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private Slider uiSlider;

    private void Awake()
    {
        Instance = this;
    }

    private void OnEnable()
    {
        LoadCurrentValues();
        SubscribeSliders();
    }

    private void OnDisable()
    {
        UnsubscribeSliders();
    }

    // ─── Inicialización ──────────────────────────────────────────

    /// <summary>
    /// Sincroniza los sliders con los valores actuales del AudioManager.
    /// Se llama en OnEnable para que cada vez que se abra el panel
    /// los sliders reflejen el estado real.
    /// </summary>
    public void LoadCurrentValues()
    {
        if (AudioManager.Instance == null)
            return;

        SetSliderWithoutNotify(masterSlider, AudioManager.Instance.MasterVolume);
        SetSliderWithoutNotify(musicSlider, AudioManager.Instance.MusicVolume);
        SetSliderWithoutNotify(sfxSlider, AudioManager.Instance.SFXVolume);
        SetSliderWithoutNotify(uiSlider, AudioManager.Instance.UIVolume);
    }

    /// <summary>
    /// Asigna el valor al slider sin disparar el evento onValueChanged.
    /// Evita un ciclo de llamadas al cargar los valores iniciales.
    /// </summary>
    private void SetSliderWithoutNotify(Slider slider, float value)
    {
        if (slider != null)
        {
            slider.SetValueWithoutNotify(value);
        }
    }

    // ─── Suscripciones ───────────────────────────────────────────

    private void SubscribeSliders()
    {
        if (masterSlider != null) masterSlider.onValueChanged.AddListener(OnMasterChanged);
        if (musicSlider != null) musicSlider.onValueChanged.AddListener(OnMusicChanged);
        if (sfxSlider != null) sfxSlider.onValueChanged.AddListener(OnSFXChanged);
        if (uiSlider != null) uiSlider.onValueChanged.AddListener(OnUIChanged);
    }

    private void UnsubscribeSliders()
    {
        if (masterSlider != null) masterSlider.onValueChanged.RemoveListener(OnMasterChanged);
        if (musicSlider != null) musicSlider.onValueChanged.RemoveListener(OnMusicChanged);
        if (sfxSlider != null) sfxSlider.onValueChanged.RemoveListener(OnSFXChanged);
        if (uiSlider != null) uiSlider.onValueChanged.RemoveListener(OnUIChanged);
    }

    // ─── Handlers de sliders ─────────────────────────────────────

    private void OnMasterChanged(float value)
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.SetMasterVolume(value);
        }
    }

    private void OnMusicChanged(float value)
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.SetMusicVolume(value);
        }
    }

    private void OnSFXChanged(float value)
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.SetSFXVolume(value);
        }
    }

    private void OnUIChanged(float value)
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.SetUIVolume(value);
        }
    }
}