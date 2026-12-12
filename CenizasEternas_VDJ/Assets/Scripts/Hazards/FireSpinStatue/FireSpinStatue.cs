using UnityEngine;

/// <summary>
/// Estatua central que gira en sentido horario con 3 brazos de llamas.
/// Las llamas se activan/desactivan en ciclos. Contacto = daño al jugador.
/// 
/// SETUP:
/// - El GameObject raíz es la estatua que rota.
/// - Crear 3 GameObjects hijos (brazos) con BoxCollider (trigger) alargados.
///   Cada brazo debe estar orientado por su forward y posicionado en un Empty.
/// - Asignar los 3 transforms de brazos en flameArms[].
/// - Ajustar flameLength para escalar la longitud de los BoxColliders.
/// - La estatua es invulnerable (no implementa IDamageable).
/// 
/// JERARQUÍA ESPERADA:
/// FireSpinStatue (este script)
///   ├── FlameArm1 (BoxCollider trigger + visual de llama)
///   ├── FlameArm2 (BoxCollider trigger + visual de llama)
///   └── FlameArm3 (BoxCollider trigger + visual de llama)
/// </summary>
public class FireSpinStatue : MonoBehaviour
{
    [Header("Rotación")]
    [Tooltip("Velocidad de rotación en grados por segundo. Gira siempre en sentido horario.")]
    [SerializeField] private float rotationSpeed = 45f;

    [Header("Llamas")]
    [Tooltip("Los 3 brazos de llamas (GameObjects hijos con BoxCollider trigger).")]
    [SerializeField] private GameObject[] flameArms = new GameObject[3];

    [Tooltip("Longitud de las llamas. Escala el eje Z (forward) del BoxCollider de cada brazo.")]
    [SerializeField] private float flameLength = 5f;

    [Header("Ciclo de Llamas")]
    [Tooltip("Duración en que las llamas están activas (segundos).")]
    [SerializeField] private float flameOnDuration = 3f;

    [Tooltip("Duración en que las llamas están apagadas (segundos).")]
    [SerializeField] private float flameOffDuration = 2f;

    [Header("Daño")]
    [Tooltip("Daño al contacto (1 = un corazón).")]
    [SerializeField] private int damage = 1;

    [Tooltip("Fuerza de knockback aplicada al jugador.")]
    [SerializeField] private float knockbackForce = 10f;

    [Tooltip("Si se aplica knockback al contacto.")]
    [SerializeField] private bool applyKnockback = true;

    [Header("Audio (Opcional)")]
    [SerializeField] private SFXEmitter sfxEmitter;
    [SerializeField] private AudioEventSO flameOnSound;
    [SerializeField] private AudioEventSO flameOffSound;

    // ─── Estado interno ──────────────────────────────────────────

    private FlameArmTrigger[] armTriggers;
    private float flameCycleTimer;
    private bool flamesActive = true;

    // ─── Lifecycle ───────────────────────────────────────────────

    private void Start()
    {
        CacheArmTriggers();
        ApplyFlameLength();
        SetFlamesActive(true);
        flameCycleTimer = flameOnDuration;
    }

    private void OnEnable()
    {
        SubscribeToArmTriggers();
    }

    private void OnDisable()
    {
        UnsubscribeFromArmTriggers();
    }

    private void CacheArmTriggers()
    {
        armTriggers = new FlameArmTrigger[flameArms.Length];

        for (int i = 0; i < flameArms.Length; i++)
        {
            if (flameArms[i] == null)
                continue;

            FlameArmTrigger trigger = flameArms[i].GetComponent<FlameArmTrigger>();
            if (trigger == null)
            {
                Debug.LogWarning($"[FireSpinStatue] FlameArm[{i}] no tiene FlameArmTrigger.", flameArms[i]);
                continue;
            }

            armTriggers[i] = trigger;
        }

        SubscribeToArmTriggers();
    }

    private void SubscribeToArmTriggers()
    {
        if (armTriggers == null)
            return;

        for (int i = 0; i < armTriggers.Length; i++)
        {
            if (armTriggers[i] != null)
            {
                armTriggers[i].OnPlayerEntered += HandlePlayerHitByFlame;
            }
        }
    }

    private void UnsubscribeFromArmTriggers()
    {
        if (armTriggers == null)
            return;

        for (int i = 0; i < armTriggers.Length; i++)
        {
            if (armTriggers[i] != null)
            {
                armTriggers[i].OnPlayerEntered -= HandlePlayerHitByFlame;
            }
        }
    }

    private void Update()
    {
        UpdateRotation();
        UpdateFlameCycle();
    }

    // ─── Rotación ────────────────────────────────────────────────

    private void UpdateRotation()
    {
        // Sentido horario = rotación negativa en Y (visto desde arriba)
        transform.Rotate(Vector3.up, -rotationSpeed * Time.deltaTime, Space.World);
    }

    // ─── Ciclo de llamas ─────────────────────────────────────────

    private void UpdateFlameCycle()
    {
        flameCycleTimer -= Time.deltaTime;

        if (flameCycleTimer <= 0f)
        {
            flamesActive = !flamesActive;
            SetFlamesActive(flamesActive);

            flameCycleTimer = flamesActive ? flameOnDuration : flameOffDuration;
        }
    }

    private void SetFlamesActive(bool active)
    {
        for (int i = 0; i < flameArms.Length; i++)
        {
            if (flameArms[i] != null)
            {
                flameArms[i].SetActive(active);
            }
        }

        // Audio
        if (sfxEmitter != null)
        {
            if (active && flameOnSound != null)
            {
                sfxEmitter.Play(flameOnSound);
            }
            else if (!active && flameOffSound != null)
            {
                sfxEmitter.Play(flameOffSound);
            }
        }
    }

    // ─── Configuración de longitud ───────────────────────────────

    /// <summary>
    /// Escala los BoxColliders de los brazos según flameLength.
    /// Ajusta tanto el size como el center del BoxCollider para que
    /// la llama se extienda desde el brazo hacia adelante (forward).
    /// </summary>
    private void ApplyFlameLength()
    {
        for (int i = 0; i < flameArms.Length; i++)
        {
            if (flameArms[i] == null)
                continue;

            BoxCollider boxCollider = flameArms[i].GetComponent<BoxCollider>();
            if (boxCollider == null)
            {
                Debug.LogWarning($"[FireSpinStatue] FlameArm[{i}] no tiene BoxCollider.", flameArms[i]);
                continue;
            }

            // Escalar el collider a lo largo del eje Z (forward local del brazo)
            Vector3 size = boxCollider.size;
            size.z = flameLength;
            boxCollider.size = size;

            // Centrar el collider para que empiece en el origen del brazo
            Vector3 center = boxCollider.center;
            center.z = flameLength * 0.5f;
            boxCollider.center = center;
        }
    }

    // ─── Detección de daño ───────────────────────────────────────

    private void HandlePlayerHitByFlame(Collider playerCollider)
    {
        if (!flamesActive)
            return;

        IDamageable damageable = playerCollider.GetComponentInParent<IDamageable>();
        if (damageable == null || !damageable.IsAlive)
            return;

        // Dirección del knockback: desde la estatua hacia el jugador
        Vector3 hitDirection = (playerCollider.transform.position - transform.position).normalized;

        DamageInfo damageInfo = new DamageInfo(
            damage,
            hitDirection,
            knockbackForce,
            applyKnockback,
            gameObject
        );

        damageable.TakeDamage(damageInfo);
    }

    // ─── Debug ───────────────────────────────────────────────────

    private void OnDrawGizmos()
    {
        // Indicar la dirección de rotación
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, 0.3f);

        // Dibujar los brazos de llamas
        for (int i = 0; i < flameArms.Length; i++)
        {
            if (flameArms[i] == null)
                continue;

            Transform arm = flameArms[i].transform;
            float length = Application.isPlaying ? flameLength : flameLength;

            // Color según si las llamas están activas
            bool active = Application.isPlaying ? flamesActive : true;
            Gizmos.color = active
                ? new Color(1f, 0.4f, 0f, 0.6f)
                : new Color(0.5f, 0.5f, 0.5f, 0.3f);

            Vector3 start = arm.position;
            Vector3 end = arm.position + arm.forward * length;

            Gizmos.DrawLine(start, end);
            Gizmos.DrawWireSphere(end, 0.15f);

            // Dibujar el volumen del collider aproximado
            Gizmos.color = active
                ? new Color(1f, 0.2f, 0f, 0.15f)
                : new Color(0.5f, 0.5f, 0.5f, 0.1f);

            Vector3 center = start + arm.forward * (length * 0.5f);
            Vector3 cubeSize = new Vector3(0.5f, 0.5f, length);

            Matrix4x4 oldMatrix = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(center, arm.rotation, Vector3.one);
            Gizmos.DrawCube(Vector3.zero, cubeSize);
            Gizmos.matrix = oldMatrix;
        }

        // Flecha indicando sentido horario
        Gizmos.color = Color.cyan;
        float arrowRadius = 1f;
        int segments = 12;
        Vector3 prevPoint = transform.position + new Vector3(arrowRadius, 0.5f, 0f);

        for (int i = 1; i <= segments; i++)
        {
            // Sentido horario = ángulo negativo
            float angle = -(float)i / segments * 270f * Mathf.Deg2Rad;
            Vector3 point = transform.position + new Vector3(
                Mathf.Cos(angle) * arrowRadius,
                0.5f,
                Mathf.Sin(angle) * arrowRadius
            );
            Gizmos.DrawLine(prevPoint, point);
            prevPoint = point;
        }

        // Punta de flecha
        Gizmos.DrawWireSphere(prevPoint, 0.1f);
    }

    // ─── Validación en Editor ────────────────────────────────────

    private void OnValidate()
    {
        if (flameArms.Length != 3)
        {
            Debug.LogWarning("[FireSpinStatue] Se esperan exactamente 3 brazos de llamas.", this);
        }

        if (Application.isPlaying)
        {
            ApplyFlameLength();
        }
    }
}