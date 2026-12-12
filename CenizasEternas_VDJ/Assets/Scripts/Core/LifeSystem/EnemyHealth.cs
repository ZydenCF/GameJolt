using System;
using UnityEngine;

/// <summary>
/// Sistema de vida para enemigos.
/// Implementación simple sin i-frames pero con soporte para knockback.
/// </summary>
public class EnemyHealth : BaseHealth
{
    /// <summary>
    /// Se dispara al recibir daño, específico para enemigos.
    /// Útil para feedback visual (flash rojo, partículas, etc).
    /// </summary>
    public event Action OnHitReaction;

    [Header("Loot al morir")]
    [Tooltip("Probabilidad (0-1) de soltar algo al morir. 1 = siempre suelta algo de la lista; 0 = nunca suelta nada.")]
    [Range(0f, 1f)]
    [SerializeField] private float dropChance = 1f;

    [Tooltip("Objetos que este enemigo puede soltar al morir (ej: pickup de vida, pickup de mana). Se sortea uno al azar según su peso; no hace falta que los pesos sumen 100.")]
    [SerializeField] private LootDrop[] possibleDrops;

    [Tooltip("Punto desde el que se instancia el loot. Si se deja vacío, se usa la posición de este GameObject.")]
    [SerializeField] private Transform dropSpawnPoint;

    [Tooltip("Configuración de dispersión y vuelo hacia el jugador, compartida con el sistema de fragmentos de BreakableObject.")]
    [SerializeField] private ScatterHomingSettings dropFlightSettings = new ScatterHomingSettings();

    /// <summary>
    /// Un posible drop de loot con su peso relativo para el sorteo al azar.
    /// </summary>
    [Serializable]
    private class LootDrop
    {
        [Tooltip("Prefab a instanciar (ej: HealthPickup, ManaPickup).")]
        public GameObject prefab;

        [Tooltip("Peso relativo para el sorteo al azar. Mayor peso = más probable respecto a los demás. No hace falta que sumen 100 ni 1.")]
        [Min(0f)]
        public float weight = 1f;
    }

    public override void TakeDamage(DamageInfo damageInfo)
    {
        if (isDead)
            return;

        if (damageInfo.Amount <= 0)
            return;

        ApplyDamage(damageInfo);
        OnHitReaction?.Invoke();

        // El knockback se maneja externamente a través del evento OnDamaged
        // El controlador del enemigo escucha y aplica knockback si corresponde
    }

    protected override void Die()
    {
        base.Die();

        // Los enemigos pueden tener lógica adicional al morir:
        // - Soltar loot
        // - Reproducir animación de muerte
        // - Destruirse después de un tiempo
        TryDropLoot();
    }

    /// <summary>
    /// Sortea (según dropChance y los pesos de possibleDrops) y, si corresponde,
    /// instancia un único prefab de loot, que sale disparado en una dirección al
    /// azar y luego vuela hacia el jugador (mismo sistema que los fragmentos de
    /// cristal de BreakableObject, vía ScatterHomingFlight).
    /// </summary>
    private void TryDropLoot()
    {
        if (possibleDrops == null || possibleDrops.Length == 0)
            return;

        if (UnityEngine.Random.value > dropChance)
            return;

        GameObject chosenPrefab = PickWeightedRandomDrop();
        if (chosenPrefab == null)
            return;

        Vector3 origin = dropSpawnPoint != null ? dropSpawnPoint.position : transform.position;
        Transform player = dropFlightSettings.FindPlayerTransform();

        GameObject dropGO = Instantiate(chosenPrefab, origin, Quaternion.identity);

        ScatterHomingFlight flight = dropGO.GetComponent<ScatterHomingFlight>();
        if (flight == null)
            flight = dropGO.AddComponent<ScatterHomingFlight>();

        Vector3 direction = dropFlightSettings.RandomScatterDirection();
        float distance = dropFlightSettings.RandomScatterDistance();

        flight.Launch(origin, direction, distance, dropFlightSettings, player, null);
    }

    /// <summary>
    /// Elige un prefab de possibleDrops al azar, con probabilidad proporcional
    /// al peso de cada entrada (sorteo por ruleta ponderada).
    /// </summary>
    private GameObject PickWeightedRandomDrop()
    {
        float totalWeight = 0f;
        for (int i = 0; i < possibleDrops.Length; i++)
        {
            if (possibleDrops[i].prefab != null)
                totalWeight += Mathf.Max(0f, possibleDrops[i].weight);
        }

        if (totalWeight <= 0f)
            return null;

        float roll = UnityEngine.Random.value * totalWeight;
        float cumulative = 0f;

        for (int i = 0; i < possibleDrops.Length; i++)
        {
            if (possibleDrops[i].prefab == null)
                continue;

            cumulative += Mathf.Max(0f, possibleDrops[i].weight);
            if (roll <= cumulative)
                return possibleDrops[i].prefab;
        }

        // No debería llegar acá salvo error de floating point al borde del total;
        // como fallback devolvemos el último prefab válido.
        for (int i = possibleDrops.Length - 1; i >= 0; i--)
        {
            if (possibleDrops[i].prefab != null)
                return possibleDrops[i].prefab;
        }

        return null;
    }
}