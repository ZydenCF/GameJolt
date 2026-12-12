using System;
using UnityEngine;

/// <summary>
/// Singleton persistente (DontDestroyOnLoad) que guarda la decisión global del jugador
/// sobre si los tutoriales son obligatorios en esta sesión.
///
/// La elección se hace en el menú principal antes de cargar la escena de juego
/// (popup tras pulsar "Jugar") y se consulta desde los TutorialAutoTrigger en la
/// escena para saber si deben activarse o permanecer dormidos.
///
/// El TutorialAltar ignora esta política — siempre está disponible.
///
/// SETUP:
/// 1. Colocar este componente en un GameObject de la escena del menú principal (boot scene).
/// 2. El singleton se auto-marca como DontDestroyOnLoad y sobrevive a SceneLoader.LoadScene.
/// 3. Si por alguna razón no existe instancia en la escena de juego, se crea una
///    automáticamente con el valor por defecto (obligatorios = true).
/// </summary>
public class TutorialPolicyManager : MonoBehaviour
{
    public static TutorialPolicyManager Instance { get; private set; }

    [Header("Configuración")]
    [Tooltip("Valor inicial si nadie ha elegido todavía. Por defecto los tutoriales son obligatorios.")]
    [SerializeField] private bool defaultMandatory = true;

    private bool areTutorialsMandatory;

    /// <summary>Indica si los tutoriales deben dispararse por colisión automática.</summary>
    public bool AreTutorialsMandatory => areTutorialsMandatory;

    /// <summary>
    /// Se dispara cuando cambia la política. Los TutorialAutoTrigger se suscriben
    /// para activarse o desactivarse al vuelo (por si el cambio ocurre en runtime).
    /// </summary>
    public event Action<bool> OnPolicyChanged;

    // ─── Lifecycle ──────────────────────────────────────────────

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        areTutorialsMandatory = defaultMandatory;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Asigna la política de tutoriales obligatorios.
    /// Llamado desde el MainMenuController al confirmar el popup.
    /// </summary>
    public void SetMandatory(bool mandatory)
    {
        if (areTutorialsMandatory == mandatory)
            return;

        areTutorialsMandatory = mandatory;
        Debug.Log($"[TutorialPolicyManager] Tutoriales obligatorios = {mandatory}");
        OnPolicyChanged?.Invoke(mandatory);
    }

    /// <summary>
    /// Garantiza que exista una instancia del manager. Si no, crea una con el
    /// valor por defecto. Útil para que los TutorialAutoTrigger funcionen incluso
    /// si la escena de juego se abre directamente (sin pasar por el menú principal).
    /// </summary>
    public static TutorialPolicyManager EnsureInstance()
    {
        if (Instance != null)
            return Instance;

        GameObject go = new GameObject("TutorialPolicyManager (auto)");
        return go.AddComponent<TutorialPolicyManager>();
    }
}
