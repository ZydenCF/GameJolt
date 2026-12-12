using UnityEngine;

/// <summary>
/// Proyectil de fuego lanzado por FireBombStatue.
/// Viaja en l�nea recta, aplica da�o al impactar al jugador,
/// y se desactiva al colisionar con cualquier superficie o al expirar.
/// 
/// SETUP:
/// - Requiere un Rigidbody (NO kinematic, sin gravedad o con poca gravedad seg�n dise�o).
/// - Requiere un Collider (NO trigger) para colisiones f�sicas.
/// - Asignar las capas de colisi�n en collisionLayers.
/// - El prefab debe ser instanciado por FireballPool.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Fireball : MonoBehaviour
{
    [Header("Da�o")]
    [Tooltip("Cantidad de da�o al impactar (1 = un coraz�n).")]
    [SerializeField] private int damage = 1;

    [Tooltip("Fuerza de knockback aplicada al jugador.")]
    [SerializeField] private float knockbackForce = 8f;

    [Tooltip("Si se aplica knockback al impactar.")]
    [SerializeField] private bool applyKnockback = true;

    [Header("Vida �til")]
    [Tooltip("Tiempo m�ximo de vida antes de auto-destruirse (segundos).")]
    [SerializeField] private float maxLifetime = 5f;

    [Header("Colisi�n")]
    [Tooltip("Capas contra las que el proyectil colisiona (suelo, paredes, etc).")]
    [SerializeField] private LayerMask collisionLayers;

    [Header("Audio (Opcional)")]
    [Tooltip("Sonido que se reproduce al impactar o al expirar la vida �til. Se reproduce en la posici�n del proyectil y sobrevive a su desactivaci�n.")]
    [SerializeField] private AudioEventSO impactSound;

    [Tooltip("Distancia m�nima a la que el sonido de impacto se escucha al 100%.")]
    [SerializeField] private float impactMinDistance = 1f;

    [Tooltip("Distancia m�xima a la que el sonido de impacto deja de escucharse.")]
    [SerializeField] private float impactMaxDistance = 25f;

    [Header("VFX (Opcional)")]
    [Tooltip("Prefab de VFX con varios ParticleSystem hijos (ej: VFX Explo), instanciado en la posici�n del proyectil al volver al pool (impacto o expiraci�n de vida �til).")]
    [SerializeField] private GameObject explosionEffectPrefab;

    private Rigidbody rb;
    private float lifetimeTimer;
    private bool isActive;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = false;
    }

    private void OnEnable()
    {
        lifetimeTimer = maxLifetime;
        isActive = true;
    }

    private void Update()
    {
        if (!isActive)
            return;

        lifetimeTimer -= Time.deltaTime;

        if (lifetimeTimer <= 0f)
        {
            ReturnToPool();
        }
    }

    /// <summary>
    /// Inicializa el proyectil con posici�n, direcci�n y velocidad.
    /// Llamado por FireBombStatue al disparar.
    /// </summary>
    public void Launch(Vector3 position, Vector3 direction, float speed)
    {
        transform.SetParent(null);
        transform.position = position;
        transform.rotation = Quaternion.LookRotation(direction);
        gameObject.SetActive(true);

        rb.linearVelocity = direction.normalized * speed;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!isActive)
            return;

        // Verificar si impact� al jugador
        IDamageable damageable = collision.collider.GetComponentInParent<IDamageable>();
        if (damageable != null && collision.collider.CompareTag("Player"))
        {
            Vector3 hitDirection = (collision.transform.position - transform.position).normalized;

            DamageInfo damageInfo = new DamageInfo(
                damage,
                hitDirection,
                knockbackForce,
                applyKnockback,
                gameObject
            );

            damageable.TakeDamage(damageInfo);
        }

        ReturnToPool();
    }

    private void ReturnToPool()
    {
        if (!isActive)
            return;

        isActive = false;
        rb.linearVelocity = Vector3.zero;

        // Reproducir el sonido de impacto/expiraci�n en la posici�n actual.
        // Usa un AudioSource temporal para que no se corte al desactivar el proyectil.
        if (impactSound != null)
        {
            impactSound.PlayAtPoint(transform.position, impactMinDistance, impactMaxDistance);
        }

        if (explosionEffectPrefab != null)
        {
            VfxUtility.SpawnAutoDestroyingMultiEffect(explosionEffectPrefab, transform.position, explosionEffectPrefab.transform.rotation);
        }

        if (FireballPool.Instance != null)
        {
            FireballPool.Instance.Return(this);
        }
        else
        {
            gameObject.SetActive(false);
        }
    }
}