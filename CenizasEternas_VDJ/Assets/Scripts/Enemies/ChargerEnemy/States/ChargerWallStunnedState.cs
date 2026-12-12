using UnityEngine;

/// <summary>
/// Estado de stun contra pared del Charger.
/// Se activa cuando el Charger impacta una pared durante la carga.
/// Queda inm�vil por un tiempo configurable y luego vuelve a patrullar.
/// </summary>
public class ChargerWallStunnedState : IEnemyState
{
    private ChargerEnemy charger;
    private float stunTimer;

    public void Enter(BaseEnemy enemy)
    {
        charger = (ChargerEnemy)enemy;
        stunTimer = charger.WallStunDuration;

        // Impactar una pared es un cierre real del ciclo de embestida: resetear el contador de fallos.
        charger.ResetFailedCharges();

        charger.StopHorizontalMovement();

        // Detener la locomoción (Speed=0) y disparar la reacción de frenazo/stun.
        // Son parámetros distintos del Animator (float Speed + trigger StopCharge), no compiten.
        charger.PlayIdleAnimation();
        charger.PlayStopChargeAnimation();
        // TODO: VFX de impacto contra pared
    }

    public void Update(BaseEnemy enemy)
    {
        stunTimer -= Time.deltaTime;

        if (stunTimer <= 0f)
        {
            charger.StateMachine.ChangeState(charger.PatrolState);
        }
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        // Sin movimiento durante el stun
    }

    public void Exit(BaseEnemy enemy)
    {
        // Armar el cooldown para que el Patrol post-stun no re-detecte y re-embista al instante.
        charger.ArmChargeCooldown();
    }
}