using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Selecciona automáticamente un botón (Selectable) cuando el panel se activa,
/// para que la navegación con mando/teclado tenga siempre un elemento con foco.
///
/// Resuelve el problema de que, al abrir un panel por código (SetActive), el
/// EventSystem se queda sin selección y el mando no puede moverse. El campo
/// "First Selected" del EventSystem solo se dispara una vez al cargar la escena;
/// este componente cubre cada apertura de panel.
///
/// SETUP:
/// 1. Colocar este componente en el GameObject RAÍZ de cada panel de UI
///    (mainMenuPanel, optionsPanel, tutorialPromptPanel, gameOverPanel,
///    créditos, finales, etc.).
/// 2. (Opcional) Asignar "Target" al botón que debe quedar seleccionado.
///    Si se deja vacío, se usa el primer botón interactuable de los hijos.
/// </summary>
[AddComponentMenu("UI/Navegación/Seleccionar al Activar (Gamepad)")]
public class UISelectOnEnable : MonoBehaviour
{
    [Tooltip("Elemento a seleccionar al abrir el panel. Si se deja vacío, se usa " +
             "el primer botón interactuable encontrado en los hijos (orden de jerarquía).")]
    [SerializeField] private Selectable target;

    [Tooltip("Espera un frame antes de seleccionar. Recomendado: evita que Unity limpie " +
             "la selección al alternar paneles en el mismo frame.")]
    [SerializeField] private bool deferOneFrame = true;

    private void OnEnable()
    {
        if (deferOneFrame)
            StartCoroutine(SelectNextFrame());
        else
            SelectTarget();
    }

    private IEnumerator SelectNextFrame()
    {
        // Esperar un frame para que la jerarquía y el EventSystem se estabilicen.
        // yield return null avanza aunque Time.timeScale sea 0 (funciona en pausa).
        yield return null;

        // El panel pudo desactivarse en el intervalo.
        if (!isActiveAndEnabled)
            yield break;

        SelectTarget();
    }

    private void SelectTarget()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
            return;

        Selectable toSelect = target != null ? target : FindFirstSelectable();
        if (toSelect == null)
            return;

        eventSystem.SetSelectedGameObject(toSelect.gameObject);
    }

    /// <summary>
    /// Primer Selectable activo e interactuable dentro de este panel,
    /// en orden de jerarquía.
    /// </summary>
    private Selectable FindFirstSelectable()
    {
        Selectable[] selectables = GetComponentsInChildren<Selectable>(includeInactive: false);
        foreach (Selectable s in selectables)
        {
            if (s != null && s.IsActive() && s.IsInteractable())
                return s;
        }
        return null;
    }
}
