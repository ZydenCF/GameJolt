using System;
using UnityEngine;

/// <summary>
/// Maneja todo el movimiento físico del jugador usando CharacterController.
/// Incluye sistema de knockback que se activa al recibir daño.
/// 
/// SISTEMA DE PLATAFORMAS MÓVILES:
/// Usa parenting simple - cuando el jugador está sobre una plataforma móvil,
/// se convierte en hijo de la plataforma. El CharacterController maneja el
/// movimiento local del jugador, y la plataforma arrastra al jugador automáticamente.
/// 
/// La plataforma DEBE moverse en FixedUpdate para evitar jitter.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerController))]
[RequireComponent(typeof(PlayerHealth))]
public class PlayerMotor : MonoBehaviour, IKnockbackable
{
    [Header("Movimiento")]
    [SerializeField] private float moveSpeed = 8f;
    [SerializeField] private float rotationSpeed = 10f;
    [Tooltip("Tiempo en segundos para alcanzar velocidad máxima desde 0.")]
    [SerializeField] private float accelerationTime = 0.1f;
    [Tooltip("Tiempo en segundos para detenerse desde velocidad máxima.")]
    [SerializeField] private float decelerationTime = 0.08f;

    [Header("Gravedad")]
    [SerializeField] private float gravity = -30f;
    [SerializeField] private float maxFallSpeed = -50f;

    [Header("Salto")]
    [SerializeField] private float jumpForce = 12f;
    [SerializeField] private int maxJumps = 2;
    [Tooltip("Tiempo después del salto donde se ignora el ground check.")]
    [SerializeField] private float jumpGroundingPreventionTime = 0.15f;

    [Header("Planeo")]
    [Tooltip("Velocidad de caída constante (en unidades/segundo) mientras se planea. Valor positivo: se aplica como negativo en Y.")]
    [SerializeField] private float glideFallSpeed = 2f;
    [Tooltip("Magia consumida por segundo mientras se planea. La magia es el único limitador del planeo.")]
    [SerializeField] private float glideMagicDrainRate = 15f;

    [Header("Knockback")]
    [Tooltip("Duración del estado de knockback.")]
    [SerializeField] private float knockbackDuration = 0.3f;

    [Header("Detección de Suelo")]
    [SerializeField] private float groundCheckDistance = 0.2f;
    [SerializeField] private LayerMask groundLayer;

    public event Action OnLanded;
    public event Action OnBecameAirborne;
    public event Action<float> OnBounced;
    public event Action OnKnockbackStarted;
    public event Action OnKnockbackFinished;
    public event Action OnJumped;
    public event Action OnDoubleJumped;

    private CharacterController characterController;
    private PlayerController playerController;
    private PlayerDash playerDash;
    private PlayerHealth playerHealth;
    private MagicSystem magicSystem;
    private Transform cameraTransform;
    private Transform originalParent;

    private Vector3 currentVelocity;
    private Vector3 horizontalVelocity;
    private float verticalVelocity;
    private int jumpCount;
    private bool wasGrounded;
    private bool isGliding;

    // Sistema anti-regrounding post-salto
    private float timeSinceJump;
    private bool isInJumpGracePeriod;

    // Plataforma móvil - sistema de parenting simple
    private Transform currentPlatform;
    private bool isOnMovingPlatform;

    // Bounce platform tracking
    private Collider lastGroundCollider;

    // Cache de aceleración
    private float accelerationRate;
    private float decelerationRate;

    // Penalización de movimiento (ej: telekinesis hold)
    private float activeSpeedMultiplier = 1f;
    private float activeJumpMultiplier = 1f;

    // Knockback
    private bool isInKnockback;
    private float knockbackTimer;
    private Vector3 knockbackVelocity;

    public bool IsGrounded { get; private set; }
    public float VerticalVelocity => verticalVelocity;
    public int JumpCount => jumpCount;
    public Vector3 CurrentVelocity => currentVelocity;
    public bool IsInKnockback => isInKnockback;

    /// <summary>
    /// True solo cuando el jugador está en el suelo Y tiene velocidad
    /// horizontal real -- a diferencia de IsGrounded, que también es true
    /// parado quieto (o siendo arrastrado por una plataforma móvil sin
    /// input propio). Pensado para VFX que solo deben verse mientras el
    /// jugador se mueve activamente (ej: humo/polvo de pasos al correr).
    /// </summary>
    public bool IsActivelyMoving
    {
        get
        {
            if (isInKnockback)
                return false;

            if (playerController.CurrentState == PlayerController.PlayerState.Dashing ||
                playerController.CurrentState == PlayerController.PlayerState.Dead)
                return false;

            return IsGrounded && horizontalVelocity.sqrMagnitude > 0.01f;
        }
    }

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        playerController = GetComponent<PlayerController>();
        playerHealth = GetComponent<PlayerHealth>();
        playerDash = GetComponent<PlayerDash>();
        originalParent = transform.parent;

        accelerationRate = accelerationTime > 0f ? moveSpeed / accelerationTime : moveSpeed * 100f;
        decelerationRate = decelerationTime > 0f ? moveSpeed / decelerationTime : moveSpeed * 100f;
    }

    private void Start()
    {
        if (Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        // Cacheado en Start para asegurar que el singleton ya esté inicializado
        magicSystem = MagicSystem.Instance;
    }

    private void OnEnable()
    {
        playerHealth.OnDamaged += HandleDamage;
    }

    private void OnDisable()
    {
        playerHealth.OnDamaged -= HandleDamage;
    }

    private void Update()
    {
        UpdateJumpGracePeriod();
        CheckGrounded();

        // Muerto: solo aplicar gravedad para que no flote, sin movimiento ni rotación
        if (playerController.CurrentState == PlayerController.PlayerState.Dead)
        {
            HandleGravity();
            ApplyMovement();
            return;
        }

        if (isInKnockback)
        {
            UpdateKnockback();
            return;
        }

        // Sin control de gameplay (cinemática o vuelo del TorchProjectile):
        // congelar movimiento horizontal y glide, manteniendo la gravedad
        // para que el jugador se asiente en el suelo y no quede flotando.
        // Sin esta guarda, el motor seguiría leyendo MoveInput y movería al
        // jugador a ciegas mientras la cámara está en otro lado.
        if (!playerController.IsGameplayActive)
        {
            // En pausa (timeScale = 0) no tocar nada: el juego ya está congelado
            // y hay que preservar el momentum y el glide para el resume.
            if (Time.timeScale == 0f)
                return;

            StopGliding();

            horizontalVelocity = Vector3.zero;
            HandleGravity();
            ApplyMovement();
            return;
        }

        HandleGravity();
        HandleHorizontalMovement();
        HandleGlide();
        HandleRotation();
        ApplyMovement();
    }

    // ─── Knockback ───────────────────────────────────────────────

    private void HandleDamage(DamageInfo damageInfo)
    {
        if (!damageInfo.ApplyKnockback)
            return;

        ApplyKnockback(damageInfo.HitDirection, damageInfo.KnockbackForce);
    }

    /// <summary>
    /// Aplica knockback al jugador. Implementación de IKnockbackable.
    /// </summary>
    public void ApplyKnockback(Vector3 direction, float force)
    {
        if (isInKnockback)
            return;

        isInKnockback = true;
        knockbackTimer = knockbackDuration;

        // Calcular velocidad de knockback
        Vector3 knockbackDirection = direction.normalized;
        knockbackDirection.y = 0f; // Mantener knockback horizontal
        knockbackDirection.Normalize();

        // Añadir componente vertical para que el knockback se sienta mejor
        knockbackVelocity = knockbackDirection * force;
        knockbackVelocity.y = force * 0.3f; // Pequeño impulso hacia arriba

        // Desparentar de plataforma si estamos en una
        if (isOnMovingPlatform)
        {
            UnparentFromPlatform();
        }

        // Notificar al controller para cambiar de estado
        playerController.EnterKnockback();
        playerHealth.ShowDamageVisual();

        OnKnockbackStarted?.Invoke();
    }

    private void UpdateKnockback()
    {
        knockbackTimer -= Time.deltaTime;

        // Aplicar gravedad durante knockback
        knockbackVelocity.y += gravity * Time.deltaTime;
        knockbackVelocity.y = Mathf.Max(knockbackVelocity.y, maxFallSpeed);

        // Reducir velocidad horizontal gradualmente
        float horizontalDamping = 5f;
        knockbackVelocity.x = Mathf.Lerp(knockbackVelocity.x, 0f, horizontalDamping * Time.deltaTime);
        knockbackVelocity.z = Mathf.Lerp(knockbackVelocity.z, 0f, horizontalDamping * Time.deltaTime);

        // Aplicar movimiento
        characterController.Move(knockbackVelocity * Time.deltaTime);

        if (knockbackTimer <= 0f)
        {
            EndKnockback();
        }
    }

    private void EndKnockback()
    {
        isInKnockback = false;
        knockbackVelocity = Vector3.zero;

        // Transferir la velocidad vertical restante
        verticalVelocity = knockbackVelocity.y;
        horizontalVelocity = Vector3.zero;

        playerHealth.HideDamageVisual();

        OnKnockbackFinished?.Invoke();
    }

    // ─── Sistema anti-regrounding ────────────────────────────────

    private void UpdateJumpGracePeriod()
    {
        if (!isInJumpGracePeriod)
            return;

        timeSinceJump += Time.deltaTime;

        if (timeSinceJump >= jumpGroundingPreventionTime)
        {
            isInJumpGracePeriod = false;
        }
    }

    // ─── Detección de suelo ──────────────────────────────────────

    private void CheckGrounded()
    {
        wasGrounded = IsGrounded;

        if (isInJumpGracePeriod)
        {
            IsGrounded = false;

            if (wasGrounded)
            {
                HandleLeaveGround();
            }
            return;
        }

        Vector3 origin = transform.position + Vector3.up * characterController.radius;
        bool hitGround = Physics.SphereCast(
            origin,
            characterController.radius * 0.9f,
            Vector3.down,
            out RaycastHit hit,
            groundCheckDistance + characterController.radius,
            groundLayer,
            QueryTriggerInteraction.Ignore
        );

        IsGrounded = hitGround && verticalVelocity <= 0.1f;

        // Transiciones
        if (IsGrounded && !wasGrounded)
        {
            HandleLanding(hit);
        }
        else if (!IsGrounded && wasGrounded)
        {
            HandleLeaveGround();
        }

        // Actualizar plataforma y bounce check
        if (IsGrounded && hit.collider != null)
        {
            CheckForBouncePlatformStep(hit);
            HandlePlatformParenting(hit.collider.transform);
        }
        else if (!IsGrounded)
        {
            // Desparentar si dejamos el suelo
            if (isOnMovingPlatform)
            {
                UnparentFromPlatform();
            }
            lastGroundCollider = null;
        }

        // Estabilizar velocidad vertical en suelo
        if (IsGrounded && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }
    }

    private void CheckForBouncePlatformStep(RaycastHit hit)
    {
        if (hit.collider == lastGroundCollider)
            return;

        if (hit.collider.TryGetComponent<IBouncePlatform>(out IBouncePlatform bouncePlatform))
        {
            float bounceForce = bouncePlatform.GetBounceForce();
            ApplyBounce(bounceForce);
            OnBounced?.Invoke(bounceForce);
        }

        lastGroundCollider = hit.collider;
    }

    private void HandleLanding(RaycastHit hit)
    {
        jumpCount = 0;
        StopGliding();

        if (hit.collider.TryGetComponent<IBouncePlatform>(out IBouncePlatform bouncePlatform))
        {
            float bounceForce = bouncePlatform.GetBounceForce();
            ApplyBounce(bounceForce);
            OnBounced?.Invoke(bounceForce);
            lastGroundCollider = hit.collider;
            return;
        }

        lastGroundCollider = hit.collider;
        OnLanded?.Invoke();
    }

    private void HandleLeaveGround()
    {
        lastGroundCollider = null;

        if (jumpCount == 0)
        {
            jumpCount = 1;
        }

        OnBecameAirborne?.Invoke();
    }

    // ─── Plataformas móviles - Parenting ─────────────────────────

    private void HandlePlatformParenting(Transform groundTransform)
    {
        bool isMovingPlatform = groundTransform.CompareTag("MovingPlatform");

        if (isMovingPlatform)
        {
            if (currentPlatform != groundTransform)
            {
                // Nueva plataforma - emparentar
                ParentToPlatform(groundTransform);
            }
        }
        else
        {
            // No es plataforma móvil - desparentar si estábamos en una
            if (isOnMovingPlatform)
            {
                UnparentFromPlatform();
            }
        }
    }

    private void ParentToPlatform(Transform platform)
    {
        if (isOnMovingPlatform && currentPlatform == platform)
            return;

        currentPlatform = platform;
        isOnMovingPlatform = true;
        transform.SetParent(platform);
    }

    private void UnparentFromPlatform()
    {
        if (!isOnMovingPlatform)
            return;

        transform.SetParent(originalParent);
        currentPlatform = null;
        isOnMovingPlatform = false;

    }

    // ─── Movimiento horizontal ───────────────────────────────────

    private void HandleHorizontalMovement()
    {
        if (playerController.CurrentState == PlayerController.PlayerState.Dashing)
            return;

        Vector2 input = InputManager.Instance.MoveInput;
        Vector3 targetDirection = CalculateMoveDirection(input);

        float targetSpeed = targetDirection.sqrMagnitude > 0.01f ? moveSpeed * activeSpeedMultiplier : 0f;
        float currentSpeed = horizontalVelocity.magnitude;

        float rate = targetSpeed > currentSpeed ? accelerationRate : decelerationRate;
        float newSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, rate * Time.deltaTime);

        if (targetDirection.sqrMagnitude > 0.01f)
        {
            horizontalVelocity = targetDirection.normalized * newSpeed;
        }
        else if (horizontalVelocity.sqrMagnitude > 0.01f)
        {
            horizontalVelocity = horizontalVelocity.normalized * newSpeed;
        }
        else
        {
            horizontalVelocity = Vector3.zero;
        }
    }

    private Vector3 CalculateMoveDirection(Vector2 input)
    {
        if (input.sqrMagnitude < 0.01f)
            return Vector3.zero;

        if (cameraTransform == null)
            return new Vector3(input.x, 0f, input.y);

        Vector3 cameraForward = cameraTransform.forward;
        Vector3 cameraRight = cameraTransform.right;

        cameraForward.y = 0f;
        cameraRight.y = 0f;
        cameraForward.Normalize();
        cameraRight.Normalize();

        return (cameraForward * input.y + cameraRight * input.x);
    }

    // ─── Rotación ────────────────────────────────────────────────

    private void HandleRotation()
    {
        if (playerController.CurrentState == PlayerController.PlayerState.Dashing)
            return;

        if (playerController.IsAiming && cameraTransform != null)
        {
            Vector3 aimDirection = cameraTransform.forward;
            aimDirection.y = 0f;
            aimDirection.Normalize();

            if (aimDirection.sqrMagnitude > 0.01f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(aimDirection);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
            }
            return;
        }

        if (horizontalVelocity.sqrMagnitude < 0.01f)
            return;

        Quaternion moveRotation = Quaternion.LookRotation(horizontalVelocity.normalized);
        transform.rotation = Quaternion.Slerp(transform.rotation, moveRotation, rotationSpeed * Time.deltaTime);
    }

    // ─── Gravedad ────────────────────────────────────────────────

    private void HandleGravity()
    {
        if (playerController.CurrentState == PlayerController.PlayerState.Dashing)
            return;

        if (isGliding)
            return;

        // Aplicar gravedad normalmente - el parenting se encarga de la plataforma
        verticalVelocity += gravity * Time.deltaTime;
        verticalVelocity = Mathf.Max(verticalVelocity, maxFallSpeed);
    }

    // ─── Salto ───────────────────────────────────────────────────

    public bool TryJump()
    {
        if (jumpCount >= maxJumps)
            return false;

        bool isDoubleJump = jumpCount > 0;

        verticalVelocity = jumpForce * activeJumpMultiplier;
        jumpCount++;
        StopGliding();

        isInJumpGracePeriod = true;
        timeSinceJump = 0f;

        // Desparentar al saltar
        if (isOnMovingPlatform)
        {
            UnparentFromPlatform();
        }

        if (isDoubleJump)
            OnDoubleJumped?.Invoke();
        else
            OnJumped?.Invoke();

        return true;
    }

    // ─── Planeo ──────────────────────────────────────────────────

    private void HandleGlide()
    {
        bool shouldGlide = playerController.CurrentState == PlayerController.PlayerState.Gliding;

        // Entrada al estado
        if (shouldGlide && !isGliding)
        {
            isGliding = true;
        }
        // Salida del estado: notificar al MagicSystem para permitir regeneración
        else if (!shouldGlide && isGliding)
        {
            StopGliding();
            return;
        }

        if (!isGliding)
            return;

        // Drain continuo de magia. Si se agota, CanGlide() devolverá false en el
        // próximo EvaluateState y el PlayerController nos sacará a Falling.
        magicSystem.TryDrain(glideMagicDrainRate);

        // Caída lenta constante: sobrescribe la gravedad acumulada en HandleGravity()
        verticalVelocity = -glideFallSpeed;
    }

    /// <summary>
    /// Corta el planeo notificando siempre al MagicSystem.
    /// Nunca asignar isGliding = false directamente: sin StopDrain() el
    /// MagicSystem queda con isDraining atascado, la magia no regenera y el
    /// HUD no recibe más cambios (la barra queda visible).
    /// </summary>
    private void StopGliding()
    {
        if (!isGliding)
            return;

        isGliding = false;
        magicSystem.StopDrain();
    }

    // ─── Aplicar movimiento final ────────────────────────────────

    private void ApplyMovement()
    {
        if (playerController.CurrentState == PlayerController.PlayerState.Dashing)
            return;

        currentVelocity = horizontalVelocity + Vector3.up * verticalVelocity;
        Vector3 movement = currentVelocity * Time.deltaTime;

        if (movement.sqrMagnitude > 0.00001f)
        {
            characterController.Move(movement);
        }
    }

    // ─── API para otros sistemas ─────────────────────────────────

    /// <summary>
    /// Aplica penalización de movimiento (velocidad y salto).
    /// Los multiplicadores van de 0 a 1 (ej: 0.5 = 50% de la velocidad/salto original).
    /// </summary>
    public void SetMovementPenalty(float speedMultiplier, float jumpMultiplier)
    {
        activeSpeedMultiplier = Mathf.Clamp01(speedMultiplier);
        activeJumpMultiplier = Mathf.Clamp01(jumpMultiplier);
    }

    /// <summary>
    /// Restaura la velocidad y salto a sus valores normales (multiplicador = 1).
    /// </summary>
    public void ClearMovementPenalty()
    {
        activeSpeedMultiplier = 1f;
        activeJumpMultiplier = 1f;
    }

    public void ApplyVerticalImpulse(float force)
    {
        verticalVelocity = force;
        isInJumpGracePeriod = true;
        timeSinceJump = 0f;

        if (isOnMovingPlatform)
        {
            UnparentFromPlatform();
        }
    }

    /// <summary>
    /// Aplica el bounce de una plataforma de rebote.
    /// Si el jugador está dasheando, preserva el momentum horizontal con boost.
    /// </summary>
    private void ApplyBounce(float bounceForce)
    {
        verticalVelocity = bounceForce;
        jumpCount = 1;

        // Detectar si estamos dasheando y preservar momentum horizontal
        if (playerDash != null && playerDash.IsDashing)
        {
            // Preservar la velocidad horizontal del dash con un boost
            Vector3 dashVelocity = playerDash.DashDirection * playerDash.DashSpeed;
            horizontalVelocity = dashVelocity * 1.2f;

            // Cancelar el dash para que no mantenga invulnerabilidad en el aire
            playerDash.CancelDash();
        }
        else
        {
            // Bounce normal, resetear horizontal velocity
            horizontalVelocity = Vector3.zero;
        }

        if (isOnMovingPlatform)
        {
            UnparentFromPlatform();
        }
    }

    public void StopHorizontalMovement()
    {
        horizontalVelocity = Vector3.zero;
    }

    public void StopAllVelocity()
    {
        horizontalVelocity = Vector3.zero;
        verticalVelocity = 0f;
    }

    public void MoveDirectly(Vector3 motion)
    {
        characterController.Move(motion);
    }

    public Vector3 GetMoveDirectionOrForward()
    {
        Vector2 input = InputManager.Instance.MoveInput;
        Vector3 direction = CalculateMoveDirection(input);

        if (direction.sqrMagnitude > 0.01f)
            return direction.normalized;

        return transform.forward;
    }
}