/// <summary>
/// Interfaz para plataformas que hacen rebotar al jugador al aterrizar sobre ellas.
/// El PlayerMotor detecta esta interfaz y aplica el impulso vertical correspondiente.
/// </summary>
public interface IBouncePlatform
{
    /// <summary>
    /// Retorna la fuerza de rebote de esta plataforma.
    /// El PlayerMotor aplica este valor como impulso vertical al jugador.
    /// </summary>
    float GetBounceForce();
}