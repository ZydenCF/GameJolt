/// <summary>
/// Contrato para la acción que se ejecuta cuando un puzzle falla.
/// Implementar en un componente separado del puzzle (SRP).
/// Opcional: no todos los puzzles necesitan un handler de error dedicado.
/// </summary>
public interface IPuzzleError
{
    void Execute();
}
