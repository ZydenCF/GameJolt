using UnityEngine;

/// <summary>
/// Máquina de estados simple para enemigos.
/// Solo gestiona el estado actual y delega la lógica al estado activo.
/// No contiene lógica de transición; cada estado decide cuándo transicionar.
/// </summary>
public class EnemyStateMachine
{
    private IEnemyState currentState;
    private BaseEnemy owner;

    public IEnemyState CurrentState => currentState;

    public EnemyStateMachine(BaseEnemy owner)
    {
        this.owner = owner;
    }

    /// <summary>
    /// Inicializa la máquina con un estado inicial sin llamar Exit (no hay estado previo).
    /// </summary>
    public void Initialize(IEnemyState startingState)
    {
        currentState = startingState;
        currentState.Enter(owner);
    }

    /// <summary>
    /// Cambia al nuevo estado. Llama Exit del actual y Enter del nuevo.
    /// Ignora transiciones al mismo estado.
    /// </summary>
    public void ChangeState(IEnemyState newState)
    {
        if (newState == currentState)
            return;

        currentState.Exit(owner);
        currentState = newState;
        currentState.Enter(owner);
    }

    public void Update()
    {
        currentState?.Update(owner);
    }

    public void FixedUpdate()
    {
        currentState?.FixedUpdate(owner);
    }
}