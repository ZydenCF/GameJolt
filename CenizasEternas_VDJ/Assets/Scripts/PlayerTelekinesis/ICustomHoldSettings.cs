/// <summary>
/// Implementado opcionalmente por objetos IGrabbable que necesitan un hold
/// point y/o una escala de hold distintos a los genéricos de
/// TelekinesisSystem (ej: Apallimay, que es más grande que el resto de los
/// objetos agarrables y se sostiene sobre la cabeza del jugador en vez de en
/// la mano). TelekinesisSystem chequea esta interfaz al agarrar/mantener/
/// lanzar; si el grabbable no la implementa (o implementa solo una parte),
/// usa sus valores genéricos (holdPoint / holdScaleMultiplier) para lo que
/// falte.
/// </summary>
public interface ICustomHoldSettings
{
    /// <summary>
    /// Multiplicador de escala a usar en vez del holdScaleMultiplier genérico
    /// del sistema. Null = usar el genérico.
    /// </summary>
    float? HoldScaleMultiplierOverride { get; }

    /// <summary>
    /// Si true, TelekinesisSystem usa su AlternateHoldPoint (ej: la cabeza
    /// del jugador) en vez del holdPoint genérico (la mano) mientras este
    /// objeto esté en hold.
    /// </summary>
    bool UseAlternateHoldPoint { get; }
}
