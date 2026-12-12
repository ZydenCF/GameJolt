using UnityEngine;

/// <summary>
/// Script ligero que vive en el trigger de salida del Evento 1.
/// Cuando el jugador lo activa, notifica al LevelEvent1 para detener la lluvia.
///
/// SETUP:
/// - Colocar este script en el GameObject del trigger de salida.
/// - Asignar la referencia a LevelEvent1.
/// - El GameObject debe tener un BoxCollider en modo Is Trigger.
/// </summary>
[RequireComponent(typeof(Collider))]
public class EventTriggerRelay : MonoBehaviour
{
    [Tooltip("Referencia al LevelEvent1 que debe notificarse.")]
    [SerializeField] private LevelEvent1 levelEvent;

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        if (levelEvent != null)
        {
            levelEvent.OnPlayerExitedZone();
        }

        // Desactivar el trigger después de usarlo — solo debe dispararse una vez
        gameObject.SetActive(false);
    }
}