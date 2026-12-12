using UnityEngine;
using UnityEngine.VFX;

/// <summary>
/// Trigger de checkpoint. Cuando el jugador lo toca, actualiza el checkpoint actual.
/// </summary>
[RequireComponent(typeof(Collider))]
public class Checkpoint : MonoBehaviour
{
    [Header("Configuración")]
    [Tooltip("Posición exacta de respawn. Si está vacío, usa la posición del checkpoint.")]
    [SerializeField] private Transform respawnPoint;

    [Tooltip("Si está activo, este checkpoint solo se puede activar una vez.")]
    [SerializeField] private bool oneTimeActivation = true;

    [Header("Animación")]
    [Tooltip("Animador para reproducir una animación al activar el checkpoint.")]
    [SerializeField] private Animator checkpointAnimator;

    [Header("Visuals")]
    [Tooltip("Para activar el emission o alguna propiedad del material al activar el checkpoint.")]
    [SerializeField] private MeshRenderer[] materials;

    [ColorUsage(true, true)]
    [SerializeField] private Color activatedEmissionColor = Color.green;

    [Header("Audio (Opcional)")]
    [Tooltip("Sonido al activar el checkpoint.")]
    [SerializeField] private AudioEventSO activationSound;

    [Header("Texto flotante (Opcional)")]
    [Tooltip("Objeto que empieza desactivado y contiene el script CheckpointText.")]
    [SerializeField] private GameObject checkpointTextObject;

    [Header("VFX (Opcional)")]
    [Tooltip("GameObject con el VisualEffect (ej: Checkpoint Fireworks).")]
    [SerializeField] private VisualEffect fireworksEffect;

    [Header("Cámara (Opcional)")]
    [Tooltip("Pose (posición + rotación) que la cámara usa mientras el jugador respawnea por caída al vacío (ej: mirando el plano de lava). Se guarda en LevelManager al activar este checkpoint; DeathZone la consulta desde ahí, así una zona de vacío grande que abarque varios checkpoints usa la vista de cada uno en vez de una sola fija.")]
    [SerializeField] private Transform cameraFocusPose;

    /// <summary>Se dispara cuando este checkpoint es activado.</summary>
    public event System.Action OnActivated;

    private bool isActivated;

    public bool IsActivated => isActivated;

    public Vector3 RespawnPosition =>
        respawnPoint != null ? respawnPoint.position : transform.position;

    private void Start()
    {
        Collider col = GetComponent<Collider>();

        if (!col.isTrigger)
        {
            col.isTrigger = true;
            Debug.LogWarning($"[Checkpoint] El collider de '{gameObject.name}' no era Trigger. Se corrigió automáticamente.", this);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (oneTimeActivation && isActivated)
            return;

        PlayerHealth playerHealth = other.GetComponent<PlayerHealth>();

        if (playerHealth == null)
            return;

        ActivateCheckpoint();
    }

    private void ActivateCheckpoint()
    {
        isActivated = true;

        // [Cambio] Antes solo pasaba la posición:
        // if (LevelManager.Instance != null)
        // {
        //     LevelManager.Instance.SetCheckpoint(RespawnPosition);
        // }
        if (LevelManager.Instance != null)
        {
            LevelManager.Instance.SetCheckpoint(RespawnPosition, cameraFocusPose);
        }

        UpdateVisuals();

        if (activationSound != null)
        {
            activationSound.PlayAtPoint(transform.position);
        }

        PlayCheckpointText();
        PlayFireworksEffect();

        OnActivated?.Invoke();
    }

    /// <summary>
    /// Activa el objeto del texto flotante.
    /// Si contiene un script CheckpointText, reproduce su animación.
    /// </summary>
    private void PlayCheckpointText()
    {
        if (checkpointTextObject == null)
            return;

        checkpointTextObject.SetActive(true);

        CheckpointText checkpointText =
            checkpointTextObject.GetComponentInChildren<CheckpointText>(true);

        if (checkpointText != null)
        {
            checkpointText.PlayAnimation();
        }
    }

    /// <summary>
    /// Activa y reproduce el VFX.
    /// </summary>
    private void PlayFireworksEffect()
    {
        if (fireworksEffect == null)
            return;

        fireworksEffect.gameObject.SetActive(true);
        fireworksEffect.Play();
    }

    private void UpdateVisuals()
    {
        if (checkpointAnimator != null)
        {
            if (isActivated)
                checkpointAnimator.SetTrigger("Start");
            else
                checkpointAnimator.ResetTrigger("Start");
        }

        if (materials == null)
            return;

        foreach (MeshRenderer renderer in materials)
        {
            if (renderer == null)
                continue;

            if (renderer.material.HasProperty("_EmissionColor"))
            {
                renderer.material.SetColor(
                    "_EmissionColor",
                    isActivated ? activatedEmissionColor : Color.black
                );
            }
        }
    }

    /// <summary>
    /// Resetea el checkpoint a su estado inicial.
    /// </summary>
    public void ResetCheckpoint()
    {
        isActivated = false;
        UpdateVisuals();
    }

    private void OnDrawGizmos()
    {
        Vector3 spawnPos = RespawnPosition;

        Gizmos.color = isActivated ? Color.green : Color.yellow;
        Gizmos.DrawWireSphere(spawnPos, 0.5f);

        Gizmos.DrawLine(spawnPos, spawnPos + Vector3.up * 2f);
        Gizmos.DrawWireSphere(spawnPos + Vector3.up * 2f, 0.2f);

        if (respawnPoint != null && respawnPoint.position != transform.position)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(transform.position, respawnPoint.position);
        }
    }
}