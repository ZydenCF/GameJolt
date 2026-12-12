using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Alterna entre dos sprites para indicar al jugador qué botón presionar.
/// Usa tiempo no escalado para funcionar correctamente durante slow motion.
/// </summary>
public class TutorialButtonHint : MonoBehaviour
{
    [Header("Sprites")]
    [Tooltip("Sprite en estado normal (botones sin resaltar).")]
    [SerializeField] private Sprite spriteNormal;

    [Tooltip("Sprite en estado activo (botones resaltados).")]
    [SerializeField] private Sprite spriteActive;

    [Header("Configuración")]
    [Tooltip("Segundos que cada sprite permanece visible antes de alternar.")]
    [SerializeField] private float switchInterval = 0.5f;

    [Header("Referencias")]
    [Tooltip("Image que muestra el sprite de hint.")]
    [SerializeField] private Image hintImage;

    [Tooltip("Contenedor raíz que se activa/desactiva.")]
    [SerializeField] private GameObject hintRoot;

    // ─── Estado interno ───────────────────────────────────────────
    private float timer;
    private bool isShowingActive;
    private bool isRunning;

    // ─── API pública ──────────────────────────────────────────────

    /// <summary>
    /// Muestra el hint y arranca la animación de alternado.
    /// </summary>
    public void Show()
    {
        isRunning = true;
        timer = 0f;
        isShowingActive = false;

        if (hintRoot != null)
            hintRoot.SetActive(true);

        ApplySprite(spriteNormal);
    }

    /// <summary>
    /// Oculta el hint y detiene la animación.
    /// </summary>
    public void Hide()
    {
        isRunning = false;

        if (hintRoot != null)
            hintRoot.SetActive(false);
    }

    // ─── Ciclo de vida ────────────────────────────────────────────

    private void Update()
    {
        if (!isRunning)
            return;

        // Tiempo no escalado para sobrevivir al slow motion del Apallimay
        timer += Time.unscaledDeltaTime;

        if (timer >= switchInterval)
        {
            timer = 0f;
            isShowingActive = !isShowingActive;
            ApplySprite(isShowingActive ? spriteActive : spriteNormal);
        }
    }

    // ─── Utilidades ───────────────────────────────────────────────

    private void ApplySprite(Sprite sprite)
    {
        if (hintImage != null)
            hintImage.sprite = sprite;
    }
}