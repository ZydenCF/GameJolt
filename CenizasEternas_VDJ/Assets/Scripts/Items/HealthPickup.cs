using System;
using UnityEngine;

/// <summary>
/// Pickup que restaura vida al jugador al tocarlo (o al llegar volando, vía
/// ScatterHomingFlight). Se destruye después de ser recogido.
/// </summary>
[RequireComponent(typeof(Collider))]
public class HealthPickup : MonoBehaviour, ICollectible
{
    [Header("Configuración")]
    [Tooltip("Cantidad de vida que restaura.")]
    [SerializeField] private int healAmount = 1;

    [Tooltip("Cantidad de puntos que otorga al ser recogido si tiene la vida completa.")]
    [SerializeField] private int pointsAmount = 10;

    [Tooltip("Si está activo, solo puede ser recogido si el jugador no tiene vida completa.")]
    [SerializeField] private bool requireDamage = true;

    [Header("Visual (Opcional)")]
    [Tooltip("Velocidad de rotación del pickup.")]
    [SerializeField] private float rotationSpeed = 90f;

    [Tooltip("Velocidad de oscilación vertical.")]
    [SerializeField] private float bobSpeed = 2f;

    [Tooltip("Altura de oscilación.")]
    [SerializeField] private float bobHeight = 0.2f;

    [Header("Audio (Opcional)")]
    [Tooltip("Sonido al recoger el corazón. Se reproduce en la posición y sobrevive a la destrucción.")]
    [SerializeField] private AudioEventSO collectSound;

    [Header("VFX (Opcional)")]
    [Tooltip("Prefab de partículas/VFX (ej: ItemGrab) instanciado en la posición de este pickup justo antes de recolectarlo. Solo aplica cuando se toca directamente en el mundo (OnTriggerEnter) -- los pickups que llegan volando vía ScatterHomingFlight ya disparan su propio VFX en el jugador (PlayerPickupVFX), así que esto no se duplica en ese camino.")]
    [SerializeField] private GameObject itemGrabEffectPrefab;

    /// <summary>Se dispara cuando el pickup es recogido. Parámetro: cantidad curada.</summary>
    public event Action<int> OnPickedUp;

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
            Debug.LogWarning($"[HealthPickup] El collider de '{gameObject.name}' no era trigger. Se ha corregido automáticamente.", this);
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

    // [Cambio 02/07 -- ScatterHomingFlight] Antes toda esta lógica vivía
    // directo en OnTriggerEnter (más abajo). Se extrajo a un método público
    // Collect(GameObject collector) para que ScatterHomingFlight pueda
    // llamarla al llegar volando, sin depender del trigger físico. La lógica
    // es la misma, solo cambió dónde vive. Original comentado por trazabilidad:
    /*
    private void OnTriggerEnter_ORIGINAL(Collider other)
    {
        if (isCollected)
            return;

        if (!other.TryGetComponent<PlayerHealth>(out var playerHealth))
            return;

        // Verificar si requiere estar dañado
        if (requireDamage && playerHealth.CurrentHealth >= playerHealth.MaxHealth)
            return;

        // Curar al jugador
        playerHealth.Heal(healAmount);
        isCollected = true;

        if (playerHealth.CurrentHealth >= playerHealth.MaxHealth)
        {
            ScoreManager.AddPoints(pointsAmount);
        }
        OnPickedUp?.Invoke(healAmount);

        if (collectSound != null)
            collectSound.PlayAtPoint(transform.position);

        // Destruir el pickup
        Destroy(gameObject);
    }
    */

    /// <summary>
    /// Ejecuta la recolección: cura al jugador, suma puntos si corresponde,
    /// dispara el evento, reproduce el sonido y destruye el pickup. Público
    /// para que ScatterHomingFlight pueda llamarlo directamente al llegar al
    /// jugador, sin depender de que el trigger físico llegue a superponerse.
    /// </summary>
    /// <param name="collector">
    /// El GameObject que recolectó el pickup (el jugador). Se le busca el
    /// componente PlayerHealth para curarlo; si no lo tiene, no hace nada.
    /// </param>
    public void Collect(GameObject collector)
    {
        if (isCollected)
            return;

        if (collector == null || !collector.TryGetComponent<PlayerHealth>(out var playerHealth))
            return;

        // Verificar si requiere estar dañado
        if (requireDamage && playerHealth.CurrentHealth >= playerHealth.MaxHealth)
            return;

        // Curar al jugador
        playerHealth.Heal(healAmount);
        isCollected = true;

        if (playerHealth.CurrentHealth >= playerHealth.MaxHealth)
        {
            ScoreManager.AddPoints(pointsAmount);
        }
        OnPickedUp?.Invoke(healAmount);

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

        PlayItemGrabEffect();

        Collect(other.gameObject);
    }

    /// <summary>
    /// Instancia el VFX de recolección (ej: ItemGrab) en la posición de este
    /// pickup, justo antes de que Collect() lo destruya. Solo se llama desde
    /// OnTriggerEnter (recolección directa en el mundo) -- los pickups que
    /// llegan volando vía ScatterHomingFlight ya disparan su propio VFX en el
    /// jugador (PlayerPickupVFX), para no reproducirlo dos veces.
    /// </summary>
    private void PlayItemGrabEffect()
    {
        if (itemGrabEffectPrefab == null)
            return;

        VfxUtility.SpawnAutoDestroyingEffect(itemGrabEffectPrefab, transform.position, itemGrabEffectPrefab.transform.rotation);
    }
}