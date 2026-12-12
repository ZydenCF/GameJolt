using UnityEngine;

/// <summary>
/// Desplaza los créditos hacia arriba en loop infinito.
/// El texto inicia debajo de la pantalla y sube hasta salir por arriba, luego se resetea.
/// No requiere máscara ni panel contenedor.
/// </summary>
public class CreditsScroller : MonoBehaviour
{
    [Header("Referencia")]
    [SerializeField] private RectTransform creditsTransform;

    [Header("Configuración")]
    [SerializeField] private float scrollSpeed = 50f;

    private float startPositionY;
    private float resetPositionY;

    private void Start()
    {
        CalculatePositions();
        creditsTransform.anchoredPosition = new Vector2(creditsTransform.anchoredPosition.x, startPositionY);
    }

    private void Update()
    {
        Vector2 position = creditsTransform.anchoredPosition;
        position.y += scrollSpeed * Time.deltaTime;
        creditsTransform.anchoredPosition = position;

        // Si todo el texto ya salió por arriba, reseteamos abajo.
        if (position.y >= resetPositionY)
        {
            position.y = startPositionY;
            creditsTransform.anchoredPosition = position;
        }
    }

    private void CalculatePositions()
    {
        float screenHeight = Screen.height;
        float creditsHeight = creditsTransform.rect.height;

        // Inicia justo debajo de la pantalla.
        startPositionY = -screenHeight;

        // Se resetea cuando todo el texto salió por arriba.
        resetPositionY = creditsHeight;
    }
}