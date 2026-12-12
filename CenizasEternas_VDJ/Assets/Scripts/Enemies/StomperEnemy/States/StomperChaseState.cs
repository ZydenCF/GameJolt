using UnityEngine;

/// <summary>
/// Estado de persecución del Stomper.
/// Persigue al jugador recalculando la ruta periódicamente.
/// Decide entre JumpAttack o MeleeSwipe según la distancia al jugador,
/// respetando cooldowns y verificando que el destino del salto sea alcanzable.
/// Vuelve a Patrol si pierde al jugador, o si fallan N recalculaciones seguidas.
/// </summary>
public class StomperChaseState : IEnemyState
{
    private StomperEnemy stomper;
    private float pathRecalculateTimer;
    private int consecutivePathFailures;

    public void Enter(BaseEnemy enemy)
    {
        stomper = (StomperEnemy)enemy;
        consecutivePathFailures = 0;

        // StopHorizontalMovement preserva Y para que la gravedad opere si Chase se entra
        // mientras el Stomper aún cae (post-knockback aéreo, post-aterrizaje fallido, etc.).
        stomper.StopHorizontalMovement();

        // Calcular ruta inmediatamente al entrar; setear el timer al intervalo completo
        // para no recalcular dos veces en el primer frame post-Enter.
        RecalculatePathToPlayer();
        pathRecalculateTimer = stomper.ChasePathRecalculateInterval;

        stomper.PlayRunAnimation();
        stomper.StartRunSound();
    }

    public void Update(BaseEnemy enemy)
    {
        Transform player = stomper.PlayerTransform;
        if (player == null)
        {
            stomper.StateMachine.ChangeState(stomper.PatrolState);
            return;
        }

        // Si el jugador salió del rango de detección → volver a patrullar.
        if (!stomper.IsPlayerInDetectionRange())
        {
            stomper.StateMachine.ChangeState(stomper.PatrolState);
            return;
        }

        float distanceToPlayer = stomper.GetDistanceToPlayer();

        // Respeta el cooldown entre ataques consecutivos para evitar oscilación.
        bool attackChainReady = Time.time >= stomper.LastAttackEndTime + stomper.AttackChainCooldown;

        // Si está dentro del rango de melee → golpe melee.
        if (attackChainReady && distanceToPlayer <= stomper.MeleeRange)
        {
            stomper.StateMachine.ChangeState(stomper.MeleeSwipeState);
            return;
        }

        // Si está dentro del rango de salto → saltar.
        // Partición: > MeleeRange y <= JumpAttackMaxRange. Sin dead-zone entre Melee y Jump.
        // Además del cooldown general, hay un cooldown específico para anti-spam de salto,
        // y el destino debe ser alcanzable por NavMesh (CanReachPosition).
        bool jumpCooldownReady = Time.time >= stomper.LastJumpEndTime + stomper.JumpAttackCooldown;
        bool inJumpRange = distanceToPlayer > stomper.MeleeRange && distanceToPlayer <= stomper.JumpAttackMaxRange;

        if (attackChainReady && jumpCooldownReady && inJumpRange && stomper.CanReachPosition(player.position))
        {
            stomper.StateMachine.ChangeState(stomper.JumpAttackState);
            return;
        }

        // Recalcular ruta periódicamente mientras persigue.
        pathRecalculateTimer -= Time.deltaTime;
        if (pathRecalculateTimer <= 0f)
        {
            RecalculatePathToPlayer();
            pathRecalculateTimer = stomper.ChasePathRecalculateInterval;
        }
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        // Seguir la ruta hacia el jugador.
        stomper.FollowPath(stomper.ChaseSpeed);
    }

    public void Exit(BaseEnemy enemy)
    {
        stomper.StopHorizontalMovement();
        stomper.StopRunSound();
    }

    private void RecalculatePathToPlayer()
    {
        Transform player = stomper.PlayerTransform;
        if (player == null)
        {
            return;
        }

        bool success = stomper.CalculatePathTo(player.position);

        if (success)
        {
            consecutivePathFailures = 0;
            return;
        }

        consecutivePathFailures++;

        // Si fallamos demasiadas veces seguidas, el jugador está en un punto inalcanzable
        // por NavMesh (en el aire, sobre geometría no-walkable, fuera del mesh).
        // Volver a patrullar para no quedarse trabado siguiendo una ruta vieja.
        if (consecutivePathFailures >= stomper.ChaseMaxPathFailures)
        {
            stomper.StateMachine.ChangeState(stomper.PatrolState);
        }
    }
}
