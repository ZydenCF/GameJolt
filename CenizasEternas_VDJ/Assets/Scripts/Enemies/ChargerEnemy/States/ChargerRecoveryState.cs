using UnityEngine;

/// <summary>
/// Estado de recuperaci�n del Charger.
/// Se activa despu�s de impactar al jugador durante la carga.
/// Pausa breve para darle al jugador espacio (ya est� en knockback),
/// luego vuelve a patrullar.
/// </summary>
public class ChargerRecoveryState : IEnemyState
{
    private ChargerEnemy charger;
    private float recoveryTimer;

    public void Enter(BaseEnemy enemy)
    {
        charger = (ChargerEnemy)enemy;
        recoveryTimer = charger.RecoveryDuration;

        // Un impacto exitoso es un cierre limpio del ciclo de embestida: resetear el contador de fallos.
        charger.ResetFailedCharges();

        charger.StopHorizontalMovement();

        // Recovery es un estado quieto: resetear la locomoción a idle (Speed=0) para que el
        // blend tree no muestre la pose de correr heredada de la carga, y disparar el frenado.
        charger.PlayIdleAnimation();
        charger.PlayStopChargeAnimation();
    }

    public void Update(BaseEnemy enemy)
    {
        recoveryTimer -= Time.deltaTime;

        if (recoveryTimer <= 0f)
        {
            charger.StateMachine.ChangeState(charger.PatrolState);
        }
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        // Sin movimiento durante recovery
    }

    public void Exit(BaseEnemy enemy)
    {
        // Armar el cooldown para que Patrol no re-detecte y re-embista al instante.
        charger.ArmChargeCooldown();
    }
}