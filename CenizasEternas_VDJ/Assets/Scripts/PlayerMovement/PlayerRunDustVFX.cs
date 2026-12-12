using UnityEngine;

/// <summary>
/// Activa/desactiva el VFX de humo/polvo de pasos según si el jugador se
/// está moviendo ACTIVAMENTE (PlayerMotor.IsActivelyMoving) -- no solo
/// "grounded", que también sería true parado quieto o siendo arrastrado por
/// una plataforma móvil sin input propio.
///
/// SETUP:
/// - Agregar este componente al GameObject del jugador (al lado de
///   PlayerJumpsVFX, PlayerMotor, etc.).
/// - Asignar el GameObject del VFX de humo de correr (el que hoy es hijo
///   directo del jugador sin ningún script controlándolo) al campo Run Dust.
/// </summary>
public class PlayerRunDustVFX : MonoBehaviour
{
    [Tooltip("GameObject con el VFX de humo/polvo de correr (hijo del jugador). Se activa/desactiva según PlayerMotor.IsActivelyMoving.")]
    [SerializeField] private GameObject runDust;

    private PlayerMotor motor;

    private void Awake()
    {
        motor = GetComponent<PlayerMotor>();
    }

    private void Update()
    {
        if (runDust == null || motor == null)
            return;

        runDust.SetActive(motor.IsActivelyMoving);
    }
}
