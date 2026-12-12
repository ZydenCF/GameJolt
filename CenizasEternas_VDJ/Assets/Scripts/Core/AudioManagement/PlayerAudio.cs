using UnityEngine;

/// <summary>
/// Componente centralizado de audio del jugador.
/// Escucha eventos de todos los sub-sistemas (Motor, Combat, Dash, Health, Telekinesis)
/// y reproduce los AudioEventSOs correspondientes.
/// 
/// Toda la configuración de audio del jugador vive aquí, no dispersa en cada subsistema.
/// Usa un AudioSource propio con spatial blend bajo (~0.3-0.5) para que el jugador
/// siempre se escuche presente pero con sutil espacialidad.
/// 
/// PASOS: Se manejan exclusivamente por Animation Events.
/// Cada animación de locomoción (Walk, Run) debe tener eventos en los frames
/// donde el pie toca el suelo, llamando a PlayFootstepFromAnimation().
/// 
/// SETUP:
/// 1. Añadir al GameObject del jugador (junto a PlayerController, Motor, etc).
/// 2. Asignar todos los AudioEventSOs en el inspector.
/// 3. Configurar Animation Events en las animaciones de locomoción:
///    - Abrir la animación de Walk/Run en el Animation window.
///    - Identificar los frames donde cada pie toca el suelo.
///    - Agregar Animation Event llamando a PlayFootstepFromAnimation().
///    - Generalmente son 2 eventos por ciclo (pie izquierdo, pie derecho).
/// 4. No requiere configuración adicional, se suscribe automáticamente a los eventos.
/// </summary>
[RequireComponent(typeof(AudioSource))]
[RequireComponent(typeof(PlayerController))]
public class PlayerAudio : MonoBehaviour
{
    [Header("Movimiento")]
    [SerializeField] private AudioEventSO footstepSound;
    [SerializeField] private AudioEventSO jumpSound;
    [SerializeField] private AudioEventSO doubleJumpSound;
    [SerializeField] private AudioEventSO landingSound;
    [SerializeField] private AudioEventSO dashSound;
    [SerializeField] private AudioEventSO bounceSound;

    [Header("Planeo")]
    [SerializeField] private AudioEventSO glideLoopSound;

    [Header("Combate")]
    [SerializeField] private AudioEventSO meleeAttackSound;
    [SerializeField] private AudioEventSO airAttackSound;
    [SerializeField] private AudioEventSO hitConnectedSound;

    [Header("Daño y Muerte")]
    [SerializeField] private AudioEventSO takeDamageSound;
    [SerializeField] private AudioEventSO deathSound;

    [Header("Telekinesis")]
    [SerializeField] private AudioEventSO telekinesisActivateSound;
    [SerializeField] private AudioEventSO telekinesisDeactivateSound;
    [SerializeField] private AudioEventSO telekinesisHoldLoopSound;
    [SerializeField] private AudioEventSO telekinesisThrowSound;

    [Header("Landing")]
    [Tooltip("Cooldown mínimo entre sonidos de landing (protección contra spam en rampas/escaleras).")]
    [SerializeField] private float landingCooldown = 0.3f;

    [Header("AudioSource 3D")]
    [Tooltip("Spatial blend del jugador. 0 = 2D, 1 = 3D. Recomendado: 0.3-0.5.")]
    [SerializeField, Range(0f, 1f)] private float spatialBlend = 0.4f;
    [SerializeField] private float minDistance = 1f;
    [SerializeField] private float maxDistance = 20f;

    [Header("Debug")]
    [Tooltip("Imprime un log cada vez que se intenta reproducir un sonido (útil para diagnosticar audios mudos).")]
    [SerializeField] private bool debugLogs;

    // ─── Referencias a sub-sistemas ──────────────────────────────
    private PlayerController playerController;
    private PlayerMotor motor;
    private PlayerCombat combat;
    private PlayerDash dash;
    private PlayerHealth health;
    private TelekinesisSystem telekinesis;

    // ─── AudioSources ────────────────────────────────────────────
    private AudioSource mainSource;        // Para one-shots
    private AudioSource loopSource;        // Para loops (planeo, telekinesis hold)

    // ─── Estado de landing ────────────────────────────────────────
    private float landingCooldownTimer;

    // ─── Estado de loops ─────────────────────────────────────────
    private bool isGlideLoopPlaying;
    private bool isTelekinesisHoldLoopPlaying;

    private void Awake()
    {
        playerController = GetComponent<PlayerController>();
        motor = GetComponent<PlayerMotor>();
        combat = GetComponent<PlayerCombat>();
        dash = GetComponent<PlayerDash>();
        health = GetComponent<PlayerHealth>();
        telekinesis = GetComponent<TelekinesisSystem>();

        mainSource = GetComponent<AudioSource>();
        ConfigureMainSource();

        // Segundo AudioSource para loops simultáneos
        loopSource = gameObject.AddComponent<AudioSource>();
        ConfigureLoopSource();
    }

    private void OnEnable()
    {
        // Motor
        motor.OnLanded += HandleLanded;
        motor.OnBounced += HandleBounced;
        motor.OnKnockbackStarted += HandleKnockbackStarted;
        motor.OnJumped += HandleJumped;
        motor.OnDoubleJumped += HandleDoubleJumped;

        // Controller (para transiciones de estado y aiming)
        playerController.OnPlayerStateChanged += HandlePlayerStateChanged;
        playerController.OnAimingChanged += HandleAimingChanged;

        // Combat
        combat.OnAttackStarted += HandleAttackStarted;
        combat.OnAirAttackStarted += HandleAirAttackStarted;
        combat.OnHitConnected += HandleHitConnected;

        // Dash
        dash.OnDashStarted += HandleDashStarted;

        // Health
        health.OnDamaged += HandleDamaged;
        health.OnDied += HandleDeath;

        // Telekinesis
        if (telekinesis != null)
        {
            telekinesis.OnObjectGrabbed += HandleTelekinesisGrab;
            telekinesis.OnObjectThrown += HandleTelekinesisThrow;
            telekinesis.OnObjectDropped += HandleTelekinesisDrop;
        }
    }

    private void OnDisable()
    {
        motor.OnLanded -= HandleLanded;
        motor.OnBounced -= HandleBounced;
        motor.OnKnockbackStarted -= HandleKnockbackStarted;
        motor.OnJumped -= HandleJumped;
        motor.OnDoubleJumped -= HandleDoubleJumped;

        playerController.OnPlayerStateChanged -= HandlePlayerStateChanged;
        playerController.OnAimingChanged -= HandleAimingChanged;

        combat.OnAttackStarted -= HandleAttackStarted;
        combat.OnAirAttackStarted -= HandleAirAttackStarted;
        combat.OnHitConnected -= HandleHitConnected;

        dash.OnDashStarted -= HandleDashStarted;

        health.OnDamaged -= HandleDamaged;
        health.OnDied -= HandleDeath;

        if (telekinesis != null)
        {
            telekinesis.OnObjectGrabbed -= HandleTelekinesisGrab;
            telekinesis.OnObjectThrown -= HandleTelekinesisThrow;
            telekinesis.OnObjectDropped -= HandleTelekinesisDrop;
        }
    }

    private void Update()
    {
        UpdateGlideLoop();
        UpdateLandingCooldown();
    }

    // ─── Configuración de AudioSources ───────────────────────────

    private void ConfigureMainSource()
    {
        mainSource.playOnAwake = false;
        mainSource.spatialBlend = spatialBlend;
        mainSource.minDistance = minDistance;
        mainSource.maxDistance = maxDistance;
        mainSource.dopplerLevel = 0f;
    }

    private void ConfigureLoopSource()
    {
        loopSource.playOnAwake = false;
        loopSource.spatialBlend = spatialBlend;
        loopSource.minDistance = minDistance;
        loopSource.maxDistance = maxDistance;
        loopSource.dopplerLevel = 0f;
    }

    // ─── Planeo Loop ─────────────────────────────────────────────

    private void UpdateGlideLoop()
    {
        bool shouldGlide = playerController.CurrentState == PlayerController.PlayerState.Gliding;

        if (shouldGlide && !isGlideLoopPlaying)
        {
            StartLoop(glideLoopSound, ref isGlideLoopPlaying);
        }
        else if (!shouldGlide && isGlideLoopPlaying)
        {
            StopCurrentLoop(ref isGlideLoopPlaying);
        }
    }

    // ─── Landing Cooldown ────────────────────────────────────────

    private void UpdateLandingCooldown()
    {
        if (landingCooldownTimer > 0f)
        {
            landingCooldownTimer -= Time.deltaTime;
        }
    }

    // ─── Handlers de eventos ─────────────────────────────────────

    private void HandlePlayerStateChanged(PlayerController.PlayerState previousState, PlayerController.PlayerState newState)
    {
        // Reservado para futuras transiciones de estado que requieran audio
    }

    /// <summary>
    /// Reacciona al cambio del flag de aiming para sonidos de telekinesis.
    /// </summary>
    private void HandleAimingChanged(bool aiming)
    {
        if (aiming)
        {
            PlaySound(telekinesisActivateSound);
        }
        else
        {
            PlaySound(telekinesisDeactivateSound);

            // Detener loop de hold si estaba activo
            if (isTelekinesisHoldLoopPlaying)
            {
                StopCurrentLoop(ref isTelekinesisHoldLoopPlaying);
            }
        }
    }

    private void HandleLanded()
    {
        // Protección contra spam en rampas/escaleras
        if (landingCooldownTimer > 0f)
            return;

        PlaySound(landingSound);
        landingCooldownTimer = landingCooldown;
    }

    private void HandleBounced(float force)
    {
        PlaySound(bounceSound);
    }

    private void HandleJumped()
    {
        PlaySound(jumpSound);
    }

    private void HandleDoubleJumped()
    {
        PlaySound(doubleJumpSound);
    }

    private void HandleKnockbackStarted()
    {
        // Detener loops activos durante knockback
        StopAllLoops();
    }

    private void HandleAttackStarted()
    {
        PlaySound(meleeAttackSound);
    }

    private void HandleAirAttackStarted()
    {
        PlaySound(airAttackSound);
    }

    private void HandleHitConnected(int comboStep)
    {
        PlaySound(hitConnectedSound);
    }

    private void HandleDashStarted()
    {
        PlaySound(dashSound);
    }

    private void HandleDamaged(DamageInfo damageInfo)
    {
        PlaySound(takeDamageSound);
    }

    private void HandleDeath()
    {
        StopAllLoops();
        PlaySound(deathSound);
    }

    private void HandleTelekinesisGrab()
    {
        StartLoop(telekinesisHoldLoopSound, ref isTelekinesisHoldLoopPlaying);
    }

    private void HandleTelekinesisThrow()
    {
        StopCurrentLoop(ref isTelekinesisHoldLoopPlaying);
        PlaySound(telekinesisThrowSound);
    }

    private void HandleTelekinesisDrop()
    {
        StopCurrentLoop(ref isTelekinesisHoldLoopPlaying);
    }

    // ─── Métodos de reproducción ─────────────────────────────────

    private void PlaySound(AudioEventSO audioEvent)
    {
        if (audioEvent == null)
        {
            if (debugLogs) Debug.Log($"[PlayerAudio] PlaySound abortado: AudioEventSO null.");
            return;
        }
        if (!audioEvent.HasClips)
        {
            if (debugLogs) Debug.Log($"[PlayerAudio] PlaySound abortado: {audioEvent.name} no tiene clips.");
            return;
        }

        audioEvent.PlayOneShot(mainSource, spatialBlend);

        if (debugLogs)
        {
            float listenerDistance = GetListenerDistance();
            Debug.Log($"[PlayerAudio] PlayOneShot '{audioEvent.name}' | mainSource.enabled={mainSource.enabled} mute={mainSource.mute} vol={mainSource.volume:F2} spatial={mainSource.spatialBlend:F2} listenerVol={AudioListener.volume:F2} listenerPause={AudioListener.pause} distListener={listenerDistance:F1} timeScale={Time.timeScale:F2}");
        }
    }

    private float GetListenerDistance()
    {
        AudioListener listener = FindAnyObjectByType<AudioListener>();
        if (listener == null) return -1f;
        return Vector3.Distance(listener.transform.position, transform.position);
    }

    private void StartLoop(AudioEventSO audioEvent, ref bool loopFlag)
    {
        if (audioEvent == null || !audioEvent.HasClips)
        {
            if (debugLogs) Debug.Log($"[PlayerAudio] StartLoop abortado (null o sin clips).");
            return;
        }

        audioEvent.PlayLoop(loopSource, spatialBlend);
        loopFlag = true;

        if (debugLogs)
        {
            float listenerDistance = GetListenerDistance();
            Debug.Log($"[PlayerAudio] StartLoop '{audioEvent.name}' | loopSource.enabled={loopSource.enabled} mute={loopSource.mute} vol={loopSource.volume:F2} spatial={loopSource.spatialBlend:F2} maxDist={loopSource.maxDistance:F1} listenerVol={AudioListener.volume:F2} listenerPause={AudioListener.pause} distListener={listenerDistance:F1}");
        }
    }

    private void StopCurrentLoop(ref bool loopFlag)
    {
        if (!loopFlag)
            return;

        loopSource.Stop();
        loopSource.loop = false;
        loopFlag = false;
    }

    private void StopAllLoops()
    {
        StopCurrentLoop(ref isGlideLoopPlaying);
        StopCurrentLoop(ref isTelekinesisHoldLoopPlaying);
    }

    // ─── API para Animation Events ───────────────────────────────

    /// <summary>
    /// Llamado desde Animation Events en las animaciones de locomoción (Walk, Run).
    /// Cada animación debe tener eventos en los frames donde el pie toca el suelo.
    /// La guarda de IsGrounded evita pasos fantasma durante transiciones de animación
    /// cuando el personaje está en el aire.
    /// </summary>
    public void PlayFootstepFromAnimation()
    {
        if (!motor.IsGrounded)
            return;

        PlaySound(footstepSound);
    }
}