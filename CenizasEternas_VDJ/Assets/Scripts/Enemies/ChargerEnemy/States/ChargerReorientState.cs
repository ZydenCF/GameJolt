using UnityEngine;

/// <summary>
/// Estado de reorientación del Charger tras fallar una embestida.
/// Frena completamente, gira hacia el jugador durante un tiempo configurable,
/// y luego vuelve a ChargeState para reintentar la embestida.
/// 
/// Transiciones:
/// - Timer agotado → ChargeState
/// </summary>
public class ChargerReorientState : IEnemyState
{
    private ChargerEnemy charger;
    private float reorientTimer;

    public void Enter(BaseEnemy enemy)
    {
        charger = (ChargerEnemy)enemy;
        reorientTimer = charger.ReorientDuration;

        // Frenar inmediatamente al entrar
        charger.StopHorizontalMovement();

        // Reorient gira en el sitio sin trasladarse: resetear la locomoción a idle (Speed=0)
        // para que el blend tree no muestre la pose de correr heredada de la carga, y frenar.
        charger.PlayIdleAnimation();
        charger.PlayStopChargeAnimation();
    }

    public void Update(BaseEnemy enemy)
    {
        reorientTimer -= Time.deltaTime;

        // Girar hacia el jugador durante toda la reorientación
        Transform player = charger.PlayerTransform;
        if (player != null)
        {
            charger.RotateTowards(player.position, charger.ReorientTurnSpeed);
        }

        // Cuando termina el timer, revalidar antes de re-cargar.
        if (reorientTimer <= 0f)
        {
            // Si el jugador desapareció, salió de rango o ya no es alcanzable
            // (se escondió, saltó a un saliente), desistir en lugar de re-cargar al vacío.
            bool playerStillEngageable =
                player != null &&
                charger.IsPlayerInDetectionRange() &&
                charger.CanReachPosition(player.position);

            if (playerStillEngageable)
            {
                charger.StateMachine.ChangeState(charger.ChargeState);
            }
            else
            {
                charger.ResetFailedCharges();
                charger.ArmChargeCooldown();
                charger.StateMachine.ChangeState(charger.PatrolState);
            }
        }
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        // Sin movimiento durante la reorientación
    }

    public void Exit(BaseEnemy enemy)
    {
        // Nada que limpiar — la carga se encargará de su propio Enter
    }
}