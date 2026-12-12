using System;
using UnityEngine;

/// <summary>
/// Singleton persistente (DontDestroyOnLoad) que guarda si la telekinesis del
/// jugador está desbloqueada en esta partida.
///
/// La telekinesis arranca BLOQUEADA: el click derecho (ToggleTelekinesis) no hace
/// nada hasta que el jugador cruza un <see cref="TelekinesisUnlockTrigger"/> en el
/// mundo, que llama a <see cref="Unlock"/>. Una vez desbloqueada, persiste entre
/// escenas (no se re-bloquea al recargar/cambiar de nivel) porque este manager
/// sobrevive a los cambios de escena.
///
/// El hold forzado del Apallimay (ForceAiming) no pasa por este gate: es un ataque
/// del enemigo, no la telekinesis manual del jugador.
///
/// SETUP:
/// 1. No requiere colocarse manualmente: si no existe instancia, <see cref="EnsureInstance"/>
///    crea un fallback con el valor por defecto (bloqueada).
/// 2. Para que arranque desbloqueada en una escena de prueba, coloca el componente
///    en la escena boot y marca "Unlocked By Default".
/// </summary>
public class TelekinesisUnlockManager : MonoBehaviour
{
    public static TelekinesisUnlockManager Instance { get; private set; }

    [Header("Configuración")]
    [Tooltip("Si está marcado, la telekinesis arranca desbloqueada (útil para escenas de prueba). Por defecto está bloqueada.")]
    [SerializeField] private bool unlockedByDefault = false;

    private bool isUnlocked;

    /// <summary>Indica si la telekinesis está desbloqueada y el click derecho puede usarse.</summary>
    public bool IsUnlocked => isUnlocked;

    /// <summary>Se dispara cuando la telekinesis se desbloquea. Útil para HUD/feedback.</summary>
    public event Action OnUnlocked;

    // ─── Lifecycle ──────────────────────────────────────────────

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Ya existe un manager persistente que viene de una escena anterior.
            // Si esta escena pide arrancar desbloqueada, propagarlo al superviviente
            // antes de autodestruirse. Nunca re-bloquea: el desbloqueo es monótono.
            if (unlockedByDefault)
                Instance.Unlock();

            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        isUnlocked = unlockedByDefault;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Desbloquea la telekinesis de forma permanente para esta partida.
    /// Llamado por <see cref="TelekinesisUnlockTrigger"/> al cruzar la zona. Idempotente.
    /// </summary>
    public void Unlock()
    {
        if (isUnlocked)
            return;

        isUnlocked = true;
        Debug.Log("[TelekinesisUnlockManager] Telekinesis desbloqueada.");
        OnUnlocked?.Invoke();
    }

    /// <summary>
    /// Garantiza que exista una instancia del manager. Si no, crea una con el
    /// valor por defecto (bloqueada). Permite que PlayerController y los triggers
    /// funcionen aunque la escena se abra directamente sin pasar por el boot.
    /// </summary>
    public static TelekinesisUnlockManager EnsureInstance()
    {
        if (Instance != null)
            return Instance;

        GameObject go = new GameObject("TelekinesisUnlockManager (auto)");
        return go.AddComponent<TelekinesisUnlockManager>();
    }
}
