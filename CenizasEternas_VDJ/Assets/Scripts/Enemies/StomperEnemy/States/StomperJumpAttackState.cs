using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Estado de salto de ataque del Stomper.
///
/// Flujo:
///   1. Enter: valida el destino (NavMesh + raycast de suelo). Si falla → aborta a Chase.
///   2. Calcula la parábola hacia el suelo real bajo el jugador.
///   3. FixedUpdate: interpola posición (Y lerpeado entre despegue y suelo objetivo + componente parabólica).
///   4. CompleteLanding: hace snap al suelo, ejecuta el AoE (OverlapSphere) y transiciona.
///
/// La gravedad de BaseEnemy se desactiva automáticamente mientras IsAirborneAttacking = true.
/// El knockback no puede interrumpir el salto (ver StomperEnemy.CanBeKnockedBackInCurrentState).
/// </summary>
public class StomperJumpAttackState : IEnemyState
{
    private StomperEnemy stomper;

    // ─── Parábola ───────────────────────────────────────────────────────
    private Vector3 jumpStartPosition;
    private Vector3 jumpTargetPosition;
    private float jumpTimer;
    private bool isJumping;
    private float landingTimer;
    private bool isLanding;

    // Origen del AoE: si se hizo snap al suelo, es el punto de impacto; si no, fallback al transform.
    private Vector3 stompAoEOrigin;

    // ─── Buffer NonAlloc para el OverlapSphere de daño ──────────────────
    private readonly Collider[] stompHits = new Collider[16];

    // Dedup por IDamageable para evitar daño múltiple cuando un target tiene varios colliders.
    private readonly HashSet<IDamageable> damagedThisStomp = new HashSet<IDamageable>();

    private const float LANDING_RECOVERY_TIME = 0.6f;

    public void Enter(BaseEnemy enemy)
    {
        stomper = (StomperEnemy)enemy;
        jumpTimer = 0f;
        isJumping = false;
        isLanding = false;

        jumpStartPosition = stomper.transform.position;

        // ─── Validación del destino ────────────────────────────────────
        // 1. Necesitamos referencia al jugador.
        Transform player = stomper.PlayerTransform;
        if (player == null)
        {
            AbortJump();
            return;
        }

        // 2. Muestrear NavMesh cerca del jugador para asegurar que aterrizamos en suelo navegable.
        if (!NavMesh.SamplePosition(player.position, out NavMeshHit navHit, stomper.JumpTargetSampleRadius, NavMesh.AllAreas))
        {
            // Jugador fuera del NavMesh (volando, en aire, sobre un void) → no saltar.
            AbortJump();
            return;
        }

        // 3. Raycast vertical hacia abajo para encontrar el suelo real bajo el punto navegable.
        Vector3 candidateXZ = new Vector3(navHit.position.x, jumpStartPosition.y, navHit.position.z);
        if (!stomper.TryFindGroundUnder(candidateXZ, stomper.JumpRaycastStartHeight, stomper.JumpRaycastMaxDistance, out Vector3 groundPoint))
        {
            AbortJump();
            return;
        }

        // 4. Clamp del delta de altura: si el destino está demasiado alto/bajo, abortar.
        float verticalDelta = groundPoint.y - jumpStartPosition.y;
        if (verticalDelta > stomper.JumpMaxRiseClamp || -verticalDelta > stomper.JumpMaxDropClamp)
        {
            AbortJump();
            return;
        }

        // 5. (Opcional) Verificar que no haya muros entre el origen y destino en el plano NavMesh.
        if (NavMesh.Raycast(jumpStartPosition, navHit.position, out _, NavMesh.AllAreas))
        {
            // Hay una porción no-navegable en la línea recta. Abortar para no estrellarse.
            AbortJump();
            return;
        }

        // ─── Compromiso: el salto procede ──────────────────────────────
        jumpTargetPosition = groundPoint;

        // Rotar hacia el objetivo
        Vector3 direction = jumpTargetPosition - jumpStartPosition;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.01f)
        {
            stomper.transform.rotation = Quaternion.LookRotation(direction);
        }

        isJumping = true;
        stomper.IsAirborneAttacking = true;
        stomper.PlayStompStartAnimation();
        stomper.PlayJumpSound();
    }

    /// <summary>
    /// Aborta el salto antes de comprometerse. El estado retorna a Chase sin disparar
    /// animación de salto ni AoE. Útil cuando el destino es inválido (sin suelo, sin NavMesh).
    /// </summary>
    private void AbortJump()
    {
        // No setear IsAirborneAttacking ni reproducir animación: el estado nunca empezó.
        stomper.StateMachine.ChangeState(stomper.ChaseState);
    }

    public void Update(BaseEnemy enemy)
    {
        if (isLanding)
        {
            landingTimer -= Time.deltaTime;

            if (landingTimer <= 0f)
            {
                ExitToNextState();
            }

            return;
        }

        if (!isJumping)
            return;

        jumpTimer += Time.deltaTime;

        if (jumpTimer >= stomper.JumpDuration)
        {
            CompleteLanding();
        }
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        if (!isJumping)
            return;

        // Calcular posición en la parábola
        float normalizedTime = Mathf.Clamp01(jumpTimer / stomper.JumpDuration);

        // Interpolación horizontal lineal
        Vector3 horizontalPosition = Vector3.Lerp(jumpStartPosition, jumpTargetPosition, normalizedTime);

        // Componente vertical parabólica: 4h * t * (1 - t) donde h = altura del arco
        float verticalOffset = 4f * stomper.JumpHeight * normalizedTime * (1f - normalizedTime);

        // Y se interpola entre la altura de despegue y la altura del suelo real, MÁS el arco parabólico.
        // Así el aterrizaje termina exactamente en la altura validada (no en la altura de despegue).
        float lerpedY = Mathf.Lerp(jumpStartPosition.y, jumpTargetPosition.y, normalizedTime);
        Vector3 newPosition = new Vector3(horizontalPosition.x, lerpedY + verticalOffset, horizontalPosition.z);

        // Mover por Rigidbody manteniendo consistencia con el sistema de física.
        // ShouldApplyGravity() retorna false durante el salto, así no compite con la integración.
        Vector3 requiredVelocity = (newPosition - stomper.transform.position) / Time.fixedDeltaTime;
        stomper.Rb.linearVelocity = requiredVelocity;
    }

    public void Exit(BaseEnemy enemy)
    {
        // Zero total de velocidad para que ninguna ruta de salida (CompleteLanding,
        // interrupción externa, muerte) deje residuo de la parábola al siguiente estado.
        stomper.Rb.linearVelocity = Vector3.zero;

        // Limpiar el flag aéreo siempre, sin importar el camino de salida.
        stomper.IsAirborneAttacking = false;
    }

    private void CompleteLanding()
    {
        isJumping = false;
        isLanding = true;
        landingTimer = LANDING_RECOVERY_TIME;

        // Limpiar el flag aéreo: a partir de aquí, gravedad y knockback vuelven a operar normalmente.
        stomper.IsAirborneAttacking = false;

        // Intentar snap al suelo: si la parábola termina ligeramente arriba/abajo del suelo real,
        // raycast vertical desde un pelín por encima para clavar la posición Y.
        bool grounded = stomper.TryFindGroundUnder(
            stomper.transform.position,
            stomper.LandingSnapStartHeight,
            stomper.LandingSnapMaxDistance,
            out Vector3 groundHit
        );

        if (grounded)
        {
            // Snap exacto al suelo y guardar el origen para el AoE.
            // Se usa Rb.position en vez de transform.position para mantener sincronía
            // con el motor de física (evita desync transform↔rigidbody en el siguiente step).
            Vector3 snapped = stomper.transform.position;
            snapped.y = groundHit.y;
            stomper.Rb.position = snapped;
            stompAoEOrigin = groundHit;

            stomper.Rb.linearVelocity = Vector3.zero;
            PerformStompDamage();
            stomper.PlayStompEndAnimation();
            stomper.PlayLandSound();
            stomper.PlayGroundSlamEffect();
        }
        else
        {
            // Aterrizaje fallido (sin suelo bajo el Stomper): no aplicar AoE ni animación.
            // Dejar que la gravedad de BaseEnemy lo haga caer naturalmente.
            stomper.Rb.linearVelocity = Vector3.zero;
        }

        // Registrar el cooldown sin importar si el aterrizaje fue limpio o no:
        // no queremos que el Stomper intente saltar otra vez al instante.
        stomper.MarkJumpCompleted();
        stomper.MarkAttackCompleted();
    }

    /// <summary>
    /// Decide a qué estado pasar tras los 0.6s de recuperación.
    /// Si el jugador desapareció o salió de rango → Patrol. Si no → Chase.
    /// Evita el doble brinco Jump → Chase → Patrol cuando el mundo cambia mid-salto.
    /// </summary>
    private void ExitToNextState()
    {
        if (stomper.PlayerTransform == null || !stomper.IsPlayerInDetectionRange())
        {
            stomper.StateMachine.ChangeState(stomper.PatrolState);
        }
        else
        {
            stomper.StateMachine.ChangeState(stomper.ChaseState);
        }
    }

    private void PerformStompDamage()
    {
        // OverlapSphere centrado en el punto de impacto: semánticamente correcto para
        // un AoE instantáneo y evita el bug "initial overlap" del SphereCast
        // (Unity no reporta colliders ya dentro del volumen inicial del sweep).
        int hitCount = Physics.OverlapSphereNonAlloc(
            stompAoEOrigin,
            stomper.StompDamageRadius,
            stompHits,
            stomper.StompTargetLayer,
            QueryTriggerInteraction.Ignore
        );

        if (hitCount == stompHits.Length)
        {
            Debug.LogWarning($"[Stomper:{stomper.name}] Buffer de stompHits saturado ({hitCount}); pueden ignorarse targets.", stomper);
        }

        damagedThisStomp.Clear();

        for (int i = 0; i < hitCount; i++)
        {
            IDamageable damageable = stompHits[i].GetComponentInParent<IDamageable>();
            if (damageable == null || !damageable.IsAlive)
                continue;

            // Dedup: un IDamageable con varios colliders no debe recibir daño N veces.
            if (!damagedThisStomp.Add(damageable))
                continue;

            // Knockback horizontal: desde el stomper hacia el hit.
            Vector3 knockbackDirection = stompHits[i].transform.position - stomper.transform.position;
            knockbackDirection.y = 0f;

            if (knockbackDirection.sqrMagnitude < 0.01f)
                knockbackDirection = stomper.transform.forward;

            knockbackDirection.Normalize();

            DamageInfo damageInfo = new DamageInfo(
                stomper.StompDamage,
                knockbackDirection,
                stomper.StompKnockbackForce,
                true,
                stomper.gameObject
            );

            // El knockback se aplica vía DamageInfo en el pipeline canónico
            // (PlayerHealth.OnDamaged → PlayerMotor.HandleDamage → ApplyKnockback).
            // No invocar IKnockbackable.ApplyKnockback aquí: causaría doble-knockback
            // y saltaría los i-frames del jugador.
            damageable.TakeDamage(damageInfo);
        }
    }
}