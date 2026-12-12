using UnityEngine;

/// <summary>
/// Estado de ataque en picada (dive/swoop) del Japiñuño.
/// Al entrar valida el objetivo (NavMesh + línea de visión); si no es válido, aborta sin picar.
/// Durante el vuelo detecta impacto (OverlapSphere + SphereCast) y geometría (para no atravesar muros/piso).
/// Termina cuando: impacta al jugador, choca con geometría, recorre la distancia máxima, o se agota el tiempo.
/// La terminación se evalúa en FixedUpdate (mismo paso físico que el movimiento).
/// </summary>
public class JapiDiveAttackState : IEnemyState
{
    private JapiEnemy japi;

    // ─── Datos del dive actual ────────────────────────────────────────
    private Vector3 diveDirection;
    private Vector3 diveStartPosition;
    private float diveTimer;
    private float distanceTraveled;
    private bool hasHit;

    // ─── Buffers NonAlloc ─────────────────────────────────────────────
    private readonly RaycastHit[] hitBuffer = new RaycastHit[8];
    private readonly Collider[] overlapBuffer = new Collider[8];

    // Inclinación máxima hacia abajo (normalizada) para que el Japi no se clave en el piso.
    private const float MaxDownPitch = -0.6f;

    public void Enter(BaseEnemy enemy)
    {
        japi = (JapiEnemy)enemy;
        japi.ResetVelocity();
        hasHit = false;
        diveTimer = 0f;
        distanceTraveled = 0f;
        diveStartPosition = japi.Rb.position;

        Transform player = japi.PlayerTransform;
        if (player == null)
        {
            // Sin objetivo: no picar. Volver a orbitar.
            japi.StateMachine.ChangeState(japi.OrbitState);
            return;
        }

        // Validar el objetivo: el jugador debe estar sobre el NavMesh (no en el vacío)
        // y con línea de visión despejada (no detrás de un muro).
        bool validTarget = japi.TryGetValidatedPlayerAnchor(out _) && HasLineOfSight(player.position);
        if (!validTarget)
        {
            // No comprometerse a un dive inválido (sin línea de visión o jugador fuera del
            // NavMesh): seguir orbitando el punto de referencia. El Exit arma el cooldown,
            // así no se reintenta en bucle frame a frame.
            japi.StateMachine.ChangeState(japi.OrbitState);
            return;
        }

        japi.SetDiving(true);
        japi.PlayAttackSound();

        Vector3 dir = (player.position - japi.Rb.position).normalized;
        if (dir.y < MaxDownPitch)
        {
            dir.y = MaxDownPitch;
            dir = dir.normalized;
        }
        diveDirection = dir;

        if (diveDirection.sqrMagnitude > 0.01f)
            japi.Rb.MoveRotation(Quaternion.LookRotation(diveDirection));
    }

    public void Update(BaseEnemy enemy)
    {
        // La terminación del dive (impacto / geometría / distancia / tiempo) se evalúa en
        // FixedUpdate, en el mismo paso físico que el movimiento, para evitar desfase de un frame.
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        if (hasHit)
            return;

        float stepDistance = japi.DiveSpeed * Time.fixedDeltaTime;

        // ─── Obstáculo por delante: detener el dive antes de atravesar geometría ──
        if (Physics.SphereCast(japi.Rb.position, japi.DiveHitRadius, diveDirection,
                out RaycastHit obstacleHit, stepDistance, japi.DiveObstacleLayer, QueryTriggerInteraction.Ignore))
        {
            // Clavar la posición justo antes del obstáculo.
            Vector3 stopPos = obstacleHit.point - diveDirection * japi.DiveHitRadius;
            japi.Rb.MovePosition(stopPos);

            // Por si el jugador estaba justo en el punto de impacto.
            CheckDiveHit(stepDistance);
            if (!hasHit)
                TryEndpointDamage();

            TransitionAfterDive();
            return;
        }

        // ─── Avance normal ──────────────────────────────────────────────
        Vector3 newPosition = japi.Rb.position + diveDirection * stepDistance;
        japi.Rb.MovePosition(newPosition);
        distanceTraveled += stepDistance;
        diveTimer += Time.fixedDeltaTime;

        CheckDiveHit(stepDistance);

        if (hasHit)
        {
            TransitionAfterDive();
            return;
        }

        // ─── Términos por distancia o tiempo ────────────────────────────
        if (distanceTraveled >= japi.DiveMaxDistance || diveTimer >= japi.DiveMaxDuration)
        {
            // Cortesía: si el jugador esquivó por poco, un último OverlapSphere de gracia.
            TryEndpointDamage();
            TransitionAfterDive();
        }
    }

    public void Exit(BaseEnemy enemy)
    {
        japi.SetDiving(false);
        japi.ResetVelocity();

        // Armar el cooldown solo cuando un dive realmente termina (nunca en re-entradas incidentales).
        japi.NextDiveAllowedTime = Time.time + japi.DiveCooldown;
    }

    // ═══════════════════════════════════════════════════════════════════
    // DETECCIÓN DE IMPACTO
    // ═══════════════════════════════════════════════════════════════════

    private void CheckDiveHit(float stepDistance)
    {
        // OverlapSphere primero: captura el caso a quemarropa que el SphereCast omite (solape inicial).
        int overlapCount = Physics.OverlapSphereNonAlloc(
            japi.Rb.position, japi.DiveHitRadius, overlapBuffer,
            japi.DiveTargetLayer, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < overlapCount; i++)
        {
            if (TryDamage(overlapBuffer[i]))
                return;
        }

        // Barrido hacia adelante para el volumen recorrido este paso.
        int hitCount = Physics.SphereCastNonAlloc(
            japi.Rb.position, japi.DiveHitRadius, diveDirection, hitBuffer,
            stepDistance, japi.DiveTargetLayer, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            if (TryDamage(hitBuffer[i].collider))
                return;
        }
    }

    /// <summary>
    /// OverlapSphere de cortesía al final del dive, con un radio más generoso,
    /// para no castigar tan duro un sidestep apenas a tiempo.
    /// </summary>
    private void TryEndpointDamage()
    {
        if (hasHit)
            return;

        int count = Physics.OverlapSphereNonAlloc(
            japi.Rb.position, japi.DiveEndpointForgivenessRadius, overlapBuffer,
            japi.DiveTargetLayer, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            if (TryDamage(overlapBuffer[i]))
                return;
        }
    }

    /// <summary>
    /// Aplica daño al primer IDamageable vivo encontrado. El knockback viaja por DamageInfo
    /// (pipeline canónico vía OnDamaged), no por llamada directa: evita doble-knockback e i-frame bypass.
    /// </summary>
    private bool TryDamage(Collider col)
    {
        if (col == null)
            return false;

        IDamageable damageable = col.GetComponentInParent<IDamageable>();
        if (damageable == null || !damageable.IsAlive)
            return false;

        DamageInfo damageInfo = new DamageInfo(
            japi.DiveDamage,
            diveDirection,
            japi.DiveKnockbackForce,
            true,
            japi.gameObject
        );

        damageable.TakeDamage(damageInfo);
        hasHit = true;
        return true;
    }

    private bool HasLineOfSight(Vector3 targetPos)
    {
        Vector3 origin = japi.Rb.position;
        Vector3 to = targetPos - origin;
        float dist = to.magnitude;
        if (dist < 0.01f)
            return true;

        // Bloqueado si hay geometría entre el Japi y el jugador.
        return !Physics.Raycast(origin, to / dist, dist, japi.DiveObstacleLayer, QueryTriggerInteraction.Ignore);
    }

    // ═══════════════════════════════════════════════════════════════════
    // TRANSICIÓN POST-DIVE
    // ═══════════════════════════════════════════════════════════════════

    private void TransitionAfterDive()
    {
        // Punto de ataque alcanzado: disparar la animación de golpe (Dive → Attack).
        // El trigger se lanza ANTES del ChangeState (que pondrá IsDiving=false en Exit), y en
        // el estado Dive la transición por trigger Attack tiene prioridad sobre Dive→Idle.
        japi.TriggerAttackAnimation();

        // Tras el dive SIEMPRE se regresa a la órbita del punto de referencia vía ReturnState,
        // que vuela de vuelta a velocidad constante. El Japi no persigue: este retorno fluido
        // es lo que evita el "tirón" rápido que tenía al reincorporarse con suavizado exponencial.
        japi.StateMachine.ChangeState(japi.ReturnState);
    }
}
