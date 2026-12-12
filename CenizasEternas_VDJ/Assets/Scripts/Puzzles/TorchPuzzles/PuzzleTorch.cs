using UnityEngine;

/// <summary>
/// Antorcha individual del puzzle de telekinesis.
/// Gestiona su estado (encendida/apagada) y notifica al TorchFirePuzzle
/// cuando el proyectil la impacta a través de su trigger collider.
///
/// SETUP:
/// - Colocar en el GameObject de la antorcha.
/// - Asignar el GameObject de VFX de fuego en fireVFX (se activa/desactiva).
/// - El trigger collider debe estar en este mismo GameObject o en un child.
/// - Asignar la referencia al TorchFirePuzzle padre.
/// </summary>
public class PuzzleTorch : MonoBehaviour
{
    [Header("Referencias")]
    [Tooltip("VFX de fuego que se activa al encender la antorcha.")]
    [SerializeField] private GameObject fireVFX;

    [Tooltip("Luz que se activa junto al VFX (opcional).")]
    [SerializeField] private Light torchLight;

    [Tooltip("Puzzle padre que gestiona el estado global.")]
    [SerializeField] private TorchFirePuzzle parentPuzzle;

    [Header("Feedback de Encendido (Opcional)")]
    [Tooltip("Sonido al encenderse la antorcha por un impacto exitoso.")]
    [SerializeField] private AudioEventSO igniteSound;

    [Header("Feedback de Apagado (Opcional)")]
    [Tooltip("Sonido al apagarse la antorcha por un intento fallido.")]
    [SerializeField] private AudioEventSO extinguishSound;

    [Tooltip("Prefab de VFX de humo que se instancia al apagarse (se autodestruye solo).")]
    [SerializeField] private GameObject smokeVFXPrefab;

    [Tooltip("Offset del humo relativo a la antorcha.")]
    [SerializeField] private Vector3 smokeVFXOffset = new Vector3(0f, 1.2f, 0f);

    // ─── Estado ───────────────────────────────────────────────────

    private bool isLit;

    public bool IsLit => isLit;

    // ─── Inicialización ───────────────────────────────────────────

    private void Awake()
    {
        // Asegurar estado apagado al inicio
        ApplyVisualState(false);
    }

    // ─── API pública ──────────────────────────────────────────────

    /// <summary>
    /// Enciende la antorcha. Llamado por TorchFirePuzzle al recibir impacto.
    /// </summary>
    public void Light()
    {
        if (isLit)
            return;

        isLit = true;
        ApplyVisualState(true);

        igniteSound?.PlayAtPoint(transform.position);
    }

    /// <summary>
    /// Apaga la antorcha. Llamado por TorchFirePuzzle al resetear el puzzle.
    /// </summary>
    public void Extinguish()
    {
        if (!isLit)
            return;

        isLit = false;
        ApplyVisualState(false);

        // Feedback opcional de apagado. El early-return de arriba garantiza que
        // solo suene/humee cuando estaba realmente encendida (no en el reset
        // inicial del puzzle, donde las antorchas ya están apagadas).
        extinguishSound?.PlayAtPoint(transform.position);

        if (smokeVFXPrefab != null)
        {
            VfxUtility.SpawnAutoDestroyingEffect(
                smokeVFXPrefab,
                transform.position + smokeVFXOffset,
                smokeVFXPrefab.transform.rotation);
        }
    }

    // ─── Detección de colisión ────────────────────────────────────

    /// <summary>
    /// El trigger collider de la antorcha detecta al proyectil por su tag "TorchProjectile".
    /// Notifica al puzzle padre para que gestione el estado global.
    /// Usar tag evita layers adicionales para la antorcha en sí.
    /// </summary>
    private void OnTriggerEnter(Collider other)
    {
        // Solo reaccionar al proyectil de telekinesis por tag
        if (!other.CompareTag("TorchProjectile"))
            return;

        // Ignorar si ya está encendida (el proyectil ya pasó por aquí)
        if (isLit)
            return;

        // Solo cuenta si el proyectil está EN VUELO. Evita encender antorchas:
        // - caminando con el fuego en el hold point (Held),
        // - con un proyectil dropeado rodando por el piso (Idle),
        // - con un callback de trigger encolado por Unity cuando el proyectil
        //   ya murió contra geometría en este mismo paso de física (Dead).
        TorchProjectile projectile = other.GetComponentInParent<TorchProjectile>();
        if (projectile == null || !projectile.IsFlying)
            return;

        if (parentPuzzle == null)
        {
            Debug.LogWarning($"[PuzzleTorch] '{name}' no tiene parentPuzzle asignado.", this);
            return;
        }

        parentPuzzle.OnTorchHit(this);
    }

    // ─── Visuals ──────────────────────────────────────────────────

    private void ApplyVisualState(bool lit)
    {
        if (fireVFX != null)
            fireVFX.SetActive(lit);

        if (torchLight != null)
            torchLight.enabled = lit;
    }

    // ─── Debug ────────────────────────────────────────────────────

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = isLit ? Color.yellow : Color.gray;
        Gizmos.DrawWireSphere(transform.position, 0.5f);
    }
}