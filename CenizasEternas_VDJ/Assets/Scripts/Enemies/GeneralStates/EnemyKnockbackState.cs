using UnityEngine;

/// <summary>
/// Estado genérico de knockback compartido por todos los enemigos.
/// Recibe el impulso al entrar, espera la duración configurada,
/// y luego devuelve el control al estado de Chase o Patrol según
/// si el jugador sigue en rango de detección.
/// </summary>
public class EnemyKnockbackState : IEnemyState
{
    private BaseEnemy enemy;

    // ─── Parámetros del knockback ────────────────────────────────────────
    private Vector3 knockbackDirection;
    private float knockbackForce;
    private float duration;

    private float timer;

    /// <summary>
    /// Configura el knockback antes de entrar al estado.
    /// Debe llamarse justo antes de ChangeState(knockbackState).
    /// </summary>
    public void Setup(Vector3 direction, float force, float knockbackDuration)
    {
        knockbackDirection = direction;
        knockbackForce = force;
        duration = knockbackDuration;
    }

    public void Enter(BaseEnemy baseEnemy)
    {
        enemy = baseEnemy;
        timer = 0f;

        // Detener movimiento horizontal antes de aplicar el impulso
        enemy.StopHorizontalMovement();

        // Aplicar impulso de knockback al Rigidbody
        Vector3 impulse = knockbackDirection.normalized * knockbackForce;
        // Preservamos la velocidad Y para no cancelar gravedad ni saltos
        impulse.y = 0f;
        enemy.Rb.AddForce(impulse, ForceMode.Impulse);

        // TODO: Trigger animación de hit reaction
    }

    public void Update(BaseEnemy baseEnemy)
    {
        timer += Time.deltaTime;

        if (timer >= duration)
            DecideNextState();
    }

    public void FixedUpdate(BaseEnemy baseEnemy)
    {
        // Sin movimiento controlado durante el knockback,
        // el Rigidbody se encarga de la inercia naturalmente.
    }

    public void Exit(BaseEnemy baseEnemy)
    {
        // Freno suave al salir para evitar que el enemigo llegue
        // al siguiente estado con velocidad horizontal residual.
        enemy.StopHorizontalMovement();
    }

    // ─── Lógica de transición ────────────────────────────────────────────

    private void DecideNextState()
    {
        // Reutilizamos el sistema de detección del jugador de BaseEnemy
        // para decidir si perseguir o patrullar al recuperarse.
        if (enemy.IsPlayerInDetectionRange())
            enemy.TransitionToChaseState();
        else
            enemy.TransitionToPatrolState();
    }
}