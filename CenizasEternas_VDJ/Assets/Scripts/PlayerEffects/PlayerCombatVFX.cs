using System;
using UnityEngine;
using UnityEngine.VFX;

/// <summary>
/// Componente dedicado a reproducir los VisualEffects del combate melee.
/// Vive separado de PlayerCombat (que maneja lógica/daño) y PlayerAnimator
/// (que maneja parámetros del Animator) siguiendo el mismo patrón que PlayerAudio:
/// cada efecto cosmético tiene su propio componente.
///
/// FUNCIONAMIENTO:
/// - Dos arrays paralelos (Right / Left), uno por mano.
/// - Cada elemento del array es un "slot" que contiene 3 VisualEffects que se
///   reproducen SIMULTÁNEAMENTE en su golpe correspondiente.
/// - Cada golpe del combo dispara SOLO una mano, alternando:
///     * Steps impares (1, 3, 5...) → Right.
///     * Steps pares   (2, 4, 6...) → Left.
/// - El índice dentro de cada array es 0-based (golpe 1 = slot 0 del array R,
///   golpe 2 = slot 0 del array L, golpe 3 = slot 1 del array R, etc.).
///
/// SETUP EN INSPECTOR:
/// 1. Añadir al GameObject root del jugador (junto a PlayerCombat).
/// 2. Para el combo actual de 2 golpes (1→R, 2→L):
///    - rightHandSlots size = 1 → slot 0 con 3 VFX del golpe 1.
///    - leftHandSlots  size = 1 → slot 0 con 3 VFX del golpe 2.
/// 3. Si el combo se extiende (ej: golpe 3 → R), agregar un slot más a rightHandSlots
///    con sus 3 VFX.
/// 4. Los VFX deben estar parentados a los huesos de las manos del modelo
///    para que sigan la posición durante el swing.
/// </summary>
[RequireComponent(typeof(PlayerCombat))]
public class PlayerCombatVFX : MonoBehaviour
{
    /// <summary>
    /// Conjunto de VisualEffects que se reproducen simultáneamente en un golpe.
    /// Se modela como clase serializable para que cada golpe pueda tener su propio
    /// grupo de VFX configurables independientemente desde el Inspector.
    /// </summary>
    [Serializable]
    private class HitVFXSlot
    {
        [Tooltip("VisualEffects que se reproducen simultáneamente en este golpe.")]
        public VisualEffect[] effects;
    }

    [Header("VFX por paso del combo")]
    [Tooltip("Slots de la mano derecha, usados en los golpes IMPARES del combo (1, 3, 5...). Cada slot reproduce todos sus VFX simultáneamente.")]
    [SerializeField] private HitVFXSlot[] rightHandSlots;

    [Tooltip("Slots de la mano izquierda, usados en los golpes PARES del combo (2, 4, 6...). Cada slot reproduce todos sus VFX simultáneamente.")]
    [SerializeField] private HitVFXSlot[] leftHandSlots;

    private PlayerCombat combat;

    private void Awake()
    {
        combat = GetComponent<PlayerCombat>();
    }

    private void OnEnable()
    {
        combat.OnAttackStarted += HandleAttackStarted;
        combat.OnAirAttackStarted += HandleAirAttackStarted;
    }

    private void OnDisable()
    {
        if (combat != null)
        {
            combat.OnAttackStarted -= HandleAttackStarted;
            combat.OnAirAttackStarted -= HandleAirAttackStarted;
        }
    }

    // ─── Handlers ────────────────────────────────────────────────

    /// <summary>
    /// Reproduce los VFX del lado correspondiente al paso actual del combo.
    /// Steps impares disparan el slot Right del índice correspondiente;
    /// steps pares disparan el slot Left del índice correspondiente.
    /// Cada slot reproduce todos sus VFX simultáneamente.
    /// </summary>
    private void HandleAttackStarted()
    {
        int comboStep = combat.CurrentComboStep;
        bool isOddStep = (comboStep % 2) != 0;

        if (isOddStep)
        {
            // Golpe 1 → slot 0, golpe 3 → slot 1, golpe 5 → slot 2...
            int rightIndex = (comboStep - 1) / 2;
            PlaySlot(rightHandSlots, rightIndex);
        }
        else
        {
            // Golpe 2 → slot 0, golpe 4 → slot 1, golpe 6 → slot 2...
            int leftIndex = (comboStep / 2) - 1;
            PlaySlot(leftHandSlots, leftIndex);
        }
    }

    /// <summary>
    /// Reproduce el VFX del ataque aéreo. Como el ataque aéreo reutiliza el clip
    /// del primer golpe (Attack1 → mano derecha, slot 0), dispara ese mismo slot
    /// para que el efecto de impacto sea consistente con el golpe en suelo.
    /// </summary>
    private void HandleAirAttackStarted()
    {
        PlaySlot(rightHandSlots, 0);
    }

    // ─── Utilidades ──────────────────────────────────────────────

    /// <summary>
    /// Reproduce todos los VisualEffects del slot en el índice indicado,
    /// con guards contra índice fuera de rango, slot null y entries null
    /// dentro del array de efectos.
    /// </summary>
    private void PlaySlot(HitVFXSlot[] slots, int index)
    {
        if (slots == null || index < 0 || index >= slots.Length)
            return;

        HitVFXSlot slot = slots[index];
        if (slot == null || slot.effects == null)
            return;

        // Reproducir todos los VFX del slot simultáneamente
        for (int i = 0; i < slot.effects.Length; i++)
        {
            VisualEffect vfx = slot.effects[i];
            if (vfx == null)
                continue;

            vfx.Play();
        }
    }
}