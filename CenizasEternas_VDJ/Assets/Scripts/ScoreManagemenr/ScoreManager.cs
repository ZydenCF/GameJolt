using System;
using UnityEngine;

/// <summary>
/// Gestiona el puntaje del nivel actual.
/// Singleton por nivel (no persiste entre escenas).
/// Guarda el puntaje en PlayerPrefs para persistencia básica.
/// </summary>
public class ScoreManager : MonoBehaviour
{
    public static ScoreManager Instance { get; private set; }

    // ─── Clave de PlayerPrefs ────────────────────────────────────

    private const string SCORE_PREFS_KEY = "PlayerScore";

    // ─── Eventos ─────────────────────────────────────────────────

    /// <summary>Se dispara cuando cambia el puntaje. Parámetros: (puntajeActual).</summary>
    public event Action<int> OnScoreChanged;

    // ─── Estado ──────────────────────────────────────────────────

    private int currentScore;

    public int CurrentScore => currentScore;

    // ─── Lifecycle ───────────────────────────────────────────────

    private void Awake()
    {
        // Singleton por nivel (no persiste entre escenas)
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // Cargar puntaje guardado
        currentScore = PlayerPrefs.GetInt(SCORE_PREFS_KEY, 0);
    }

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Agrega puntos al puntaje actual y guarda en PlayerPrefs.
    /// </summary>
    public void AddScore(int amount)
    {
        if (amount <= 0)
            return;

        currentScore += amount;
        PlayerPrefs.SetInt(SCORE_PREFS_KEY, currentScore);

        OnScoreChanged?.Invoke(currentScore);
    }

    /// <summary>
    /// Método estático de acceso rápido para agregar puntos desde cualquier script.
    /// Valida que la instancia exista antes de operar.
    /// </summary>
    public static void AddPoints(int amount)
    {
        if (Instance == null)
        {
            Debug.LogWarning("[ScoreManager] No hay instancia activa. No se pudieron agregar puntos.");
            return;
        }

        Instance.AddScore(amount);
    }

    /// <summary>
    /// Resetea el puntaje a 0 y limpia PlayerPrefs.
    /// </summary>
    public void ResetScore()
    {
        currentScore = 0;
        PlayerPrefs.SetInt(SCORE_PREFS_KEY, currentScore);
        PlayerPrefs.Save();

        OnScoreChanged?.Invoke(currentScore);
    }
}