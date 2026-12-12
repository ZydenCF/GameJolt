/// <summary>
/// Contrato para la acción que se ejecuta cuando un puzzle se resuelve correctamente.
/// Implementar en un componente separado del puzzle (SRP).
/// </summary>
public interface IPuzzleSolve
{
    void Execute();
}
