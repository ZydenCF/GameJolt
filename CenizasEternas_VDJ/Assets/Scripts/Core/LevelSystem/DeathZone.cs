using UnityEngine;

/// <summary>
/// Zona de muerte por ca�da al vac�o.
/// Notifica al LevelManager para aplicar da�o y respawn especial.
/// </summary>
[RequireComponent(typeof(Collider))]
public class DeathZone : MonoBehaviour
{
    // [Cambio] Antes cada DeathZone ten�a su propia pose fija asignada ac�.
    // Se movi� a Checkpoint (cameraFocusPose) porque una sola DeathZone puede
    // abarcar varios checkpoints con vistas distintas -- ahora se usa la del
    // checkpoint activo actual, v�a LevelManager.CurrentCheckpointCameraFocusPose.
    // [Header("C�mara")]
    // [Tooltip("Pose (posici�n + rotaci�n) donde la c�mara se queda mirando mientras el jugador respawnea...")]
    // [SerializeField] private Transform cameraFocusPose;

    private void Start()
    {
        // Asegurar que el collider sea trigger
        Collider col = GetComponent<Collider>();
        if (!col.isTrigger)
        {
            col.isTrigger = true;
            Debug.LogWarning($"[DeathZone] El collider de '{gameObject.name}' no era trigger. Se ha corregido autom�ticamente.", this);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        // Verificar que sea el jugador
        if (!other.TryGetComponent<PlayerHealth>(out var playerHealth))
            return;

        if (!playerHealth.IsAlive)
            return;

        // Notificar al LevelManager
        if (LevelManager.Instance != null)
        {
            LevelManager.Instance.HandleVoidFall();
        }

        // Fijar la c�mara sobre el vac�o mientras dura el respawn, usando la pose
        // del CHECKPOINT ACTIVO actual (no una fija por DeathZone), porque una
        // sola zona de vac�o puede abarcar varios checkpoints con vistas distintas.
        // CameraController vuelve sola al jugador cuando LevelManager dispara
        // OnPlayerRespawned (ver CameraController.Start()).
        // [Cambio] Antes: if (cameraFocusPose != null && CameraController.Instance != null) { CameraController.Instance.StartFocusAtPose(cameraFocusPose); }
        if (LevelManager.Instance != null && CameraController.Instance != null)
        {
            Transform checkpointCameraPose = LevelManager.Instance.CurrentCheckpointCameraFocusPose;
            if (checkpointCameraPose != null)
            {
                CameraController.Instance.StartFocusAtPose(checkpointCameraPose);
            }
        }
    }

    private void OnDrawGizmos()
    {
        // Visualizar la zona de muerte
        Gizmos.color = new Color(1f, 0f, 0f, 0.3f);

        Collider col = GetComponent<Collider>();
        if (col is BoxCollider box)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(box.center, box.size);
        }
    }
}