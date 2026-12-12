using UnityEngine;

/// <summary>
/// Componente centralizado de animación del jugador.
/// Único componente que habla con el Animator. Escucha eventos de PlayerController,
/// PlayerCombat y TelekinesisSystem, y traduce esos eventos en parámetros del Animator.
///
/// ARQUITECTURA DE LAYERS:
/// - Base Layer: locomoción y estados de cuerpo entero (Idle, Walk, Jump, Dash, Land, etc).
/// - Upper Body Layer: animaciones que se superponen al movimiento (combos melee, air attack,
///   telekinesis aim, push). Su weight se lerpea entre 0 y 1 según si hay alguna "razón"
///   activa (estás apuntando O estás atacando).
///
/// El weight se lerpea en Update — es la única lógica de polling permitida en este componente.
/// El resto es 100% event-driven.
///
/// SETUP:
/// 1. Añadir al GameObject root del jugador (junto a PlayerController, Motor, etc).
/// 2. Asignar la referencia al Animator del modelo 3D (típicamente un hijo).
/// 3. Configurar upperBodyLayerIndex con el índice de la layer "Upper Body" del Animator Controller.
/// 4. Agregar Animation Event al final de la animación de Landing llamando a OnLandingAnimEnd().
/// </summary>
[RequireComponent(typeof(PlayerController))]
[RequireComponent(typeof(PlayerCombat))]
public class PlayerAnimator : MonoBehaviour
{
    [Header("Referencias")]
    [Tooltip("Animator del modelo 3D del jugador (típicamente en un GameObject hijo).")]
    [SerializeField] private Animator animator;

    [Header("Upper Body Layer")]
    [Tooltip("Índice de la layer 'Upper Body' en el Animator Controller. Default: 1.")]
    [SerializeField] private int upperBodyLayerIndex = 1;

    [Tooltip("Velocidad del lerp del weight de la upper body layer al activar/desactivar aiming o atacar.")]
    [SerializeField] private float layerWeightLerpSpeed = 10f;

    // ─── Referencias a sub-sistemas ──────────────────────────────
    private PlayerController playerController;
    private PlayerCombat combat;
    private TelekinesisSystem telekinesis;

    // ─── Hashes de parámetros (cacheados para evitar allocations) ─
    // Triggers main layer
    private static readonly int HashLaunch = Animator.StringToHash("Launch");
    private static readonly int HashDoubleJump = Animator.StringToHash("DoubleJump");
    private static readonly int HashDash = Animator.StringToHash("Dash");
    private static readonly int HashLand = Animator.StringToHash("Land");

    // Triggers upper body layer
    private static readonly int HashAttack1 = Animator.StringToHash("Attack1");
    private static readonly int HashAttack2 = Animator.StringToHash("Attack2");
    private static readonly int HashAirAttack = Animator.StringToHash("AirAttack");
    private static readonly int HashPush = Animator.StringToHash("Push");

    // Bools main layer
    private static readonly int HashIsMoving = Animator.StringToHash("IsMoving");
    private static readonly int HashIsFalling = Animator.StringToHash("IsFalling");
    private static readonly int HashIsGliding = Animator.StringToHash("IsGliding");

    // Bool upper body layer (necesario para distinguir aim de attack en el grafo)
    private static readonly int HashIsAiming = Animator.StringToHash("IsAiming");

    // Estado base de locomoción — usado para el snap directo de ForceIdleState.
    private static readonly int HashIdleState = Animator.StringToHash("Idle");

    // La Base Layer (locomoción) es siempre la layer 0 del Animator Controller.
    private const int BaseLayerIndex = 0;

    // ─── Estado del lerp de la upper body layer ──────────────────
    private float currentUpperBodyWeight;
    private float targetUpperBodyWeight;

    // Razones independientes para mantener la upper body layer activa.
    // El weight target será 1 si CUALQUIERA de las dos es true, 0 si ambas son false.
    private bool aimingActive;
    private bool attackingActive;

    private void Awake()
    {
        playerController = GetComponent<PlayerController>();
        combat = GetComponent<PlayerCombat>();
        telekinesis = GetComponent<TelekinesisSystem>();

        // Validación de referencias
        if (animator == null)
        {
            Debug.LogError($"[PlayerAnimator] Animator no asignado en {gameObject.name}. Asignar la referencia al Animator del modelo 3D.", this);
            enabled = false;
            return;
        }

        // Inicializar el weight de la upper body en 0
        currentUpperBodyWeight = 0f;
        targetUpperBodyWeight = 0f;
        animator.SetLayerWeight(upperBodyLayerIndex, 0f);
    }

    private void OnEnable()
    {
        // PlayerController
        playerController.OnPlayerStateChanged += HandlePlayerStateChanged;
        playerController.OnAimingChanged += HandleAimingChanged;

        // PlayerCombat: ahora sí necesitamos los eventos de fin para bajar el weight
        combat.OnAttackStarted += HandleAttackStarted;
        combat.OnAttackFinished += HandleAttackFinished;
        combat.OnAirAttackStarted += HandleAirAttackStarted;
        combat.OnAirAttackFinished += HandleAirAttackFinished;

        // TelekinesisSystem (puede no existir si el jugador no tiene telekinesis configurada)
        if (telekinesis != null)
        {
            telekinesis.OnObjectThrown += HandleObjectThrown;
        }
    }

    private void OnDisable()
    {
        if (playerController != null)
        {
            playerController.OnPlayerStateChanged -= HandlePlayerStateChanged;
            playerController.OnAimingChanged -= HandleAimingChanged;
        }

        if (combat != null)
        {
            combat.OnAttackStarted -= HandleAttackStarted;
            combat.OnAttackFinished -= HandleAttackFinished;
            combat.OnAirAttackStarted -= HandleAirAttackStarted;
            combat.OnAirAttackFinished -= HandleAirAttackFinished;
        }

        if (telekinesis != null)
        {
            telekinesis.OnObjectThrown -= HandleObjectThrown;
        }
    }

    private void Update()
    {
        UpdateUpperBodyLayerWeight();
    }

    // ─── Lerp del Upper Body Layer Weight ────────────────────────

    /// <summary>
    /// Lerpea el weight de la upper body layer hacia el target.
    /// Solo aplica SetLayerWeight si el weight cambió, para evitar llamadas innecesarias.
    /// </summary>
    private void UpdateUpperBodyLayerWeight()
    {
        // Early-out si ya alcanzamos el target
        if (Mathf.Approximately(currentUpperBodyWeight, targetUpperBodyWeight))
            return;

        currentUpperBodyWeight = Mathf.MoveTowards(
            currentUpperBodyWeight,
            targetUpperBodyWeight,
            layerWeightLerpSpeed * Time.deltaTime
        );

        animator.SetLayerWeight(upperBodyLayerIndex, currentUpperBodyWeight);
    }

    /// <summary>
    /// Recalcula el weight target según las razones activas.
    /// Cualquiera de las razones (aim, attack) activa la layer; ambas inactivas la desactiva.
    /// </summary>
    private void RefreshUpperBodyTargetWeight()
    {
        targetUpperBodyWeight = (aimingActive || attackingActive) ? 1f : 0f;
    }

    // ─── Handlers de PlayerController ────────────────────────────

    /// <summary>
    /// Maneja todas las transiciones de estado del jugador.
    /// Mapea cada estado a sus bools/triggers correspondientes y detecta landing.
    /// </summary>
    private void HandlePlayerStateChanged(PlayerController.PlayerState previousState, PlayerController.PlayerState newState)
    {
        // Detectar landing: estado aéreo previo → Idle/Moving
        if (IsAirborneState(previousState) && IsGroundedState(newState))
        {
            animator.SetTrigger(HashLand);
        }

        // Resetear todos los bools de loop primero, luego activar el correcto
        animator.SetBool(HashIsMoving, false);
        animator.SetBool(HashIsFalling, false);
        animator.SetBool(HashIsGliding, false);

        // Aplicar parámetros según el nuevo estado
        switch (newState)
        {
            case PlayerController.PlayerState.Idle:
                // Idle es el estado por defecto: ningún bool activo
                break;

            case PlayerController.PlayerState.Moving:
                animator.SetBool(HashIsMoving, true);
                break;

            case PlayerController.PlayerState.Jumping:
                Debug.Log("[PlayerAnimator] SetTrigger: Launch");
                animator.SetTrigger(HashLaunch);
                break;

            case PlayerController.PlayerState.DoubleJumping:
                animator.SetTrigger(HashDoubleJump);
                break;

            case PlayerController.PlayerState.Falling:
                Debug.Log("[PlayerAnimator] SetBool: IsFalling = true");
                animator.SetBool(HashIsFalling, true);
                break;

            case PlayerController.PlayerState.Gliding:
                animator.SetBool(HashIsGliding, true);
                break;

            case PlayerController.PlayerState.Dashing:
                Debug.Log("[PlayerAnimator] SetTrigger: Dash");
                animator.SetTrigger(HashDash);
                break;

                // Knockback, Dead: no requieren bools (la animación se manejaría aparte si la hubiera)
        }
        Debug.Log($"[PlayerAnimator] Estado: {previousState} → {newState} | IsMoving={animator.GetBool(HashIsMoving)}");

    }

    /// <summary>
    /// Maneja el cambio del modo de apuntado (telekinesis).
    /// Marca aiming como razón activa, refresca el target del weight,
    /// y actualiza el bool IsAiming para que el grafo de la upper body
    /// pueda distinguir entre apuntar y atacar.
    /// </summary>
    private void HandleAimingChanged(bool isAiming)
    {
        aimingActive = isAiming;
        animator.SetBool(HashIsAiming, isAiming);
        RefreshUpperBodyTargetWeight();
    }

    // ─── Handlers de PlayerCombat ────────────────────────────────

    /// <summary>
    /// Dispara el trigger correspondiente al paso del combo activo.
    /// El combo step se lee del PlayerCombat (1, 2 o 3).
    /// Activa la razón "attacking" para subir el weight de la upper body.
    /// </summary>
    private void HandleAttackStarted()
    {
        attackingActive = true;
        RefreshUpperBodyTargetWeight();

        int comboStep = combat.CurrentComboStep;

        switch (comboStep)
        {
            case 1:
                animator.SetTrigger(HashAttack1);
                break;
            case 2:
                animator.SetTrigger(HashAttack2);
                break;
            default:
                Debug.LogWarning($"[PlayerAnimator] Combo step inválido recibido: {comboStep}", this);
                break;
        }
    }

    /// <summary>
    /// El combo terminó (ya sea por finisher, por timeout de ventana, o reset).
    /// Solo desactiva la razón si ya no estamos en air attack tampoco.
    /// </summary>
    private void HandleAttackFinished()
    {
        // Verificar que combat realmente esté ocioso (puede haber un air attack en curso simultáneo)
        if (!combat.IsAttacking)
        {
            attackingActive = false;
            RefreshUpperBodyTargetWeight();
        }
    }

    private void HandleAirAttackStarted()
    {
        attackingActive = true;
        RefreshUpperBodyTargetWeight();

        animator.SetTrigger(HashAirAttack);
    }

    private void HandleAirAttackFinished()
    {
        // Verificar que combat realmente esté ocioso (raro pero posible que el combo siga)
        if (!combat.IsAttacking)
        {
            attackingActive = false;
            RefreshUpperBodyTargetWeight();
        }
    }

    // ─── Handlers de TelekinesisSystem ───────────────────────────

    /// <summary>
    /// Dispara el trigger de Push en la upper body layer cuando se lanza un objeto.
    /// La layer ya estará en weight 1 (estamos apuntando), así que Push se ve directamente.
    /// </summary>
    private void HandleObjectThrown()
    {
        animator.SetTrigger(HashPush);
    }

    // ─── Animation Events ────────────────────────────────────────

    /// <summary>
    /// Llamado vía Animation Event al final de la animación LandingAnim.
    /// Resuelve si volver a Idle o Walk basándose en el input actual.
    /// 
    /// SETUP: Agregar Animation Event en el último frame de LandingAnim
    /// llamando a este método (sin parámetros).
    /// </summary>
    public void OnLandingAnimEnd()
    {
        // Leer el input actual para decidir Idle vs Moving
        Vector2 moveInput = InputManager.Instance.MoveInput;
        bool hasMovementInput = moveInput.sqrMagnitude > 0.01f;

        animator.SetBool(HashIsMoving, hasMovementInput);
    }

    // ─── API pública ────────────────────────────────────────────

    /// <summary>
    /// Fuerza al Animator al estado Idle: resetea los bools de locomoción, limpia
    /// los triggers encolados de la base layer, hace un snap directo al estado
    /// Idle y baja el weight de la upper body layer. Útil cuando el jugador es
    /// detenido o reubicado externamente (tutoriales, cinemáticas, respawn) y el
    /// Animator se queda en un estado incorrecto porque no recibió el cambio de
    /// estado normal.
    ///
    /// El snap con Animator.Play es imprescindible para el respawn tras morir
    /// cayendo: FallingAnim no tiene transición de salida por IsFalling=false
    /// (solo sale por el trigger Land o hacia FloatAnim), así que sin el Play el
    /// personaje reaparecería pegado en la animación de caída.
    /// </summary>
    public void ForceIdleState()
    {
        animator.SetBool(HashIsMoving, false);
        animator.SetBool(HashIsFalling, false);
        animator.SetBool(HashIsGliding, false);
        animator.SetBool(HashIsAiming, false);

        // Limpiar triggers de la base layer que pudieran estar encolados: un
        // Land/Launch/Dash pendiente sacaría al Animator de Idle apenas se fuerza.
        animator.ResetTrigger(HashLaunch);
        animator.ResetTrigger(HashDoubleJump);
        animator.ResetTrigger(HashDash);
        animator.ResetTrigger(HashLand);

        // Snap directo al estado Idle de la Base Layer (única forma de salir de
        // FallingAnim cuando no se disparó Land, ej: morir en el aire).
        animator.Play(HashIdleState, BaseLayerIndex, 0f);

        aimingActive = false;
        attackingActive = false;
        RefreshUpperBodyTargetWeight();
    }

    // ─── Utilidades ──────────────────────────────────────────────

    /// <summary>
    /// Estados considerados aéreos para la detección de landing.
    /// AirAttacking ya no existe como estado (ahora es flag en PlayerCombat).
    /// </summary>
    private bool IsAirborneState(PlayerController.PlayerState state)
    {
        return state == PlayerController.PlayerState.Jumping
            || state == PlayerController.PlayerState.DoubleJumping
            || state == PlayerController.PlayerState.Falling
            || state == PlayerController.PlayerState.Gliding;
    }

    /// <summary>
    /// Estados considerados de suelo para la detección de landing.
    /// </summary>
    private bool IsGroundedState(PlayerController.PlayerState state)
    {
        return state == PlayerController.PlayerState.Idle
            || state == PlayerController.PlayerState.Moving;
    }
}