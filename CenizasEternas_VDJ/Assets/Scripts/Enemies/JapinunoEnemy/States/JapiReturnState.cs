using UnityEngine;

/// <summary>
/// Estado de retorno del Japiñuño.
/// Tras un dive (o al recuperarse de un knockback) vuela de regreso a su órbita alrededor
/// del punto de referencia a VELOCIDAD CONSTANTE, para que el traslado sea fluido y no
/// dispare el "tirón" inicial del suavizado exponencial (lo que hacía que "fuera super rápido").
/// Apunta al punto más cercano del círculo de órbita, de modo que la reincorporación a
/// JapiOrbitState es sin salto. Al llegar → JapiOrbitState.
/// </summary>
public class JapiReturnState : IEnemyState
{
    private JapiEnemy japi;

    public void Enter(BaseEnemy enemy)
    {
        japi = (JapiEnemy)enemy;
        japi.SetDiving(false);
        japi.ResetVelocity();

        // Sin punto de órbita al que volver, orbitar directamente la posición actual.
        if (japi.OrbitCenter == null && !japi.HasSavedOrbitCenter)
        {
            japi.StateMachine.ChangeState(japi.OrbitState);
            return;
        }
    }

    public void Update(BaseEnemy enemy)
    {
        // El retorno es puramente físico (toda la lógica vive en FixedUpdate). El Japi ya no
        // re-detecta para perseguir: una vez de vuelta en la órbita, OrbitState decide si re-ataca.
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        Vector3 target = GetReturnTarget();

        // Velocidad constante (no exponencial): el retorno tras un dive es largo y
        // MoveTowardsSmooth dispararía una velocidad inicial enorme.
        japi.MoveTowardsConstant(target, japi.ReturnSpeed, Time.fixedDeltaTime);

        Vector3 moveDirection = target - japi.Rb.position;
        japi.RotateTowardsMovementDirection(moveDirection, japi.RotationSpeed);

        // Al llegar prácticamente sobre la órbita, devolver el control a OrbitState
        // (que sincroniza su ángulo en Enter, así la reincorporación es sin salto).
        if (Vector3.Distance(japi.Rb.position, target) <= japi.ReturnArrivalThreshold)
            japi.StateMachine.ChangeState(japi.OrbitState);
    }

    public void Exit(BaseEnemy enemy)
    {
        // OrbitState sincroniza su propio ángulo en Enter; nada que recalcular aquí.
    }

    /// <summary>
    /// Punto del círculo de órbita más cercano al Japi (su bearing actual respecto al centro),
    /// a la altura base de vuelo. Al apuntar al punto más cercano, el bearing se mantiene
    /// constante mientras el Japi se acerca radialmente, de modo que el retorno SIEMPRE
    /// converge a velocidad constante sin importar la velocidad de órbita.
    /// </summary>
    private Vector3 GetReturnTarget()
    {
        Vector3 center = japi.OrbitCenter != null
            ? japi.OrbitCenter.position
            : japi.GetSavedOrbitCenterPosition();

        Vector3 offset = japi.Rb.position - center;
        offset.y = 0f;

        Vector3 dir = offset.sqrMagnitude > 1e-4f ? offset.normalized : Vector3.right;

        Vector3 target = center + dir * japi.OrbitRadius;
        target.y = center.y + japi.HeightAboveCenter;
        return target;
    }
}
