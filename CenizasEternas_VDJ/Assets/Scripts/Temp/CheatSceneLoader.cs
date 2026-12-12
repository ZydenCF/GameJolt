using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Cheatcode de testing: persiste entre escenas (DontDestroyOnLoad) y permite
/// saltar a escenas arrastradas en el inspector mediante atajos de teclado.
///   - Ctrl + 1  -> carga la Escena 1
///   - Ctrl + 2  -> carga la Escena 2
/// Usa el Input System antiguo (legacy, clase UnityEngine.Input).
///
/// NOTA: las escenas deben estar añadidas en File > Build Settings para que
/// SceneManager.LoadScene pueda cargarlas en Play Mode y en builds.
/// </summary>
public class CheatSceneLoader : MonoBehaviour
{
    public static CheatSceneLoader Instance { get; private set; }

#if UNITY_EDITOR
    [Header("Escenas (arrastra los .unity aquí)")]
    [Tooltip("Escena que se carga con Ctrl + 1.")]
    [SerializeField] private SceneAsset escenaCtrl1;

    [Tooltip("Escena que se carga con Ctrl + 2.")]
    [SerializeField] private SceneAsset escenaCtrl2;
#endif

    // Nombres serializados que sí existen en runtime (se rellenan desde los
    // SceneAsset en OnValidate). Visibles para poder editarlos también en build.
    [Header("Nombres de escena (auto-rellenados en el editor)")]
    [SerializeField] private string nombreEscenaCtrl1;
    [SerializeField] private string nombreEscenaCtrl2;

    [Header("Opciones")]
    [Tooltip("Activa/desactiva los cheatcodes sin quitar el componente.")]
    [SerializeField] private bool cheatsHabilitados = true;

    private void Awake()
    {
        // Singleton persistente: evita duplicados al volver a una escena
        // que también contenga este objeto.
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Update()
    {
        if (!cheatsHabilitados)
            return;

        // ¿Está pulsado algún Control?
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        if (!ctrl)
            return;

        if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
            CargarEscena(nombreEscenaCtrl1);
        else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2))
            CargarEscena(nombreEscenaCtrl2);
    }

    private void CargarEscena(string nombreEscena)
    {
        if (string.IsNullOrEmpty(nombreEscena))
        {
            Debug.LogWarning("[CheatSceneLoader] No hay escena asignada para ese atajo.", this);
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(nombreEscena))
        {
            Debug.LogError(
                $"[CheatSceneLoader] La escena '{nombreEscena}' no está en Build Settings. " +
                "Añádela en File > Build Settings para poder cargarla.", this);
            return;
        }

        // Aseguramos timeScale normal por si veníamos de una pausa.
        Time.timeScale = 1f;
        Debug.Log($"[CheatSceneLoader] Cargando escena '{nombreEscena}'.", this);
        SceneManager.LoadScene(nombreEscena);
    }

#if UNITY_EDITOR
    // Copia el nombre del SceneAsset al string que se usa en runtime.
    private void OnValidate()
    {
        if (escenaCtrl1 != null)
            nombreEscenaCtrl1 = escenaCtrl1.name;

        if (escenaCtrl2 != null)
            nombreEscenaCtrl2 = escenaCtrl2.name;
    }
#endif
}
