using UnityEngine;

/// <summary>
/// Componente reutilizable para cualquier escena que necesite un botón de "Regresar al Menú".
/// Se coloca en el GameObject del botón o en un manager de la escena,
/// y se asigna el método al onClick del Button vía Inspector.
/// </summary>
public class ReturnToMenuButton : MonoBehaviour
{
    [SerializeField] private string menuSceneName = "Diorama2.0";

    // Asignar este método al onClick del botón en el Inspector.
    public void OnReturnPressed()
    {
        // Restaurar el timeScale por si veníamos de pausa o muerte (timeScale = 0);
        // de lo contrario el menú quedaría congelado.
        Time.timeScale = 1f;

        // Dejar el GameState global en Menu antes de cargar la escena del menú,
        // para que quede consistente sin depender de que la escena destino lo corrija.
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SetGameState(GameManager.GameState.Menu);
        }

        SceneLoader.LoadScene(menuSceneName);
    }
}
