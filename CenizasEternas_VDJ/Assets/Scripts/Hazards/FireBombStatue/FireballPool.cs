using UnityEngine;

/// <summary>
/// Pool compartido de proyectiles de fuego.
/// Singleton que administra instancias reutilizables de Fireball.
/// Todos los hazards de tipo FireBombStatue usan este pool.
/// 
/// SETUP:
/// - Colocar en un GameObject vacío en la escena.
/// - Asignar el prefab de Fireball.
/// - La capacidad por defecto es 5 (suficiente para múltiples estatuas).
/// </summary>
public class FireballPool : MonoBehaviour
{
    [Header("Configuración")]
    [Tooltip("Prefab del proyectil de fuego. Debe tener el componente Fireball.")]
    [SerializeField] private Fireball fireballPrefab;

    [Tooltip("Capacidad máxima del pool.")]
    [SerializeField] private int poolCapacity = 5;

    public static FireballPool Instance { get; private set; }

    private Fireball[] pool;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[FireballPool] Ya existe una instancia. Destruyendo duplicado.", this);
            Destroy(gameObject);
            return;
        }

        Instance = this;
        InitializePool();
    }

    private void InitializePool()
    {
        pool = new Fireball[poolCapacity];

        for (int i = 0; i < poolCapacity; i++)
        {
            Fireball fireball = Instantiate(fireballPrefab, transform);
            fireball.gameObject.SetActive(false);
            pool[i] = fireball;
        }
    }

    /// <summary>
    /// Obtiene una bola de fuego disponible del pool.
    /// Retorna null si todas están en uso.
    /// </summary>
    public Fireball Get()
    {
        for (int i = 0; i < pool.Length; i++)
        {
            if (!pool[i].gameObject.activeSelf)
            {
                return pool[i];
            }
        }

        Debug.LogWarning("[FireballPool] No hay bolas de fuego disponibles en el pool.", this);
        return null;
    }

    /// <summary>
    /// Devuelve una bola de fuego al pool desactivándola.
    /// </summary>
    public void Return(Fireball fireball)
    {
        fireball.gameObject.SetActive(false);
        fireball.transform.SetParent(transform);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
}