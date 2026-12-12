/// <summary>
/// Interfaz para puzzles que consumen PuzzleBalls.
/// Permite a PuzzleBall notificar a cualquier puzzle cuando se consume,
/// sin acoplarse a un tipo concreto de puzzle.
/// </summary>
public interface IBallConsumer
{
    void NotifyBallConsumed(PuzzleBall ball);
}