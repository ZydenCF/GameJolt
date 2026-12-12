using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Componente de audio para elementos de UI.
/// Se coloca en botones o elementos interactivos para reproducir
/// sonidos de hover y click automáticamente usando los eventos de EventSystem.
/// 
/// Los sonidos se reproducen a través del AudioManager como 2D
/// en el grupo UI del mixer.
/// 
/// SETUP:
/// 1. Añadir a cualquier GameObject con UI interactiva (botones, sliders, etc).
/// 2. Asignar los AudioEventSOs de hover y click.
/// 3. Los sonidos se reproducen automáticamente al interactuar.
/// </summary>
public class UIAudio : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
{
    [Header("Sonidos")]
    [Tooltip("Sonido al pasar el cursor sobre el elemento.")]
    [SerializeField] private AudioEventSO hoverSound;

    [Tooltip("Sonido al hacer click en el elemento.")]
    [SerializeField] private AudioEventSO clickSound;

    // ─── Implementación de interfaces de EventSystem ─────────────

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (AudioManager.Instance == null)
            return;

        if (hoverSound != null)
        {
            AudioManager.Instance.PlayUISound(hoverSound);
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (AudioManager.Instance == null)
            return;

        if (clickSound != null)
        {
            AudioManager.Instance.PlayUISound(clickSound);
        }
    }
}