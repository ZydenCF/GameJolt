using UnityEngine;

/// <summary>
/// Zona de muerte por pared/empuje.
/// Solo daña al jugador cuando está ARMADA por un PushWallActivator.
/// Al contacto con el jugador (estando armada), aplica daño y lo respawnea en el último checkpoint.
/// Si el jugador muere por el daño, el flujo normal de muerte se encarga del respawn.
/// 
/// SETUP:
/// - Colocar en la zona donde el jugador sería aplastado por la pared.
/// - Requiere un Collider (trigger).
/// - Funciona en conjunto con PushWallActivator (trigger hijo de PushWall).
/// </summary>
[RequireComponent(typeof(Collider))]
public class PushWallDeathZone : MonoBehaviour
{
    [Header("Configuración")]
    [Tooltip("Cantidad de daño que aplica al jugador.")]
    [SerializeField] private int damageAmount = 1;

    private bool isArmed;

    public bool IsArmed => isArmed;

    private void Start()
    {
        // Asegurar que el collider sea trigger
        Collider col = GetComponent<Collider>();
        if (!col.isTrigger)
        {
            col.isTrigger = true;
            Debug.LogWarning($"[PushWallDeathZone] El collider de '{gameObject.name}' no era trigger. Se ha corregido automáticamente.", this);
        }
    }

    /// <summary>
    /// Arma la death zone. Llamado por PushWallActivator al entrar en contacto.
    /// </summary>
    public void Arm()
    {
        isArmed = true;
    }

    /// <summary>
    /// Desarma la death zone. Llamado por PushWallActivator al salir del contacto.
    /// </summary>
    public void Disarm()
    {
        isArmed = false;
    }

    private void OnTriggerStay(Collider other)
    {
        if (!isArmed)
            return;

        // Solo reaccionar al jugador
        PlayerHealth playerHealth = other.GetComponent<PlayerHealth>();
        if (playerHealth == null)
            return;

        if (!playerHealth.IsAlive)
            return;

        if (LevelManager.Instance == null)
        {
            Debug.LogError("[PushWallDeathZone] No se encontró LevelManager en la escena.", this);
            return;
        }

        if (LevelManager.Instance.IsRespawning)
            return;

        LevelManager.Instance.HandleHazardRespawn(damageAmount);
    }

    private void OnDrawGizmos()
    {
        // Visualizar la zona de peligro en el editor
        Collider col = GetComponent<Collider>();
        if (col == null)
            return;

        // Rojo si armada, gris si desarmada
        Gizmos.color = isArmed
            ? new Color(1f, 0f, 0f, 0.3f)
            : new Color(0.5f, 0.5f, 0.5f, 0.15f);

        Gizmos.matrix = transform.localToWorldMatrix;

        if (col is BoxCollider box)
        {
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.DrawWireCube(box.center, box.size);
        }
        else if (col is SphereCollider sphere)
        {
            Gizmos.DrawSphere(sphere.center, sphere.radius);
            Gizmos.DrawWireSphere(sphere.center, sphere.radius);
        }
    }
}