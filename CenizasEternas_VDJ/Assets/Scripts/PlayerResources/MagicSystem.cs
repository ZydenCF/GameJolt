using System;
using UnityEngine;

/// <summary>
/// Sistema de recurso de magia (0-100).
/// Maneja consumo puntual, drain continuo y regeneraci�n con delay.
/// La magia solo se regenera cuando no est� siendo consumida ni drenada.
/// </summary>
public class MagicSystem : MonoBehaviour
{
    public static MagicSystem Instance { get; private set; }

    [Header("Configuraci�n General")]
    [SerializeField] private float maxMagic = 100f;
    [SerializeField] private float initialMagic = 100f;

    [Header("Regeneraci�n")]
    [SerializeField] private float regenRate = 10f;
    [SerializeField] private float regenDelay = 1.5f;

    /// <summary>Se dispara cada vez que cambia el valor de magia. Par�metros: (valorActual, valorM�ximo).</summary>
    public event Action<float, float> OnMagicChanged;

    /// <summary>Se dispara cuando la magia llega a 0.</summary>
    public event Action OnMagicDepleted;

    private float currentMagic;
    private float timeSinceLastConsumption;
    private bool isDraining;

    public float CurrentMagic => currentMagic;
    public float MaxMagic => maxMagic;
    public float MagicPercent => currentMagic / maxMagic;
    public bool HasMagic => currentMagic > 0f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        currentMagic = initialMagic;
    }

    private void Update()
    {
        HandleRegeneration();
    }

    /// <summary>
    /// Intenta consumir una cantidad fija de magia.
    /// Retorna true si hab�a suficiente magia y se consumi�.
    /// Usado para dash, inicio de acciones puntuales.
    /// </summary>
    public bool TryConsume(float amount)
    {
        if (amount <= 0f || currentMagic < amount)
            return false;

        currentMagic -= amount;
        timeSinceLastConsumption = 0f;
        ClampAndNotify();
        return true;
    }

    /// <summary>
    /// Consume magia de forma continua (por segundo).
    /// Retorna true si hab�a magia disponible para drenar.
    /// Usado para planeo y telekinesis hold.
    /// Debe llamarse cada frame desde el sistema que drena.
    /// </summary>
    public bool TryDrain(float ratePerSecond)
    {
        if (ratePerSecond <= 0f || currentMagic <= 0f)
        {
            if (currentMagic <= 0f)
            {
                isDraining = false;
                OnMagicDepleted?.Invoke();
            }

            return false;
        }

        isDraining = true;
        currentMagic -= ratePerSecond * Time.deltaTime;
        timeSinceLastConsumption = 0f;
        ClampAndNotify();

        if (currentMagic <= 0f)
        {
            isDraining = false;
            OnMagicDepleted?.Invoke();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Notifica al sistema que se dej� de drenar magia.
    /// Debe llamarse cuando el sistema que drenaba deja de hacerlo
    /// (ejemplo: dejar de planear, soltar objeto de telekinesis).
    /// </summary>
    public void StopDrain()
    {
        isDraining = false;
    }

    /// <summary>
    /// Verifica si hay suficiente magia para un consumo puntual sin gastarla.
    /// �til para verificaciones previas (ejemplo: UI de habilidades disponibles).
    /// </summary>
    public bool HasEnoughMagic(float amount)
    {
        return currentMagic >= amount;
    }

    /// <summary>
    /// Restaura una cantidad de magia (por pickups u otros efectos).
    /// </summary>
    public void Restore(float amount)
    {
        if (amount <= 0f)
            return;

        currentMagic += amount;
        ClampAndNotify();
    }

    /// <summary>
    /// Llena la barra de magia al m�ximo (ejemplo: al reaparecer en un checkpoint).
    /// </summary>
    public void RefillFull()
    {
        currentMagic = maxMagic;
        timeSinceLastConsumption = 0f;
        ClampAndNotify();
    }

    private void HandleRegeneration()
    {
        // No regenerar si se est� drenando activamente
        if (isDraining)
            return;

        // No regenerar si la magia est� al m�ximo
        if (currentMagic >= maxMagic)
            return;

        timeSinceLastConsumption += Time.deltaTime;

        // Esperar el delay antes de empezar a regenerar
        if (timeSinceLastConsumption < regenDelay)
            return;

        currentMagic += regenRate * Time.deltaTime;
        ClampAndNotify();
    }

    private void ClampAndNotify()
    {
        currentMagic = Mathf.Clamp(currentMagic, 0f, maxMagic);
        OnMagicChanged?.Invoke(currentMagic, maxMagic);
    }
}