using UnityEngine;

/// <summary>
/// Componente para el trigger hijo de PushWall.
/// Al entrar en contacto con una PushWallDeathZone, la arma.
/// Al salir, la desarma.
/// 
/// SETUP:
/// - Crear un GameObject hijo en la PushWall.
/// - Agregar un BoxCollider (trigger) que se extienda más allá del frente de la pared,
///   cubriendo la zona donde el jugador sería aplastado.
/// - Agregar este componente al mismo GameObject hijo.
/// - No necesita Rigidbody propio (usa el del padre PushWall).
/// </summary>
[RequireComponent(typeof(Collider))]
public class PushWallActivator : MonoBehaviour
{
    private void Start()
    {
        // Asegurar que el collider sea trigger
        Collider col = GetComponent<Collider>();
        if (!col.isTrigger)
        {
            col.isTrigger = true;
            Debug.LogWarning($"[PushWallActivator] El collider de '{gameObject.name}' no era trigger. Se ha corregido automáticamente.", this);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        PushWallDeathZone deathZone = other.GetComponent<PushWallDeathZone>();
        if (deathZone != null)
        {
            deathZone.Arm();
        }
    }

    private void OnTriggerExit(Collider other)
    {
        PushWallDeathZone deathZone = other.GetComponent<PushWallDeathZone>();
        if (deathZone != null)
        {
            deathZone.Disarm();
        }
    }
}
