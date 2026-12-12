using UnityEngine;
using UnityEngine.SceneManagement;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Utilidad estática para gestionar la carga de escenas y el cierre de la aplicación.
/// No requiere instancia en escena — se llama directamente desde cualquier script.
/// </summary>
public static class SceneLoader
{
    // Método centralizado para cargar escenas por nombre.
    public static void LoadScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogError("[SceneLoader] El nombre de la escena está vacío o es nulo.");
            return;
        }

        SceneManager.LoadScene(sceneName);
    }

    // Cierra la aplicación. En el Editor detiene el Play Mode.
    public static void QuitGame()
    {
#if UNITY_EDITOR
        EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
