using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

/// <summary>
/// Mantiene siempre un elemento de UI seleccionado cuando el jugador usa
/// mando/teclado, incluso si un clic de mouse deja la selección vacía.
///
/// Al mezclar mouse + mando, hacer clic en un vacío deselecciona el botón
/// actual y el mando deja de responder hasta volver a seleccionar algo.
/// Este componente detecta la navegación con stick/D-pad/flechas y restaura
/// el último botón activo.
///
/// Se AUTO-INSTALA como singleton persistente (DontDestroyOnLoad): no hay que
/// añadirlo a ninguna escena. Lee dinámicamente el EventSystem activo de cada
/// escena, así que funciona en menú, gameplay y pausa por igual.
/// </summary>
public class UINavigationRestorer : MonoBehaviour
{
    // Umbral para considerar que el stick se está moviendo de forma intencionada.
    private const float NavigationDeadzone = 0.5f;

    private GameObject lastSelected;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        // Evitar duplicados ante recargas de dominio / re-entradas a Play Mode.
        if (FindObjectOfType<UINavigationRestorer>() != null)
            return;

        GameObject go = new GameObject("[UINavigationRestorer]");
        go.AddComponent<UINavigationRestorer>();
        DontDestroyOnLoad(go);
    }

    private void Update()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
            return;

        GameObject current = eventSystem.currentSelectedGameObject;

        // Recordar la última selección válida mientras exista.
        if (current != null && current.activeInHierarchy)
        {
            lastSelected = current;
            return;
        }

        // Sin selección: restaurar solo si el jugador está navegando con mando/teclado.
        if (!NavigationPressed())
            return;

        if (lastSelected == null || !lastSelected.activeInHierarchy)
            return;

        Selectable selectable = lastSelected.GetComponent<Selectable>();
        if (selectable == null || !selectable.IsInteractable())
            return;

        eventSystem.SetSelectedGameObject(lastSelected);
    }

    /// <summary>
    /// True si hay input de navegación direccional este frame.
    /// </summary>
    private bool NavigationPressed()
    {
        // Fuente principal: el módulo de input de UI (respeta el mapeo del proyecto).
        EventSystem es = EventSystem.current;
        if (es != null && es.currentInputModule is InputSystemUIInputModule module
            && module.move != null && module.move.action != null)
        {
            if (module.move.action.ReadValue<Vector2>().sqrMagnitude > NavigationDeadzone * NavigationDeadzone)
                return true;
        }

        // Respaldo: leer dispositivos directamente por si el módulo no es del new Input System.
        Gamepad pad = Gamepad.current;
        if (pad != null)
        {
            if (pad.leftStick.ReadValue().sqrMagnitude > NavigationDeadzone * NavigationDeadzone)
                return true;
            if (pad.dpad.ReadValue().sqrMagnitude > 0.1f)
                return true;
        }

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.upArrowKey.isPressed || kb.downArrowKey.isPressed
             || kb.leftArrowKey.isPressed || kb.rightArrowKey.isPressed
             || kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed)
                return true;
        }

        return false;
    }
}
