using UnityEngine;

/// <summary>
/// Estado base del Japiñuño: orbita SIEMPRE alrededor de su punto de referencia con
/// variación de altura orgánica. No persigue. Lanza un ataque en picada (JapiDiveAttackState)
/// cuando el jugador entra al radio de ataque (medido desde el punto central) y el cooldown
/// del dive ya se cumplió.
/// </summary>
public class JapiOrbitState : IEnemyState
{
    private JapiEnemy japi;

    // Último centro de órbita conocido, por si el Transform se destruye en runtime.
    private Vector3 cachedOrbitCenter;
    private bool warnedNullCenter;

    // Detección de flanco para la rampa de primer contacto (jugador ENTRA al radio de ataque).
    private bool playerWasInRadius;

    public void Enter(BaseEnemy enemy)
    {
        japi = (JapiEnemy)enemy;
        japi.SetDiving(false);
        japi.ResetVelocity();
        warnedNullCenter = false;

        // Sincronizar el ángulo respecto al centro para continuar desde la posición actual sin saltar.
        if (japi.OrbitCenter != null)
        {
            cachedOrbitCenter = japi.OrbitCenter.position;
            japi.SyncOrbitAngleToNewCenter(cachedOrbitCenter);
        }
        else
        {
            cachedOrbitCenter = japi.GetSavedOrbitCenterPosition();
        }

        // Inicializar el flanco con el estado actual para no disparar una "rampa de primer
        // contacto" espuria al volver de un dive con el jugador todavía dentro del radio.
        playerWasInRadius = japi.IsPlayerInAttackRadius();
    }

    public void Update(BaseEnemy enemy)
    {
        bool playerInRadius = japi.IsPlayerInAttackRadius();

        // Rampa de primer contacto: al ENTRAR el jugador al radio, telegrafiar el primer dive
        // con medio cooldown en vez de picar al instante (sin acortar un cooldown ya en curso).
        if (playerInRadius && !playerWasInRadius)
        {
            japi.SaveOrbitCenterPosition();
            japi.NextDiveAllowedTime = Mathf.Max(japi.NextDiveAllowedTime, Time.time + japi.DiveCooldown * 0.5f);
        }
        playerWasInRadius = playerInRadius;

        // Atacar solo si el jugador está dentro del radio del punto de referencia y el
        // cooldown ya venció. El Japi nunca persigue: si el jugador sale, sigue orbitando aquí.
        if (playerInRadius && Time.time >= japi.NextDiveAllowedTime)
        {
            japi.SaveOrbitCenterPosition();
            japi.StateMachine.ChangeState(japi.DiveAttackState);
        }
    }

    public void FixedUpdate(BaseEnemy enemy)
    {
        // Centro de órbita: usar el Transform si existe; si se destruyó en runtime,
        // caer al último centro cacheado (y advertir una sola vez, no por frame).
        Vector3 center;
        if (japi.OrbitCenter != null)
        {
            center = japi.OrbitCenter.position;
            cachedOrbitCenter = center;
        }
        else
        {
            center = cachedOrbitCenter;
            if (!warnedNullCenter)
            {
                Debug.LogWarning($"[Japi:{japi.name}] OrbitCenter destruido; orbitando alrededor del último centro conocido.", japi);
                warnedNullCenter = true;
            }
        }

        Vector3 targetPosition = japi.CalculateOrbitPosition(center, Time.fixedDeltaTime);
        japi.MoveTowardsSmooth(targetPosition, japi.OrbitSmoothSpeed, Time.fixedDeltaTime);

        Vector3 moveDirection = targetPosition - japi.Rb.position;
        japi.RotateTowardsMovementDirection(moveDirection, japi.RotationSpeed);
    }

    public void Exit(BaseEnemy enemy)
    {
    }
}
