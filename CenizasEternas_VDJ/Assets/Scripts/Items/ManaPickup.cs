using System;
using UnityEngine;

/// <summary>
/// Pickup que restaura magia al jugador al tocarlo (o al llegar volando, vía
/// ScatterHomingFlight). Se destruye después de ser recogido.
///
/// A diferencia de HealthPickup (que cura un componente que vive en el propio
/// jugador), la magia vive en el singleton MagicSystem.Instance — así que este
/// script no necesita GetComponent sobre el jugador para restaurarla, aunque
/// igual valida que quien lo recolectó sea el jugador (mismo criterio que el
/// resto de los pickups: presencia de PlayerHealth) para que ningún otro
/// Collider lo dispare por accidente.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ManaPickup : MonoBehaviour, ICollectible
{
    [Header("Configuración")]
    [Tooltip("Cantidad de magia que restaura.")]
    [SerializeField] private float manaAmount = 25f;

    [Tooltip("Cantidad de puntos que otorga al ser recogido si deja la magia al máximo.")]
    [SerializeField] private int pointsAmount = 10;

    [Tooltip("Si está activo, solo puede ser recogido si el jugador no tiene la magia completa.")]
    [SerializeField] private bool requireDeficit = true;

    [Header("Visual (Opcional)")]
    [Tooltip("Velocidad de rotación del pickup.")]
    [SerializeField] private float rotationSpeed = 90f;

    [Tooltip("Velocidad de oscilación vertical.")]
    [SerializeField] private float bobSpeed = 2f;

    [Tooltip("Altura de oscilación.")]
    [SerializeField] private float bobHeight = 0.2f;

    [Header("Audio (Opcional)")]
    [Tooltip("Sonido al recoger el pickup. Se reproduce en la posición y sobrevive a la destrucción.")]
    [SerializeField] private AudioEventSO collectSound;

    /// <summary>Se dispara cuando el pickup es recogido. Parámetro: cantidad de magia restaurada.</summary>
    public event Action<float> OnPickedUp;

    private Vector3 startPosition;
    private bool isCollected;

    private void Start()
    {
        startPosition = transform.position;

        // Asegurar que el collider sea trigger
        Collider col = GetComponent<Collider>();
        if (!col.isTrigger)
        {
            col.isTrigger = true;
            Debug.LogWarning($"[ManaPickup] El collider de '{gameObject.name}' no era trigger. Se ha corregido automáticamente.", this);
        }
    }

    private void Update()
    {
        AnimatePickup();
    }

    private void AnimatePickup()
    {
        // Rotación
        transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.World);

        // Oscilación vertical
        float newY = startPosition.y + Mathf.Sin(Time.time * bobSpeed) * bobHeight;
        transform.position = new Vector3(transform.position.x, newY, transform.position.z);
    }

    /// <summary>
    /// Ejecuta la recolección: restaura magia vía MagicSystem.Instance, suma
    /// puntos si corresponde, dispara el evento, reproduce el sonido y
    /// destruye el pickup. Público para que ScatterHomingFlight pueda
    /// llamarlo directamente al llegar al jugador, sin depender de que el
    /// trigger físico llegue a superponerse.
    /// </summary>
    /// <param name="collector">
    /// El GameObject que recolectó el pickup (el jugador). Solo se usa para
    /// confirmar que es el jugador (vía PlayerHealth); la magia en sí se
    /// restaura a través del singleton MagicSystem.Instance, no de este objeto.
    /// </param>
    public void Collect(GameObject collector)
    {
        if (isCollected)
            return;

        if (collector == null || !collector.TryGetComponent<PlayerHealth>(out _))
            return;

        if (MagicSystem.Instance == null)
        {
            Debug.LogWarning("[ManaPickup] No hay un MagicSystem.Instance activo en la escena. No se pudo restaurar magia.", this);
            return;
        }

        // Verificar si requiere que le falte magia
        if (requireDeficit && MagicSystem.Instance.CurrentMagic >= MagicSystem.Instance.MaxMagic)
            return;

        // Restaurar magia
        MagicSystem.Instance.Restore(manaAmount);
        isCollected = true;

        if (MagicSystem.Instance.CurrentMagic >= MagicSystem.Instance.MaxMagic)
        {
            ScoreManager.AddPoints(pointsAmount);
        }
        OnPickedUp?.Invoke(manaAmount);

        if (collectSound != null)
            collectSound.PlayAtPoint(transform.position);

        // Destruir el pickup
        Destroy(gameObject);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (isCollected)
            return;

        if (!other.TryGetComponent<PlayerHealth>(out _))
            return;

        Collect(other.gameObject);
    }
}
