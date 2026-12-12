using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Componente UI para controlar los ajustes de vídeo.
/// Conecta un Toggle de "modo ventana" y un TMP_Dropdown de resolución
/// del panel de settings con la configuración de pantalla del juego.
/// Los valores se persisten en PlayerPrefs y se aplican vía Screen.SetResolution.
///
/// Comportamiento del Toggle:
///   • Marcado (isOn = true)  → Modo ventana (FullScreenMode.Windowed).
///   • Desmarcado (isOn = false) → Pantalla completa exclusiva (FullScreenMode.ExclusiveFullScreen).
///
/// Resoluciones (16:9, de menor a mayor calidad):
///   1600x900 (X-1) · 1920x1080 (X) · 2560x1440 (X+1)
/// Se filtran automáticamente las que superen la resolución del monitor del jugador,
/// para que la ventana nunca sea más grande que la pantalla.
///
/// SETUP:
/// 1. Colocar este componente en el SettingsPanel (menú y pausa).
/// 2. Crear en el panel:
///      • Un Toggle  → asignarlo en "Windowed Toggle".
///      • Un Dropdown - TextMeshPro → asignarlo en "Resolution Dropdown".
///    (Las opciones del dropdown se generan por código; no hace falta rellenarlas a mano.)
/// 3. La selección por defecto del dropdown y el toggle se sincronizan con el estado real
///    en OnEnable, así que al abrir el panel siempre reflejan la configuración actual.
/// </summary>
public class VideoSettingsUI : MonoBehaviour
{
    // ─── Claves de PlayerPrefs ───────────────────────────────────
    public const string WINDOWED_PREF_KEY = "VideoSettings_Windowed";
    public const string RES_WIDTH_PREF_KEY = "VideoSettings_ResWidth";
    public const string RES_HEIGHT_PREF_KEY = "VideoSettings_ResHeight";

    // ─── Catálogo fijo de resoluciones 16:9 (de menor a mayor) ───
    private static readonly Vector2Int[] Resolutions16x9 =
    {
        new Vector2Int(1600, 900),   // X-1
        new Vector2Int(1920, 1080),  // X  (base)
        new Vector2Int(2560, 1440),  // X+1
    };

    [Header("Controles UI")]
    [Tooltip("Toggle de modo ventana. Marcado = ventana, desmarcado = pantalla completa.")]
    [SerializeField] private Toggle windowedToggle;

    [Tooltip("Dropdown (TextMeshPro) de resolución. Sus opciones se generan por código.")]
    [SerializeField] private TMP_Dropdown resolutionDropdown;

    // Resoluciones realmente mostradas tras filtrar por el monitor.
    private readonly List<Vector2Int> availableResolutions = new List<Vector2Int>();

    private void OnEnable()
    {
        BuildResolutionDropdown();
        LoadCurrentValues();
        Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    // ─── Aplicación al arrancar el juego ─────────────────────────

    /// <summary>
    /// Aplica la configuración de vídeo guardada al iniciar el juego, antes de cargar
    /// la primera escena. Si el jugador nunca ha tocado los ajustes, se respeta la
    /// configuración por defecto del build (no se fuerza ninguna resolución).
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplySavedSettingsOnLaunch()
    {
        // Primera ejecución sin preferencias: no tocar la configuración del build.
        if (!PlayerPrefs.HasKey(WINDOWED_PREF_KEY) && !PlayerPrefs.HasKey(RES_WIDTH_PREF_KEY))
            return;

        bool windowed = PlayerPrefs.GetInt(WINDOWED_PREF_KEY, 0) == 1;
        Vector2Int res = GetSavedResolution();
        ApplySettings(res.x, res.y, windowed);
    }

    // ─── Construcción del dropdown ───────────────────────────────

    /// <summary>
    /// Rellena el dropdown con las resoluciones 16:9 que caben en el monitor.
    /// Garantiza al menos una opción aunque el monitor sea menor que la más pequeña.
    /// </summary>
    private void BuildResolutionDropdown()
    {
        if (resolutionDropdown == null)
            return;

        availableResolutions.Clear();

        Vector2Int monitorMax = GetMonitorMaxResolution();

        foreach (Vector2Int res in Resolutions16x9)
        {
            if (res.x <= monitorMax.x && res.y <= monitorMax.y)
                availableResolutions.Add(res);
        }

        // Salvaguarda: nunca dejar el dropdown vacío (monitores < 1600x900).
        if (availableResolutions.Count == 0)
            availableResolutions.Add(Resolutions16x9[0]);

        List<string> labels = new List<string>(availableResolutions.Count);
        foreach (Vector2Int res in availableResolutions)
            labels.Add($"{res.x} x {res.y}");

        resolutionDropdown.ClearOptions();
        resolutionDropdown.AddOptions(labels);
    }

    // ─── Inicialización de valores ───────────────────────────────

    /// <summary>
    /// Sincroniza el toggle y el dropdown con el estado real / la configuración guardada.
    /// Se llama en OnEnable para que el panel refleje siempre el estado actual.
    /// </summary>
    public void LoadCurrentValues()
    {
        if (windowedToggle != null)
        {
            bool windowed;
            if (PlayerPrefs.HasKey(WINDOWED_PREF_KEY))
                windowed = PlayerPrefs.GetInt(WINDOWED_PREF_KEY) == 1;
            else
                windowed = Screen.fullScreenMode == FullScreenMode.Windowed; // estado real

            windowedToggle.SetIsOnWithoutNotify(windowed);
        }

        if (resolutionDropdown != null)
        {
            int index = FindClosestResolutionIndex(GetSavedResolution());
            resolutionDropdown.SetValueWithoutNotify(index);
            resolutionDropdown.RefreshShownValue();
        }
    }

    // ─── Suscripciones ───────────────────────────────────────────

    private void Subscribe()
    {
        if (windowedToggle != null)
            windowedToggle.onValueChanged.AddListener(OnWindowedChanged);

        if (resolutionDropdown != null)
            resolutionDropdown.onValueChanged.AddListener(OnResolutionChanged);
    }

    private void Unsubscribe()
    {
        if (windowedToggle != null)
            windowedToggle.onValueChanged.RemoveListener(OnWindowedChanged);

        if (resolutionDropdown != null)
            resolutionDropdown.onValueChanged.RemoveListener(OnResolutionChanged);
    }

    // ─── Handlers ────────────────────────────────────────────────

    private void OnWindowedChanged(bool windowed)
    {
        PlayerPrefs.SetInt(WINDOWED_PREF_KEY, windowed ? 1 : 0);
        ApplyCurrentSelection();
    }

    private void OnResolutionChanged(int index)
    {
        if (index < 0 || index >= availableResolutions.Count)
            return;

        Vector2Int res = availableResolutions[index];
        PlayerPrefs.SetInt(RES_WIDTH_PREF_KEY, res.x);
        PlayerPrefs.SetInt(RES_HEIGHT_PREF_KEY, res.y);
        ApplyCurrentSelection();
    }

    /// <summary>
    /// Aplica la combinación actual de toggle + resolución a la pantalla.
    /// </summary>
    private void ApplyCurrentSelection()
    {
        bool windowed = windowedToggle != null
            ? windowedToggle.isOn
            : PlayerPrefs.GetInt(WINDOWED_PREF_KEY, 0) == 1;

        Vector2Int res = GetSavedResolution();
        ApplySettings(res.x, res.y, windowed);
    }

    // ─── Utilidades ──────────────────────────────────────────────

    private static void ApplySettings(int width, int height, bool windowed)
    {
        FullScreenMode mode = windowed
            ? FullScreenMode.Windowed
            : FullScreenMode.ExclusiveFullScreen;

        Screen.SetResolution(width, height, mode);
    }

    /// <summary>
    /// Resolución guardada por el jugador. Si no hay ninguna, usa la resolución actual
    /// de la ventana como punto de partida.
    /// </summary>
    private static Vector2Int GetSavedResolution()
    {
        int w = PlayerPrefs.GetInt(RES_WIDTH_PREF_KEY, Screen.width);
        int h = PlayerPrefs.GetInt(RES_HEIGHT_PREF_KEY, Screen.height);
        return new Vector2Int(w, h);
    }

    /// <summary>
    /// Resolución máxima soportada por el monitor (su resolución nativa).
    /// </summary>
    private static Vector2Int GetMonitorMaxResolution()
    {
        Resolution[] all = Screen.resolutions;
        if (all == null || all.Length == 0)
            return new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);

        int maxW = 0;
        int maxH = 0;
        foreach (Resolution r in all)
        {
            if (r.width > maxW) maxW = r.width;
            if (r.height > maxH) maxH = r.height;
        }
        return new Vector2Int(maxW, maxH);
    }

    /// <summary>
    /// Índice de la resolución disponible que mejor encaja con la objetivo:
    /// coincidencia exacta &gt; 1920x1080 &gt; la más alta disponible.
    /// </summary>
    private int FindClosestResolutionIndex(Vector2Int target)
    {
        for (int i = 0; i < availableResolutions.Count; i++)
        {
            if (availableResolutions[i].x == target.x && availableResolutions[i].y == target.y)
                return i;
        }

        for (int i = 0; i < availableResolutions.Count; i++)
        {
            if (availableResolutions[i].x == 1920 && availableResolutions[i].y == 1080)
                return i;
        }

        return availableResolutions.Count - 1;
    }
}
