using UnityEngine;

/// <summary>
/// Estado de patrulla del Charger.
/// Camina a puntos aleatorios dentro de un radio, espera en cada punto.
/// Constantemente lanza un SphereCast forward para detectar al jugador.
/// Si lo detecta → Charge.
/// </summary>
public class ChargerPatrolState : IEnemyState
{
    private ChargerEnemy charger;
    private Vector3 currentTarget;
    private float waitTimer;
    private bool isWaiting;
    private bool hasValidTarget;

    // ─── Anti-atasque ───────────────────────────────────────────────────
    // Mide el avance real en una ventana de tiempo; si el Charger empuja una pared/roca
    // (no recortada del NavMesh) y no progresa, se descarta el destino y se elige otro.
    private Vector3 lastProgressPosition;
    private float stuckCheckTimer;

    // ─── Buffer NonAlloc para el SphereCast de detección ────────────────
    private readonly RaycastHit[] detectionHits = new RaycastHit[8];

    public void Enter(BaseEnemy enemy)
    {
        charger = (ChargerEnemy)enemy;
        isWaiting = false;
        hasValidTarget = false;
        waitTimer = 0f;

        // Limpiar triggers de carga encolados al volver a patrullar para que no se
        // disparen en el estado equivocado de camino al idle/walk.
        charger.ResetChargeTriggers();

        PickNewPatrolPoint();

        // TODO: Trigger animación de caminar idle
        charger.PlayWalkAnimation();
        charger.StartMoveSound();
    }

    public void Update(BaseEnemy enemy)
    {
        // Detección forward constante
        if (DetectPlayer())
        {
            charger.StateMachine.ChangeState(charger.ChargeState);
            return;
        }

        if (isWaiting)
        {
            waitTimer -= Time.deltaTime;

            if (waitTimer <= 0f)
            {
                isWaiting = false;
                charger.PlayWalkAnimation();
                charger.StartMoveSound();
                PickNewPatrolPoint();
            }
        }
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        if (isWaiting || !hasValidTarget)
            return;

        bool reachedDestination = charger.FollowPath(charger.PatrolSpeed);

        if (reachedDestination)
        {
            charger.StopHorizontalMovement();
            isWaiting = true;
            waitTimer = charger.PatrolWaitTime;

            // TODO: Trigger animación de idle/espera
            charger.PlayIdleAnimation();
            charger.StopMoveSound();
            return;
        }

        // Anti-atasque: si en una ventana de tiempo el avance horizontal real fue casi nulo
        // (típico al empujar una pared/roca que el NavMesh no recorta), soltamos este destino
        // y elegimos otro: el cambio de rumbo lo hace girar y despegarse del obstáculo.
        stuckCheckTimer += Time.fixedDeltaTime;
        if (stuckCheckTimer >= charger.StuckCheckInterval)
        {
            Vector3 pos = charger.transform.position;
            float progress = Vector2.Distance(
                new Vector2(pos.x, pos.z),
                new Vector2(lastProgressPosition.x, lastProgressPosition.z));

            if (progress < charger.MinProgressPerCheck)
            {
                charger.StopHorizontalMovement();
                PickNewPatrolPoint();
                return;
            }

            lastProgressPosition = pos;
            stuckCheckTimer = 0f;
        }
    }

    public void Exit(BaseEnemy enemy)
    {
        charger.StopHorizontalMovement();
        charger.StopMoveSound();
    }

    /// <summary>
    /// Lanza un SphereCast forward para detectar al jugador.
    /// Retorna true solo si: cooldown listo, hay línea de visión sin paredes,
    /// y el jugador es alcanzable por NavMesh (no en un saliente ni en el aire).
    /// </summary>
    private bool DetectPlayer()
    {
        // Cooldown anti-spam: no re-enganchar al instante tras Recovery/WallStun.
        if (!charger.IsChargeCooldownReady)
            return false;

        Vector3 origin = charger.transform.position + Vector3.up * 0.5f;
        Vector3 direction = charger.transform.forward;

        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            charger.DetectionRayRadius,
            direction,
            detectionHits,
            charger.DetectionRayDistance,
            charger.DetectionLayer,
            QueryTriggerInteraction.Ignore
        );

        if (hitCount == detectionHits.Length)
        {
            Debug.LogWarning($"[Charger:{charger.name}] Buffer de detección saturado ({hitCount}); el jugador podría no detectarse.", charger);
        }

        for (int i = 0; i < hitCount; i++)
        {
            if (!detectionHits[i].collider.CompareTag("Player"))
                continue;

            // Línea de visión: rechazar si una pared se interpone entre el Charger y el jugador.
            if (Physics.Linecast(origin, detectionHits[i].point, charger.WallLayer, QueryTriggerInteraction.Ignore))
                continue;

            // Alcanzabilidad: no comprometerse a embestir a un jugador en un saliente,
            // sobre geometría no-navegable o en el aire (evita el loop Charge↔Reorient).
            Transform player = charger.PlayerTransform;
            if (player != null && !charger.CanReachPosition(player.position))
                continue;

            return true;
        }

        return false;
    }

    private void PickNewPatrolPoint()
    {
        // Reiniciar la medición de avance: el atasco se evalúa por destino, no acumulado.
        lastProgressPosition = charger.transform.position;
        stuckCheckTimer = 0f;

        Vector3 newPoint;
        if (charger.GetRandomNavMeshPoint(charger.PatrolRadius, out newPoint))
        {
            currentTarget = newPoint;
            hasValidTarget = charger.CalculatePathTo(currentTarget);

            if (!hasValidTarget)
            {
                isWaiting = true;
                waitTimer = charger.PatrolWaitTime * 0.5f;
            }
        }
        else
        {
            isWaiting = true;
            waitTimer = charger.PatrolWaitTime * 0.5f;
        }
    }
}