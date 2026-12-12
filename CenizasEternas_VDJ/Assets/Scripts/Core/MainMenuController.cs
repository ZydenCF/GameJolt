using UnityEngine;

/// <summary>
/// Controlador del menú principal.
/// Gestiona la navegación entre escenas y el toggle entre paneles
/// (Menú / Opciones / Prompt de tutoriales obligatorios).
/// Asignar los métodos públicos a los botones del Canvas vía Inspector.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    [Header("Paneles")]
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject optionsPanel;
    [Tooltip("Popup que aparece al pulsar Jugar para elegir si los tutoriales son obligatorios.")]
    [SerializeField] private GameObject tutorialPromptPanel;

    [Header("Nombres de Escenas")]
    [SerializeField] private string playSceneName = "TutorialSlice";
    [SerializeField] private string creditsSceneName = "CreditosVerticalSlice";

    private void Start()
    {
        // Nos aseguramos de que el estado inicial sea correcto.
        ShowMainMenu();
    }

    // --- Navegación entre escenas ---

    // Abre el popup de tutoriales obligatorios. La carga de escena se hace tras
    // confirmar la elección desde los botones del popup.
    public void OnPlayPressed()
    {
        ShowTutorialPrompt();
    }

    // Carga la escena de créditos.
    public void OnCreditsPressed()
    {
        SceneLoader.LoadScene("Créditos VerticalSlice");
    }

    // Cierra la aplicación.
    public void OnQuitPressed()
    {
        SceneLoader.QuitGame();
    }

    // --- Toggle de paneles ---

    // Muestra el panel de opciones y oculta los demás.
    public void ShowOptions()
    {
        mainMenuPanel.SetActive(false);
        optionsPanel.SetActive(true);

        if (tutorialPromptPanel != null)
            tutorialPromptPanel.SetActive(false);
    }

    // Muestra el menú principal y oculta los demás.
    public void ShowMainMenu()
    {
        optionsPanel.SetActive(false);
        mainMenuPanel.SetActive(true);

        if (tutorialPromptPanel != null)
            tutorialPromptPanel.SetActive(false);
    }

    // Muestra el popup de tutoriales obligatorios y oculta los demás.
    public void ShowTutorialPrompt()
    {
        if (tutorialPromptPanel == null)
        {
            // Si no hay popup configurado, cargamos la escena directamente con el valor
            // por defecto del policy manager (obligatorios = true). Evita romper builds antiguas.
            Debug.LogWarning("[MainMenuController] tutorialPromptPanel no asignado. Cargando escena directamente.");
            SceneLoader.LoadScene(playSceneName);
            return;
        }

        mainMenuPanel.SetActive(false);
        optionsPanel.SetActive(false);
        tutorialPromptPanel.SetActive(true);
    }

    // --- Confirmación del popup de tutoriales ---

    // Botón "Sí": tutoriales obligatorios activos.
    public void OnConfirmMandatoryTutorials()
    {
        ConfirmTutorialChoice(true);
    }

    // Botón "No": tutoriales solo manuales (altar).
    public void OnDeclineMandatoryTutorials()
    {
        ConfirmTutorialChoice(false);
    }

    private void ConfirmTutorialChoice(bool mandatory)
    {
        TutorialPolicyManager policy = TutorialPolicyManager.EnsureInstance();
        policy.SetMandatory(mandatory);

        SceneLoader.LoadScene(playSceneName);
    }
}
