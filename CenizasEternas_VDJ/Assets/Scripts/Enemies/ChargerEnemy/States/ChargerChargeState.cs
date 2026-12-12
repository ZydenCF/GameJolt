using UnityEngine;

/// <summary>
/// Estado de carga del Charger.
/// Windup: durante AnticipationDuration el Charger no se mueve (telegrafía la embestida).
/// Fase 1 (straight): corre completamente recto sin corregir rumbo.
/// Fase 2 (correction): gira suavemente hacia el jugador con turn speed limitado (derrape).
/// Si el timer se agota sin impacto → cuenta como fallo; tras N fallos → Patrol, si no → Reorient.
///
/// Transiciones:
/// - Impacto con jugador → daño → RecoveryState
/// - Impacto de frente con pared → WallStunnedState
/// - Timer de corrección agotado → ReorientState (o PatrolState si se agotaron los intentos)
/// </summary>
public class ChargerChargeState : IEnemyState
{
    private ChargerEnemy charger;

    // ─── Timers de fase ─────────────────────────────────────────────────
    private float anticipationTimer;
    private float straightPhaseTimer;
    private float correctionPhaseTimer;
    private bool inStraightPhase;
    private bool canMove;

    // ─── Buffers NonAlloc ───────────────────────────────────────────────
    private readonly RaycastHit[] playerHits = new RaycastHit[8];
    private readonly RaycastHit[] wallHits = new RaycastHit[4];
    private readonly Collider[] playerOverlapBuffer = new Collider[4];

    public void Enter(BaseEnemy enemy)
    {
        charger = (ChargerEnemy)enemy;

        // Inicializar timers de fase. canMove arranca en false: el Charger telegrafía
        // la embestida durante el windup y solo entonces empieza a moverse.
        anticipationTimer = charger.AnticipationDuration;
        straightPhaseTimer = charger.StraightPhaseDuration;
        correctionPhaseTimer = charger.CorrectionPhaseDuration;
        inStraightPhase = true;
        canMove = false;

        // Rotar hacia el jugador al iniciar la carga.
        // Vía Rigidbody.MoveRotation para no pelear con RigidbodyInterpolation.Interpolate.
        Transform player = charger.PlayerTransform;
        if (player != null)
        {
            Vector3 direction = player.position - charger.transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.01f)
            {
                charger.Rb.MoveRotation(Quaternion.LookRotation(direction));
            }
        }

        charger.PlayChargeAnimation();
        charger.PlayAnticipationSound();
        charger.PlayChargeEffect();
    }

    public void Update(BaseEnemy enemy)
    {
        // ─── Windup ─────────────────────────────────────────────────────
        // El Charger no se mueve ni chequea impactos durante la anticipación.
        // El timer vive en el estado (no en una corrutina) para que muera limpio
        // si el estado cambia antes de tiempo (knockback bloqueado, muerte, etc.).
        if (!canMove)
        {
            anticipationTimer -= Time.deltaTime;
            if (anticipationTimer <= 0f)
            {
                canMove = true;
                charger.PlayRunAnimation();
                charger.StartMoveSound();
            }
            return;
        }

        // ─── Impacto con jugador (PRIMERO) ──────────────────────────────
        // Se evalúa antes que la pared: un jugador acorralado contra un muro
        // debe recibir daño, no stunear al Charger.
        if (CheckPlayerHit())
        {
            PerformChargeDamage();
            charger.StateMachine.ChangeState(charger.RecoveryState);
            return;
        }

        // ─── Impacto de frente con pared ────────────────────────────────
        if (CheckWallCollision())
        {
            charger.StateMachine.ChangeState(charger.WallStunnedState);
            return;
        }

        // ─── Fase recta ─────────────────────────────────────────────────
        if (inStraightPhase)
        {
            straightPhaseTimer -= Time.deltaTime;

            if (straightPhaseTimer <= 0f)
            {
                inStraightPhase = false;
            }

            // Sin corrección de rumbo — pura inercia
            return;
        }

        // ─── Fase de corrección ─────────────────────────────────────────
        correctionPhaseTimer -= Time.deltaTime;

        if (correctionPhaseTimer <= 0f)
        {
            // Embestida fallida (sin impacto). Contabilizar y decidir si reintentar.
            charger.IncrementFailedCharges();

            if (charger.HasExhaustedChargeAttempts)
            {
                // Demasiados fallos seguidos: el jugador es inalcanzable (ledge, kiting,
                // esquina). Desistir, armar cooldown y volver a patrullar.
                charger.ResetFailedCharges();
                charger.ArmChargeCooldown();
                charger.StateMachine.ChangeState(charger.PatrolState);
            }
            else
            {
                charger.StateMachine.ChangeState(charger.ReorientState);
            }
            return;
        }

        // Girar suavemente hacia el jugador (turn speed bajo = derrape)
        Transform playerTransform = charger.PlayerTransform;
        if (playerTransform != null)
        {
            charger.RotateTowards(playerTransform.position, charger.ChargeTurnSpeed);
        }
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        // Moverse siempre hacia el forward actual.
        // El forward se actualiza lentamente en Update → produce el derrape.
        if (!canMove)
            return;

        Vector3 velocity = charger.Rb.linearVelocity;
        Vector3 chargeDir = charger.transform.forward;

        velocity.x = chargeDir.x * charger.ChargeSpeed;
        velocity.z = chargeDir.z * charger.ChargeSpeed;
        charger.Rb.linearVelocity = velocity;
    }

    public void Exit(BaseEnemy enemy)
    {
        charger.StopHorizontalMovement();
        charger.StopMoveSound();
        charger.StopChargeEffect();

        // Limpiar residuo de Y positivo: si la carga trepó una cuña/rampa, no queremos
        // que el Charger salga "flotando" hacia arriba al entrar a Reorient/Recovery.
        // (BaseEnemy.ApplyGravity solo amortigua Y negativo cuando está en suelo.)
        Vector3 v = charger.Rb.linearVelocity;
        if (v.y > 0f)
        {
            v.y = 0f;
            charger.Rb.linearVelocity = v;
        }
    }

    // ─── Detección ──────────────────────────────────────────────────────

    /// <summary>
    /// Detecta colisión frontal de frente con una pared.
    /// El origen del SphereCast se desplaza hacia atrás (−forward·radio) para no arrancar
    /// ya solapado con la pared (lo que devolvería 0 hits y normal cero).
    /// Solo cuenta como stun si el impacto es suficientemente de frente (Dot vs −forward),
    /// para que los roces rasantes (pilares, esquinas, paredes paralelas) no aturdan.
    /// </summary>
    private bool CheckWallCollision()
    {
        Vector3 forward = charger.transform.forward;
        Vector3 origin = charger.transform.position + Vector3.up * 0.5f - forward * charger.WallCheckRadius;

        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            charger.WallCheckRadius,
            forward,
            wallHits,
            charger.WallCheckDistance + charger.WallCheckRadius,
            charger.WallLayer,
            QueryTriggerInteraction.Ignore
        );

        float bestDot = 0f;
        for (int i = 0; i < hitCount; i++)
        {
            // SphereCast puede devolver normal cero en solape inicial: tratar como de frente.
            Vector3 normal = wallHits[i].normal;
            float dot = normal == Vector3.zero ? 1f : Vector3.Dot(-forward, normal);
            if (dot > bestDot)
                bestDot = dot;
        }

        return bestDot >= charger.WallStunHeadOnThreshold;
    }

    /// <summary>
    /// Detecta impacto frontal con el jugador.
    /// Primero un OverlapSphere (captura el caso a quemarropa que el SphereCast omite por
    /// solape inicial), luego el SphereCast barrido para el volumen frontal.
    /// </summary>
    private bool CheckPlayerHit()
    {
        Vector3 origin = charger.transform.position + Vector3.up * 0.5f;

        // 1) Solape inicial — el caso point-blank que el SphereCast deja pasar.
        int overlapCount = Physics.OverlapSphereNonAlloc(
            origin,
            charger.ChargeHitRadius,
            playerOverlapBuffer,
            charger.ChargeTargetLayer,
            QueryTriggerInteraction.Ignore
        );

        for (int i = 0; i < overlapCount; i++)
        {
            if (playerOverlapBuffer[i].CompareTag("Player"))
                return true;
        }

        // 2) Barrido frontal para el volumen por delante del Charger.
        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            charger.ChargeHitRadius,
            charger.transform.forward,
            playerHits,
            charger.ChargeHitDistance,
            charger.ChargeTargetLayer,
            QueryTriggerInteraction.Ignore
        );

        for (int i = 0; i < hitCount; i++)
        {
            if (playerHits[i].collider.CompareTag("Player"))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Aplica daño al jugador al impactar durante la carga.
    /// El knockback viaja por DamageInfo (pipeline canónico vía PlayerHealth.OnDamaged),
    /// así que no se invoca ApplyKnockback directo aquí (evita doble-knockback y respeta i-frames).
    /// </summary>
    private void PerformChargeDamage()
    {
        Vector3 knockbackDir = charger.GetDirectionToPlayer();

        if (knockbackDir.sqrMagnitude < 0.01f)
            knockbackDir = charger.transform.forward;

        DamageInfo damageInfo = new DamageInfo(
            charger.ChargeDamage,
            knockbackDir,
            charger.ChargeKnockbackForce,
            true,
            charger.gameObject
        );

        charger.DealDamageToPlayer(damageInfo);
    }
}