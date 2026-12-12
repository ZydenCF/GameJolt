using UnityEngine;

/// <summary>
/// Detector de jugador para el trigger hijo de PushWall.
/// Notifica al PushWall padre cuando el jugador entra o sale de la zona de empuje.
/// 
/// SETUP:
/// - Colocar en el GameObject hijo que tiene el BoxCollider (trigger) de empuje.
/// - El padre debe tener el componente PushWall.
/// - El jugador debe tener el tag "Player".
/// </summary>
[RequireComponent(typeof(Collider))]
public class PushWallPlayerDetector : MonoBehaviour
{
    private PushWall parentWall;

    private void Awake()
    {
        parentWall = GetComponentInParent<PushWall>();

        if (parentWall == null)
        {
            Debug.LogError($"[PushWallPlayerDetector] No se encontró PushWall en el padre de '{gameObject.name}'.", this);
        }
    }

    private void Start()
    {
        // Asegurar que el collider sea trigger
        Collider col = GetComponent<Collider>();
        if (!col.isTrigger)
        {
            col.isTrigger = true;
            Debug.LogWarning($"[PushWallPlayerDetector] El collider de '{gameObject.name}' no era trigger. Se ha corregido automáticamente.", this);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        if (parentWall == null)
            return;

        PlayerMotor motor = other.GetComponentInParent<PlayerMotor>();
        if (motor != null)
        {
            parentWall.SetPlayerInZone(motor);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        if (parentWall == null)
            return;

        parentWall.ClearPlayerInZone();
    }
}
