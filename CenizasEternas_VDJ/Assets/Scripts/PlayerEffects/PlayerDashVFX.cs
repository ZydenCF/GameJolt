using UnityEngine;

/// <summary>
/// Componente dedicado a reproducir los ParticleSystems del dash en one-shot.
/// Vive separado de PlayerDash, PlayerAnimator y PlayerAudio siguiendo el mismo
/// patrón que PlayerCombatVFX y PlayerGlideVFX: cada efecto cosmético tiene su propio componente.
///
/// FUNCIONAMIENTO:
/// - Se suscribe a PlayerDash.OnDashStarted.
/// - Al dispararse, reproduce los 5 ParticleSystems simultáneamente.
/// - Como son one-shot (no loop), terminan por sí mismos cuando expiran sus partículas;
///   este componente no necesita lógica de Stop.
///
/// SETUP EN INSPECTOR:
/// 1. Añadir al GameObject root del jugador (junto a PlayerDash).
/// 2. Asignar los 5 ParticleSystems en el array dashParticles.
/// 3. En cada ParticleSystem:
///    - Main → Play On Awake = false.
///    - Main → Looping = false (one-shot).
///    - Main → Duration y Start Lifetime configurados al gusto.
/// </summary>
[RequireComponent(typeof(PlayerDash))]
public class PlayerDashVFX : MonoBehaviour
{
    [Header("ParticleSystems del dash")]
    [Tooltip("ParticleSystems en one-shot que se reproducen simultáneamente al iniciar un dash.")]
    [SerializeField] private ParticleSystem[] dashParticles;

    private PlayerDash playerDash;

    private void Awake()
    {
        playerDash = GetComponent<PlayerDash>();
    }

    private void OnEnable()
    {
        playerDash.OnDashStarted += HandleDashStarted;
    }

    private void OnDisable()
    {
        if (playerDash != null)
        {
            playerDash.OnDashStarted -= HandleDashStarted;
        }
    }

    // ─── Handlers ────────────────────────────────────────────────

    /// <summary>
    /// Reproduce todos los ParticleSystems del array simultáneamente al iniciar el dash.
    /// Se valida slot null por si quedó vacío en el Inspector.
    /// </summary>
    private void HandleDashStarted()
    {
        if (dashParticles == null)
            return;

        for (int i = 0; i < dashParticles.Length; i++)
        {
            ParticleSystem ps = dashParticles[i];
            if (ps == null)
                continue;

            ps.Play();
        }
    }
}