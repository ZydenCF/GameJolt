using System;
using UnityEngine;

/// <summary>
/// State machine central del jugador.
/// Define los estados posibles y coordina los sub-sistemas (Motor, Combat, Dash, Telekinesis).
/// No ejecuta lógica de movimiento ni combate directamente, solo decide qué estado está activo
/// y delega la ejecución a cada componente especializado.
/// 
/// FLAGS PARALELOS (no estados exclusivos):
/// - Aiming (telekinesis): el jugador puede estar en Moving, Idle, Falling, etc. mientras apunta.
/// - Attacking / AirAttacking: el combate corre en una upper body layer del Animator,
///   por lo que el jugador puede caminar/correr/saltar mientras ejecuta el combo melee.
///   El estado de combate vive en PlayerCombat (IsAttacking).
/// 
/// Esto permite que los sub-sistemas (audio, animación) reaccionen al movimiento
/// sin importar si está apuntando o atacando.
/// </summary>
[RequireComponent(typeof(PlayerMotor))]
[RequireComponent(typeof(PlayerCombat))]
[RequireComponent(typeof(PlayerDash))]
[RequireComponent(typeof(PlayerHealth))]
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    public enum PlayerState
    {
        Idle,
        Moving,
        Jumping,
        DoubleJumping,
        Falling,
        Gliding,
        Dashing,
        Knockback,
        Dead
    }

    /// <summary>
    /// Se dispara cada vez que cambia el estado del jugador.
    /// Parámetros: (estadoAnterior, estadoNuevo).
    /// </summary>
    public event Action<PlayerState, PlayerState> OnPlayerStateChanged;

    /// <summary>
    /// Se dispara cuando el modo de apuntado (telekinesis) cambia.
    /// Parámetro: true = activado, false = desactivado.
    /// </summary>
    public event Action<bool> OnAimingChanged;

    private PlayerState currentState = PlayerState.Idle;
    private PlayerState previousState = PlayerState.Idle;
    private bool isAiming;

    private PlayerMotor motor;
    private PlayerCombat combat;
    private PlayerDash dash;
    private PlayerHealth health;
    private InputManager inputManager;
    private TelekinesisUnlockManager telekinesisUnlock;

    private bool isGameplayActive = true;

    // Freeze externo (ej: TorchProjectile en vuelo). A diferencia del gate por
    // GameState, debe sobrevivir a pausa/resume y al respawn: solo lo levanta
    // el sistema que lo puso, llamando SetGameplayActive(true).
    private bool isExternallyFrozen;

    // Flag para bloquear el toggle normal de telekinesis (ej: Apallimay en hold forzado)
    private bool isTelekinesisToggleBlocked;

    public PlayerState CurrentState => currentState;
    public PlayerState PreviousState => previousState;

    /// <summary>Indica si el jugador está en el suelo.</summary>
    public bool IsGrounded => motor.IsGrounded;

    /// <summary>Indica si el jugador está en cualquier estado aéreo.</summary>
    public bool IsAirborne => currentState == PlayerState.Jumping
                           || currentState == PlayerState.DoubleJumping
                           || currentState == PlayerState.Falling
                           || currentState == PlayerState.Gliding;

    /// <summary>Indica si el jugador está en modo de apuntado (telekinesis). Flag paralelo al estado base.</summary>
    public bool IsAiming => isAiming;

    /// <summary>Indica si el jugador puede recibir daño (false durante dash).</summary>
    public bool IsInvulnerable => currentState == PlayerState.Dashing;

    /// <summary>
    /// Indica si el jugador está congelado por un sistema externo (ej: pilotando
    /// el TorchProjectile). PlayerHealth lo usa para bloquear el daño mientras dura:
    /// el jugador no puede reaccionar, así que no es justo que reciba golpes.
    /// </summary>
    public bool IsExternallyFrozen => isExternallyFrozen;

    /// <summary>
    /// Indica si el jugador está en un estado que bloquea acciones.
    /// Aiming y Attacking NO están incluidos: ambos son flags paralelos
    /// que permiten al jugador moverse, saltar, etc. simultáneamente.
    /// </summary>
    public bool IsInBlockingState => currentState == PlayerState.Dashing
                                  || currentState == PlayerState.Knockback
                                  || currentState == PlayerState.Dead;

    /// <summary>
    /// Indica si el jugador tiene control de gameplay activo.
    /// False durante cinemáticas, pausa y el vuelo del TorchProjectile.
    /// PlayerMotor lo usa para congelar el movimiento mientras no hay control.
    /// </summary>
    public bool IsGameplayActive => isGameplayActive;

    private void Awake()
    {
        motor = GetComponent<PlayerMotor>();
        combat = GetComponent<PlayerCombat>();
        dash = GetComponent<PlayerDash>();
        health = GetComponent<PlayerHealth>();
    }

    private void OnEnable()
    {
        // Registrar al jugador en el GameManager para que otros sistemas lo encuentren
        if (GameManager.Instance != null)
            GameManager.Instance.RegisterPlayer(transform);

        inputManager = InputManager.Instance;

        // Estado persistente de desbloqueo de la telekinesis (arranca bloqueada).
        telekinesisUnlock = TelekinesisUnlockManager.EnsureInstance();

        inputManager.OnJumpPressed += HandleJumpInput;
        inputManager.OnAttackPressed += HandleAttackInput;
        inputManager.OnDashPressed += HandleDashInput;
        inputManager.OnTelekinesisTogglePressed += HandleTelekinesisToggle;

        motor.OnLanded += HandleLanded;
        motor.OnBecameAirborne += HandleBecameAirborne;
        motor.OnBounced += HandleBounced;
        motor.OnKnockbackFinished += HandleKnockbackFinished;

        dash.OnDashStarted += HandleDashStarted;
        dash.OnDashFinished += HandleDashFinished;

        // Combat ya no cambia el estado base del jugador (es un flag paralelo).
        // Sus eventos los consume PlayerAnimator/PlayerAudio directamente.

        health.OnDied += HandleDeath;

        GameManager.OnGameStateChanged += HandleGameStateChanged;

        // Sincronizar estado inicial con el GameState actual del GameManager.
        // Evita desincronización si el evento OnGameStateChanged se disparó
        // antes de que este componente se suscribiera (ej: recarga de escena).
        SyncGameplayActiveWithCurrentState();
    }

    /// <summary>
    /// Start garantiza que todos los singletons de nivel (LevelManager) ya
    /// ejecutaron su Awake, evitando null al suscribirse.
    /// </summary>
    private void Start()
    {
        if (LevelManager.Instance != null)
        {
            LevelManager.Instance.OnPlayerRespawned += HandleRespawn;
        }
    }

    private void OnDisable()
    {
        // Desregistrar al jugador del GameManager
        if (GameManager.Instance != null)
            GameManager.Instance.UnregisterPlayer(transform);

        if (inputManager != null)
        {
            inputManager.OnJumpPressed -= HandleJumpInput;
            inputManager.OnAttackPressed -= HandleAttackInput;
            inputManager.OnDashPressed -= HandleDashInput;
            inputManager.OnTelekinesisTogglePressed -= HandleTelekinesisToggle;
        }

        motor.OnLanded -= HandleLanded;
        motor.OnBecameAirborne -= HandleBecameAirborne;
        motor.OnBounced -= HandleBounced;
        motor.OnKnockbackFinished -= HandleKnockbackFinished;

        dash.OnDashStarted -= HandleDashStarted;
        dash.OnDashFinished -= HandleDashFinished;

        health.OnDied -= HandleDeath;

        GameManager.OnGameStateChanged -= HandleGameStateChanged;

        if (LevelManager.Instance != null)
        {
            LevelManager.Instance.OnPlayerRespawned -= HandleRespawn;
        }
    }

    private void Update()
    {
        if (!isGameplayActive)
            return;

        EvaluateState();
    }

    // ─── Evaluación de estado continua ───────────────────────────

    /// <summary>
    /// Evalúa el estado del jugador cada frame basándose en las condiciones actuales.
    /// Solo maneja transiciones que dependen de condiciones continuas,
    /// no de inputs puntuales (esos se manejan en los handlers).
    /// Aiming y Attacking son flags paralelos y NO bloquean esta evaluación.
    /// </summary>
    private void EvaluateState()
    {
        // No interrumpir estados con control exclusivo
        if (IsInBlockingState)
            return;

        // Tratar Jumping/DoubleJumping como aéreos aunque IsGrounded aún no se haya
        // actualizado este frame. El motor puede tardar un frame en marcar !IsGrounded
        // después de TryJump, y sin esta guarda EvaluateState forzaría Idle/Moving
        // y dispararía el Land trigger en falso.
        bool effectivelyAirborne = !IsGrounded
            || currentState == PlayerState.Jumping
            || currentState == PlayerState.DoubleJumping;

        // Transiciones aéreas
        if (effectivelyAirborne)
        {
            // Planeo: en el aire + manteniendo salto + tiene magia
            if (CanGlide())
            {
                SetState(PlayerState.Gliding);
                return;
            }

            // Si estaba planeando y soltó salto o se quedó sin magia, cae
            if (currentState == PlayerState.Gliding)
            {
                SetState(PlayerState.Falling);
                return;
            }

            // Si está saltando y la velocidad vertical ya es negativa,
            // pasar a Falling para que la animación de salto deje paso
            // a la de caída en el ápice del arco.
            if ((currentState == PlayerState.Jumping || currentState == PlayerState.DoubleJumping)
                && motor.VerticalVelocity < 0f)
            {
                SetState(PlayerState.Falling);
                return;
            }

            // Caída libre si no está en un estado aéreo específico
            if (currentState != PlayerState.Jumping
             && currentState != PlayerState.DoubleJumping
             && currentState != PlayerState.Falling)
            {
                SetState(PlayerState.Falling);
            }

            return;
        }

        // Transiciones en suelo
        Vector2 moveInput = inputManager.MoveInput;
        bool hasMovementInput = moveInput.sqrMagnitude > 0.01f;

        if (hasMovementInput)
        {
            SetState(PlayerState.Moving);
        }
        else
        {
            SetState(PlayerState.Idle);
        }
    }

    // ─── Handlers de input ───────────────────────────────────────

    private void HandleJumpInput()
    {
        if (!isGameplayActive)
            return;

        // No saltar durante estados con control exclusivo
        if (IsInBlockingState)
            return;

        if (motor.TryJump())
        {
            // El motor determina si es salto o doble salto
            PlayerState jumpState = motor.JumpCount <= 1
                ? PlayerState.Jumping
                : PlayerState.DoubleJumping;

            SetState(jumpState);
        }
    }

    private void HandleAttackInput()
    {
        if (!isGameplayActive)
            return;

        // En modo apuntado, el input de ataque lo maneja TelekinesisSystem
        if (isAiming)
            return;

        // No atacar durante estados bloqueantes (dash, knockback, dead)
        if (IsInBlockingState)
            return;

        // Ataque aéreo
        if (IsAirborne && combat.TryAirAttack())
            return;

        // Ataque en suelo (combo)
        if (IsGrounded && combat.TryAttack())
            return;
    }

    private void HandleDashInput()
    {
        if (!isGameplayActive)
            return;

        // No dashear durante estados bloqueantes ni en modo apuntado
        if (IsInBlockingState || isAiming)
            return;

        dash.TryDash();
    }

    private void HandleTelekinesisToggle()
    {
        if (!isGameplayActive)
            return;

        // Telekinesis bloqueada hasta que el jugador la desbloquee cruzando un
        // TelekinesisUnlockTrigger en el mundo. El estado persiste entre escenas.
        if (telekinesisUnlock != null && !telekinesisUnlock.IsUnlocked)
            return;

        // Bloqueado externamente (ej: Apallimay en hold forzado esperando mash)
        if (isTelekinesisToggleBlocked)
            return;

        // No permitir activar aiming durante estados bloqueantes
        if (IsInBlockingState)
            return;

        SetAiming(!isAiming);
    }

    // ─── Handlers de sub-sistemas ────────────────────────────────

    private void HandleLanded()
    {
        // No procesar landing si estamos en knockback o muertos
        if (currentState == PlayerState.Knockback || currentState == PlayerState.Dead)
            return;

        combat.ResetAirAttack();
        dash.ResetAirDash();

        // Congelado (cinemática o vuelo del TorchProjectile): aterrizar resuelve
        // siempre a Idle — el MoveInput sigue vivo pero no debe poner Moving.
        if (!isGameplayActive)
        {
            SetState(PlayerState.Idle);
            return;
        }

        Vector2 moveInput = inputManager.MoveInput;
        bool hasMovementInput = moveInput.sqrMagnitude > 0.01f;

        SetState(hasMovementInput ? PlayerState.Moving : PlayerState.Idle);
    }

    private void HandleBecameAirborne()
    {
        if (currentState != PlayerState.Jumping
         && currentState != PlayerState.DoubleJumping
         && currentState != PlayerState.Dashing
         && currentState != PlayerState.Knockback
         && currentState != PlayerState.Dead)
        {
            SetState(PlayerState.Falling);
        }
    }

    /// <summary>
    /// Reacciona al rebote de una plataforma (PlayerMotor.OnBounced).
    /// Un rebote es un impulso vertical hacia arriba, pero si el jugador venía
    /// planeando el estado sigue siendo Gliding: ese mismo frame HandleGlide()
    /// volvería a fijar verticalVelocity = -glideFallSpeed y anularía el rebote
    /// (la plataforma hace su efecto pero el jugador "no rebota"). Forzar la
    /// salida del planeo a Jumping hace que el impulso del rebote prevalezca;
    /// al descender el jugador podrá volver a planear con normalidad.
    /// </summary>
    private void HandleBounced(float bounceForce)
    {
        if (currentState == PlayerState.Gliding)
        {
            SetState(PlayerState.Jumping);
        }
    }

    private void HandleDashStarted()
    {
        SetState(PlayerState.Dashing);
    }

    private void HandleDashFinished()
    {
        // Al terminar el dash, evaluar dónde estamos.
        // Si veníamos del aire (Jumping/DoubleJumping/Falling/Gliding) salimos a Falling
        // aunque IsGrounded reporte true por staleness — EvaluateState corregirá a
        // Gliding/Idle/Moving en el próximo frame según condiciones reales.
        bool wasAirborne = previousState == PlayerState.Jumping
                        || previousState == PlayerState.DoubleJumping
                        || previousState == PlayerState.Falling
                        || previousState == PlayerState.Gliding;

        if (!IsGrounded || wasAirborne)
        {
            SetState(PlayerState.Falling);
            return;
        }

        Vector2 moveInput = inputManager.MoveInput;
        bool hasMovementInput = moveInput.sqrMagnitude > 0.01f;
        SetState(hasMovementInput ? PlayerState.Moving : PlayerState.Idle);
    }

    private void HandleKnockbackFinished()
    {
        // Congelado: resolver sin mirar el input (mismo criterio que HandleLanded)
        if (!isGameplayActive)
        {
            SetState(IsGrounded ? PlayerState.Idle : PlayerState.Falling);
            return;
        }

        if (IsGrounded)
        {
            Vector2 moveInput = inputManager.MoveInput;
            bool hasMovementInput = moveInput.sqrMagnitude > 0.01f;
            SetState(hasMovementInput ? PlayerState.Moving : PlayerState.Idle);
        }
        else
        {
            SetState(PlayerState.Falling);
        }
    }

    private void HandleDeath()
    {
        isGameplayActive = false;

        // Forzar salida de aiming si estaba activo
        if (isAiming)
        {
            SetAiming(false);
        }

        SetState(PlayerState.Dead);
    }

    private void HandleRespawn()
    {
        // Reactivar gameplay después del respawn, salvo que un freeze externo
        // siga activo (ej: murió durante el vuelo del TorchProjectile y el
        // proyectil aún no terminó — él libera el control al entrar en Dead).
        isGameplayActive = !isExternallyFrozen;
        SetState(PlayerState.Idle);
    }

    // ─── Aiming (flag paralelo) ──────────────────────────────────

    /// <summary>
    /// Activa o desactiva el modo de apuntado (telekinesis).
    /// Es un flag paralelo: no cambia el estado base del jugador.
    /// </summary>
    private void SetAiming(bool value)
    {
        if (isAiming == value)
            return;

        isAiming = value;
        OnAimingChanged?.Invoke(isAiming);
    }

    /// <summary>
    /// Sale del modo apuntado. Llamado externamente por TelekinesisSystem
    /// cuando se queda sin magia sosteniendo un objeto.
    /// </summary>
    public void ExitAiming()
    {
        SetAiming(false);
    }

    /// <summary>
    /// Fuerza la activación del modo apuntado desde un sistema externo (ej: ApallimayEnemy).
    /// Respeta los estados bloqueantes — si el jugador está muerto, no se activa.
    /// </summary>
    public void ForceAiming(bool value)
    {
        if (currentState == PlayerState.Dead)
            return;

        SetAiming(value);
    }

    /// <summary>
    /// Bloquea o desbloquea el toggle manual de telekinesis.
    /// Usado por ApallimayEnemy durante el hold forzado para que el input de
    /// telekinesis solo sirva para spamear la MashProgressBar y no active/desactive
    /// el aiming normalmente.
    /// </summary>
    public void SetTelekinesisToggleBlocked(bool blocked)
    {
        isTelekinesisToggleBlocked = blocked;
    }

    /// <summary>
    /// Activa o desactiva el gameplay del jugador externamente.
    /// Usado por TorchProjectile para inmovilizar al jugador durante el vuelo del proyectil
    /// y restaurar el control al terminar (impacto o puzzle resuelto).
    /// Respeta el estado Dead: si el jugador está muerto, no se reactiva.
    /// </summary>
    public void SetGameplayActive(bool active)
    {
        // El flag de freeze externo se actualiza SIEMPRE, incluso muerto:
        // si no, un respawn posterior dejaría al jugador congelado sin retorno.
        isExternallyFrozen = !active;

        // No reactivar si el jugador está muerto
        if (currentState == PlayerState.Dead && active)
            return;

        isGameplayActive = active;

        // Al reactivar, forzar salida de aiming para evitar estado inconsistente
        if (active && isAiming)
            SetAiming(false);

        // Al desactivar, cortar la locomoción para que el Animator no quede
        // loopeando correr + animation events de pasos con el jugador congelado.
        // Los estados aéreos se conservan: forzar Idle desde uno dispararía el
        // trigger Land del Animator en el aire; la gravedad sigue actuando y
        // HandleLanded resolverá a Idle en el aterrizaje real.
        if (!active)
        {
            if (currentState == PlayerState.Moving)
                SetState(PlayerState.Idle);
            else if (currentState == PlayerState.Gliding)
                SetState(PlayerState.Falling);
        }
    }

    // ─── Knockback ───────────────────────────────────────────────

    /// <summary>
    /// Inicia el estado de knockback. Llamado por PlayerMotor.
    /// Fuerza salida de aiming si estaba activo.
    /// </summary>
    public void EnterKnockback()
    {
        // Forzar salida de aiming al recibir knockback
        if (isAiming)
        {
            SetAiming(false);
        }

        SetState(PlayerState.Knockback);
    }

    // ─── Estado del juego ────────────────────────────────────────

    /// <summary>
    /// Sincroniza isGameplayActive con el GameState actual del GameManager.
    /// Llamado en OnEnable para cubrir el caso donde el evento ya se disparó
    /// antes de la suscripción (ej: recarga de escena desde menú principal).
    /// </summary>
    private void SyncGameplayActiveWithCurrentState()
    {
        if (GameManager.Instance == null)
            return;

        isGameplayActive = GameManager.Instance.CurrentGameState == GameManager.GameState.Gameplay
                        && !isExternallyFrozen;
    }

    private void HandleGameStateChanged(GameManager.GameState previousGameState, GameManager.GameState newGameState)
    {
        // Solo reactivar si no estamos muertos.
        // El freeze externo (ej: TorchProjectile en vuelo) tiene prioridad:
        // pausar y despausar durante el vuelo no debe devolver el control.
        if (currentState != PlayerState.Dead)
        {
            isGameplayActive = newGameState == GameManager.GameState.Gameplay && !isExternallyFrozen;

            // Al entrar en cinemática el jugador queda congelado pero Time.timeScale
            // sigue en 1, así que el Animator se quedaría en el último estado de
            // locomoción (p. ej. Moving) reproduciendo la animación de correr y sus
            // pasos (animation events). Forzar Idle detiene esa animación y los pasos.
            // Pause/GameOver no lo necesitan: su timeScale es 0 y el Animator no avanza.
            if (newGameState == GameManager.GameState.Cinematic)
                SetState(PlayerState.Idle);
        }
    }

    // ─── Utilidades de estado ────────────────────────────────────

    private bool CanGlide()
    {
        bool isInAir = !IsGrounded;
        bool isHoldingJump = inputManager.IsJumpHeld;
        bool hasMagic = MagicSystem.Instance.HasMagic;

        // Solo planear si estamos cayendo o ya estamos planeando
        // No interrumpir la subida del salto
        bool isDescendingOrGliding = motor.VerticalVelocity <= 0f
                                   || currentState == PlayerState.Gliding;

        return isInAir && isHoldingJump && hasMagic && isDescendingOrGliding;
    }

    private void SetState(PlayerState newState)
    {
        if (newState == currentState)
            return;

        previousState = currentState;
        currentState = newState;
        OnPlayerStateChanged?.Invoke(previousState, newState);
    }
}