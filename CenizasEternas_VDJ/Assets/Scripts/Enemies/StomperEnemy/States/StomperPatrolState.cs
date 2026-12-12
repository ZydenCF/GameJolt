using UnityEngine;

/// <summary>
/// Estado de patrulla del Stomper.
/// Camina a puntos aleatorios dentro de un radio, espera en cada punto,
/// y transiciona a Chase si detecta al jugador.
/// </summary>
public class StomperPatrolState : IEnemyState
{
    private StomperEnemy stomper;
    private Vector3 currentTarget;
    private float waitTimer;
    private bool isWaiting;
    private bool hasValidTarget;

    public void Enter(BaseEnemy enemy)
    {
        stomper = (StomperEnemy)enemy;
        isWaiting = false;
        hasValidTarget = false;
        waitTimer = 0f;

        PickNewPatrolPoint();

        // TODO: Trigger animación de caminar idle
        stomper.PlayWalkAnimation();
    }

    public void Update(BaseEnemy enemy)
    {
        // Verificar si el jugador está en rango de detección → Chase
        if (stomper.IsPlayerInDetectionRange())
        {
            stomper.StateMachine.ChangeState(stomper.ChaseState);
            return;
        }

        if (isWaiting)
        {
            waitTimer -= Time.deltaTime;

            if (waitTimer <= 0f)
            {
                isWaiting = false;
                PickNewPatrolPoint();
                stomper.PlayWalkAnimation();
            }
        }
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        if (isWaiting || !hasValidTarget)
            return;

        // Seguir la ruta calculada
        bool reachedDestination = stomper.FollowPath(stomper.PatrolSpeed);

        if (reachedDestination)
        {
            stomper.StopHorizontalMovement();
            isWaiting = true;
            waitTimer = stomper.PatrolWaitTime;

            // TODO: Trigger animación de idle/espera
            stomper.PlayIdleAnimation();
        }
    }

    public void Exit(BaseEnemy enemy)
    {
        stomper.StopHorizontalMovement();
    }

    private void PickNewPatrolPoint()
    {
        Vector3 newPoint;
        if (stomper.GetRandomNavMeshPoint(stomper.PatrolRadius, out newPoint))
        {
            currentTarget = newPoint;
            hasValidTarget = stomper.CalculatePathTo(currentTarget);

            if (!hasValidTarget)
            {
                // Si no se pudo calcular ruta, esperar y reintentar
                isWaiting = true;
                waitTimer = stomper.PatrolWaitTime * 0.5f;
            }
        }
        else
        {
            // Si no encontró punto válido, esperar y reintentar
            isWaiting = true;
            waitTimer = stomper.PatrolWaitTime * 0.5f;
        }
    }
}