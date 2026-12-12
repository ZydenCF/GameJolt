using UnityEngine;

/// <summary>
/// Trigger que cambia la música de fondo cuando el jugador entra en la zona.
/// Útil para cambiar música dentro de una misma escena (boss rooms, áreas secretas, etc).
/// 
/// Para música por escena, asignar el MusicTrackSO directamente en un componente
/// de la escena que llame a AudioManager.PlayMusic() en Start().
/// 
/// SETUP:
/// 1. Añadir a un GameObject con un Collider marcado como Trigger.
/// 2. Asignar el MusicTrackSO que debe sonar al entrar.
/// 3. Opcionalmente configurar si debe restaurar la música anterior al salir.
/// </summary>
[RequireComponent(typeof(Collider))]
public class MusicZone : MonoBehaviour
{
    [Header("Música")]
    [Tooltip("Track de música que se reproduce al entrar en esta zona.")]
    [SerializeField] private MusicTrackSO zoneMusic;

    [Header("Comportamiento")]
    [Tooltip("Si está activo, restaura la música anterior al salir de la zona.")]
    [SerializeField] private bool restoreMusicOnExit = true;

    private MusicTrackSO previousMusic;
    private bool isPlayerInZone;

    private void Start()
    {
        // Asegurar que el collider sea trigger
        Collider col = GetComponent<Collider>();
        if (!col.isTrigger)
        {
            col.isTrigger = true;
            Debug.LogWarning($"[MusicZone] El collider de '{gameObject.name}' no era trigger. Se ha corregido automáticamente.", this);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (isPlayerInZone)
            return;

        // Verificar que sea el jugador
        if (!other.TryGetComponent<PlayerController>(out _))
            return;

        isPlayerInZone = true;

        if (AudioManager.Instance == null)
            return;

        // Guardar música actual antes de cambiar
        previousMusic = AudioManager.Instance.CurrentMusicTrack;
        AudioManager.Instance.PlayMusic(zoneMusic);
    }

    private void OnTriggerExit(Collider other)
    {
        if (!isPlayerInZone)
            return;

        if (!other.TryGetComponent<PlayerController>(out _))
            return;

        isPlayerInZone = false;

        if (!restoreMusicOnExit || AudioManager.Instance == null)
            return;

        // Restaurar música anterior
        if (previousMusic != null)
        {
            AudioManager.Instance.PlayMusic(previousMusic);
        }
    }

    private void OnDrawGizmos()
    {
        // Visualizar la zona de música
        Gizmos.color = new Color(0.5f, 0f, 1f, 0.2f);

        Collider col = GetComponent<Collider>();
        if (col is BoxCollider box)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(box.center, box.size);

            Gizmos.color = new Color(0.5f, 0f, 1f, 0.6f);
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}