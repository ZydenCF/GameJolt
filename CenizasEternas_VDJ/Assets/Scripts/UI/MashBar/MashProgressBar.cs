using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Barra de progreso que se llena mediante spameo de un método público.
/// Se vacía sola con el tiempo si no se spamea.
/// Al llenarse dispara OnFilled y se oculta automáticamente.
/// Reutilizable para cualquier mecánica de mash/spam en el juego.
/// </summary>
public class MashProgressBar : MonoBehaviour
{
    [Header("Configuración")]
    [Tooltip("Cuánto progreso suma cada mash (0-1).")]
    [SerializeField] private float fillAmountPerMash = 0.15f;

    [Tooltip("Velocidad de vaciado automático por segundo cuando no se spamea.")]
    [SerializeField] private float drainSpeed = 0.2f;

    [Tooltip("Segundos sin mash antes de que empiece a vaciarse.")]
    [SerializeField] private float drainDelay = 0.3f;

    [Header("Referencias UI")]
    [Tooltip("Image con Fill Method para mostrar el progreso.")]
    [SerializeField] private Image fillImage;

    [Tooltip("Contenedor raíz de la barra. Se activa/desactiva automáticamente.")]
    [SerializeField] private GameObject barRoot;

    [Tooltip("Hint de botones que se muestra mientras la barra está activa.")]
    [SerializeField] private TutorialButtonHint buttonHint;

    /// <summary>Se dispara cuando la barra llega al 100%.</summary>
    public event Action OnFilled;

    private float currentFill;
    private float timeSinceLastMash;
    private bool isActive;

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Activa y muestra la barra, reseteando el progreso.
    /// </summary>
    public void Show()
    {
        currentFill = 0f;
        timeSinceLastMash = 0f;
        isActive = true;

        if (barRoot != null)
            barRoot.SetActive(true);

        // Mostrar hint junto con la barra
        if (buttonHint != null)
            buttonHint.Show();

        UpdateFillVisual();
    }

    /// <summary>
    /// Oculta y desactiva la barra sin disparar OnFilled.
    /// </summary>
    public void Hide()
    {
        isActive = false;

        if (barRoot != null)
            barRoot.SetActive(false);

        // Ocultar hint junto con la barra
        if (buttonHint != null)
            buttonHint.Hide();
    }

    /// <summary>
    /// Registra un mash del jugador, sumando progreso a la barra.
    /// Debe llamarse cada vez que el jugador presiona el botón asignado.
    /// </summary>
    public void RegisterMash()
    {
        if (!isActive)
            return;

        timeSinceLastMash = 0f;
        currentFill = Mathf.Min(currentFill + fillAmountPerMash, 1f);

        UpdateFillVisual();

        if (currentFill >= 1f)
            HandleFilled();
    }

    // ─── Ciclo de vida ────────────────────────────────────────────

    private void Update()
    {
        if (!isActive)
            return;

        timeSinceLastMash += Time.unscaledDeltaTime;

        // Solo drenar si pasó el delay sin mash
        if (timeSinceLastMash >= drainDelay)
        {
            currentFill -= drainSpeed * Time.unscaledDeltaTime;
            currentFill = Mathf.Max(currentFill, 0f);
            UpdateFillVisual();
        }
    }

    // ─── Lógica interna ───────────────────────────────────────────

    private void HandleFilled()
    {
        isActive = false;

        if (barRoot != null)
            barRoot.SetActive(false);

        OnFilled?.Invoke();
    }

    private void UpdateFillVisual()
    {
        if (fillImage != null)
            fillImage.fillAmount = currentFill;
    }
}