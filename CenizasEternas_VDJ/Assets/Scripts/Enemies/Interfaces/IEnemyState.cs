/// <summary>
/// Interfaz para los estados de la máquina de estados de enemigos.
/// Cada estado define su comportamiento en Enter, Update, FixedUpdate y Exit.
/// Las transiciones son responsabilidad de cada estado, no de la máquina.
/// </summary>
public interface IEnemyState
{
    /// <summary>Se llama al entrar al estado. Inicialización y setup.</summary>
    void Enter(BaseEnemy enemy);

    /// <summary>Lógica por frame: detección, toma de decisiones, animaciones.</summary>
    void Update(BaseEnemy enemy);

    /// <summary>Lógica de física: movimiento con Rigidbody, fuerzas.</summary>
    void FixedUpdate(BaseEnemy enemy);

    /// <summary>Se llama al salir del estado. Limpieza.</summary>
    void Exit(BaseEnemy enemy);
}