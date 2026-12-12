using UnityEngine;

[RequireComponent(typeof(PlayerController))]
public class PlayerGlideVFX : MonoBehaviour
{
    [Header("ParticleSystems de planeo")]
    [Tooltip("ParticleSystems que se reproducen simultáneamente mientras se planea. Todos arrancan al entrar a Gliding y se detienen al salir.")]
    [SerializeField] private ParticleSystem[] glideParticles;

    private PlayerController playerController;

    private void Awake()
    {
        playerController = GetComponent<PlayerController>();
    }

    private void OnEnable()
    {
        playerController.OnPlayerStateChanged += HandlePlayerStateChanged;
    }

    private void OnDisable()
    {
        if (playerController != null)
        {
            playerController.OnPlayerStateChanged -= HandlePlayerStateChanged;
        }
    }

    // ─── Handlers ────────────────────────────────────────────────

    /// <summary>
    /// Detecta transiciones de entrada y salida del estado Gliding.
    /// Solo actúa en los cambios relevantes para evitar trabajo innecesario
    /// cuando se transiciona entre otros estados.
    /// </summary>
    private void HandlePlayerStateChanged(PlayerController.PlayerState previousState, PlayerController.PlayerState newState)
    {
        bool wasGliding = previousState == PlayerController.PlayerState.Gliding;
        bool isGliding = newState == PlayerController.PlayerState.Gliding;

        // Entrada a Gliding: arrancar todos los particles
        if (!wasGliding && isGliding)
        {
            PlayAllParticles();
            return;
        }

        // Salida de Gliding: detener todos los particles con clean cut
        if (wasGliding && !isGliding)
        {
            StopAllParticles();
        }
    }

    // ─── Control de particles ────────────────────────────────────

    /// <summary>
    /// Reproduce todos los ParticleSystems del array simultáneamente.
    /// Se valida slot null por si quedó vacío en el Inspector.
    /// </summary>
    private void PlayAllParticles()
    {
        if (glideParticles == null)
            return;

        for (int i = 0; i < glideParticles.Length; i++)
        {
            ParticleSystem ps = glideParticles[i];
            if (ps == null)
                continue;

            ps.Play();
        }
    }

    /// <summary>
    /// Detiene todos los ParticleSystems con Stop(true) para matar
    /// inmediatamente las partículas en vuelo (clean cut sin colas).
    /// El segundo parámetro 'StopEmittingAndClear' garantiza que no quede
    /// ninguna partícula renderizándose tras la transición.
    /// </summary>
    private void StopAllParticles()
    {
        if (glideParticles == null)
            return;

        for (int i = 0; i < glideParticles.Length; i++)
        {
            ParticleSystem ps = glideParticles[i];
            if (ps == null)
                continue;

            // withChildren: false → solo este PS, sin propagar a hijos
            // (cada PS del array se controla individualmente).
            // stopBehavior: StopEmittingAndClear → corte inmediato, mata partículas vivas.
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}