using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Estado de golpe melee del Stomper.
/// Se activa cuando el jugador está demasiado cerca para saltar.
/// Tiene un windup (preparación) antes de activar el daño con OverlapSphere.
/// Tras el golpe: si el jugador sigue en melee, encadena otro swing in-place;
/// si quedó en rango de salto → JumpAttack; si no → Chase.
/// </summary>
public class StomperMeleeSwipeState : IEnemyState
{
    private StomperEnemy stomper;

    private float stateTimer;
    private bool hasDealDamage;

    // ─── Buffer NonAlloc para el OverlapSphere de daño ──────────────────
    private readonly Collider[] meleeHits = new Collider[16];

    // Dedup por IDamageable para evitar daño múltiple con targets multi-collider.
    private readonly HashSet<IDamageable> damagedThisSwipe = new HashSet<IDamageable>();

    public void Enter(BaseEnemy enemy)
    {
        stomper = (StomperEnemy)enemy;
        BeginSwing();
    }

    /// <summary>
    /// Inicializa los timers y dispara la animación de un swing.
    /// Se reutiliza desde DecideNextState para encadenar swings sin transición de estado.
    /// </summary>
    private void BeginSwing()
    {
        stateTimer = 0f;
        hasDealDamage = false;

        stomper.StopHorizontalMovement();

        // Rotar hacia el jugador antes de atacar.
        Transform player = stomper.PlayerTransform;
        if (player != null)
        {
            Vector3 direction = player.position - stomper.transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.01f)
            {
                stomper.transform.rotation = Quaternion.LookRotation(direction);
            }
        }

        stomper.PlayMeleeAnimation();
    }

    public void Update(BaseEnemy enemy)
    {
        stateTimer += Time.deltaTime;

        // Activar daño en el momento del windup.
        if (!hasDealDamage && stateTimer >= stomper.MeleeWindupTime)
        {
            hasDealDamage = true;
            PerformMeleeDamage();
        }

        // Esperar a que termine la animación completa.
        if (stateTimer >= stomper.MeleeTotalTime)
        {
            DecideNextState();
        }
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        // Enforce el contrato "plantado": cualquier velocidad horizontal introducida
        // por colisiones (ej: jugador empujando al Stomper) se cancela cada paso de física.
        stomper.StopHorizontalMovement();
    }

    public void Exit(BaseEnemy enemy)
    {
        // Registrar el cooldown de cadena para que Chase no salte al siguiente ataque al instante.
        stomper.MarkAttackCompleted();
    }

    private void PerformMeleeDamage()
    {
        // OverlapSphere desde el frente del Stomper. Más fiable que SphereCast para
        // detectar al jugador a quemarropa (SphereCast no reporta colliders ya dentro
        // del volumen inicial del sweep).
        Vector3 meleeOrigin = stomper.transform.position + Vector3.up * 0.5f + stomper.transform.forward * 0.5f;

        int hitCount = Physics.OverlapSphereNonAlloc(
            meleeOrigin,
            stomper.MeleeDamageRadius,
            meleeHits,
            stomper.MeleeTargetLayer,
            QueryTriggerInteraction.Ignore
        );

        if (hitCount == meleeHits.Length)
        {
            Debug.LogWarning($"[Stomper:{stomper.name}] Buffer de meleeHits saturado ({hitCount}); pueden ignorarse targets.", stomper);
        }

        damagedThisSwipe.Clear();

        for (int i = 0; i < hitCount; i++)
        {
            IDamageable damageable = meleeHits[i].GetComponentInParent<IDamageable>();
            if (damageable == null || !damageable.IsAlive)
                continue;

            if (!damagedThisSwipe.Add(damageable))
                continue;

            Vector3 knockbackDirection = meleeHits[i].transform.position - stomper.transform.position;
            knockbackDirection.y = 0f;

            if (knockbackDirection.sqrMagnitude < 0.01f)
                knockbackDirection = stomper.transform.forward;

            knockbackDirection.Normalize();

            DamageInfo damageInfo = new DamageInfo(
                stomper.MeleeDamage,
                knockbackDirection,
                stomper.MeleeKnockbackForce,
                true,
                stomper.gameObject
            );

            // El knockback va vía DamageInfo (pipeline canónico).
            // No llamar IKnockbackable.ApplyKnockback directo: doble knockback + bypass de i-frames.
            damageable.TakeDamage(damageInfo);
        }
    }

    private void DecideNextState()
    {
        float distanceToPlayer = stomper.GetDistanceToPlayer();

        // Si el jugador quedó en rango de salto → JumpAttack.
        if (distanceToPlayer >= stomper.JumpAttackMinRange && distanceToPlayer <= stomper.JumpAttackMaxRange)
        {
            stomper.StateMachine.ChangeState(stomper.JumpAttackState);
            return;
        }

        // Si sigue en rango de melee → encadenar otro swing in-place.
        // EnemyStateMachine.ChangeState ignora transiciones al mismo estado, así que
        // resetear los timers internos y reproducir el swing es la forma correcta
        // de evitar el ping-pong Melee ↔ Chase ↔ Melee (que recalculaba paths inútilmente
        // y re-disparaba la animación con triggers encolados).
        if (distanceToPlayer <= stomper.MeleeRange)
        {
            BeginSwing();
            return;
        }

        // Si no, volver a Chase para reposicionarse.
        stomper.StateMachine.ChangeState(stomper.ChaseState);
    }
}
