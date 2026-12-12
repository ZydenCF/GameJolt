using UnityEngine;

/// <summary>
/// Activa/desactiva el VFX de humo/polvo de pasos según si el Stomper está
/// caminando/corriendo ACTIVAMENTE (StomperEnemy.IsActivelyMoving) -- no
/// durante el salto de ataque, melee, empujones de separación entre
/// Stompers, o al morir.
///
/// SETUP:
/// - Agregar este componente al mismo GameObject que StomperEnemy (o
///   cualquier hijo del enemigo).
/// - Asignar el GameObject del VFX de humo de correr (el que hoy es hijo
///   directo sin ningún script controlándolo) al campo Run Dust.
/// </summary>
public class StomperRunDustVFX : MonoBehaviour
{
    [Tooltip("GameObject con el VFX de humo/polvo de correr (hijo del Stomper). Se activa/desactiva según StomperEnemy.IsActivelyMoving.")]
    [SerializeField] private GameObject runDust;

    private StomperEnemy stomper;

    private void Awake()
    {
        stomper = GetComponent<StomperEnemy>();
    }

    private void Update()
    {
        if (runDust == null || stomper == null)
            return;

        runDust.SetActive(stomper.IsActivelyMoving);
    }
}
