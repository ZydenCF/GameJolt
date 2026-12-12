using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Pickup de moneda/puntos. Al ser recogido por el jugador,
/// agrega puntos al ScoreManager y se destruye.
/// Sigue el mismo patr�n que HealthPickup.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ScorePickup : MonoBehaviour, ICollectible
{
    [Header("Configuraci�n")]
    [Tooltip("Cantidad de puntos que otorga al recogerlo.")]
    [SerializeField] private int scoreValue = 10;

    [Header("Visual (Opcional)")]
    [Tooltip("Velocidad de rotaci�n del pickup.")]
    [SerializeField] private float rotationSpeed = 90f;

    [Tooltip("Velocidad de oscilaci�n vertical.")]
    [SerializeField] private float bobSpeed = 2f;

    [Tooltip("Altura de oscilaci�n.")]
    [SerializeField] private float bobHeight = 0.2f;

    [Header("Audio (Opcional)")]
    [Tooltip("Sonido al recoger la moneda. Se reproduce en la posici�n y sobrevive a la desactivaci�n.")]
    [SerializeField] private AudioEventSO collectSound;

    [Header("VFX (Opcional)")]
    [Tooltip("Prefab de particulas/VFX (ej: ItemGrab) instanciado en la posicion de este pickup justo antes de recolectarlo. Solo aplica cuando se toca directamente en el mundo (OnTriggerEnter) -- los pickups que llegan volando via ScatterHomingFlight ya disparan su propio VFX en el jugador (PlayerPickupVFX), asi que esto no se duplica en ese camino.")]
    [SerializeField] private GameObject itemGrabEffectPrefab;

    /// <summary>Se dispara cuando el pickup es recogido. Par�metro: puntos otorgados.</summary>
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
            Debug.LogWarning($"[ScorePickup] El collider de '{gameObject.name}' no era trigger. Se ha corregido autom�ticamente.", this);
        }
    }

    private void Update()
    {
        AnimatePickup();
    }

    private void AnimatePickup()
    {
        // Rotaci�n
        transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.World);

        // Oscilaci�n vertical
        float newY = startPosition.y + Mathf.Sin(Time.time * bobSpeed) * bobHeight;
        transform.position = new Vector3(transform.position.x, newY, transform.position.z);
    }

    /// <summary>
    /// Ejecuta la recoleccion: suma puntos, dispara el evento, reproduce el
    /// sonido y desactiva el objeto. Publico para que otros sistemas (ej:
    /// CrystalFragment, cuando un fragmento llega volando hasta el jugador)
    /// puedan recolectarlo directamente sin depender de un OnTriggerEnter fisico.
    /// </summary>
    // [Cambio 02/07 -- ScatterHomingFlight] La firma paso de Collect() a
    // Collect(GameObject collector) para que ICollectible pueda informar quien
    // recolecto el objeto (lo necesitan HealthPickup/ManaPickup para saber a
    // quien curar/recargar). Se deja la version anterior comentada abajo.
    /*
    public void Collect()
    {
        if (isCollected)
            return;

        isCollected = true;

        // Agregar puntos vía método estático
        ScoreManager.AddPoints(scoreValue);

        OnPickedUp?.Invoke(scoreValue);

        if (collectSound != null)
            collectSound.PlayAtPoint(transform.position);

        gameObject.SetActive(false);
    }
    */
    public void Collect(GameObject collector)
    {
        if (isCollected)
            return;

        isCollected = true;

        // Agregar puntos v�a m�todo est�tico
        ScoreManager.AddPoints(scoreValue);

        OnPickedUp?.Invoke(scoreValue);

        if (collectSound != null)
            collectSound.PlayAtPoint(transform.position);

        gameObject.SetActive(false);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (isCollected)
            return;

        // Validar que sea el jugador (usa PlayerHealth como identificador, igual que HealthPickup)
        if (!other.TryGetComponent<PlayerHealth>(out _))
            return;

        PlayItemGrabEffect();

        // Collect(); // [Cambio 02/07] firma vieja, ver nota arriba en Collect()
        Collect(other.gameObject);
    }

    /// <summary>
    /// Instancia el VFX de recolección (ej: ItemGrab) en la posición de este
    /// pickup, justo antes de que Collect() lo desactive. Solo se llama desde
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