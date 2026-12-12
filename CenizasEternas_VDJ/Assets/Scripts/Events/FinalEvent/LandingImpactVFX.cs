using System.Collections;
using UnityEngine;

/// <summary>
/// Componente que vive en el personaje (ej: Zarik) y expone un método público
/// para disparar el VFX de impacto de aterrizaje (nube de humo). Pensado para
/// ser llamado desde un Animation Event colocado en el frame exacto donde el
/// personaje toca el suelo dentro de su animación de aterrizaje.
///
/// Por qué un Animation Event y no un timer/corutina disparado desde
/// LevelEvent2: un Animation Event está anclado al frame exacto del clip, así
/// que el VFX sale sincronizado sin importar la duración exacta de la
/// animación, ni si se retoca su timing más adelante -- no hay que
/// recalcular ningún delay a mano.
///
/// SETUP:
/// 1. Agregar este componente al MISMO GameObject que tiene el Animator que
///    reproduce la animación de aterrizaje (ej: el GameObject de Zarik).
/// 2. Crear un hijo con el VFX de humo (2 ParticleSystem), posicionado a la
///    altura de los pies/piso, y dejarlo DESACTIVADO por defecto.
/// 3. Arrastrar ese hijo al campo Impact Effect.
/// 4. Abrir el clip de animación de aterrizaje en la ventana Animation (no el
///    Animator) -- Window > Animation > Animation.
/// 5. Mover el playhead al frame exacto donde el pie/cuerpo toca el suelo.
/// 6. Botón "Add Event" (o click derecho en la barra de eventos) para agregar
///    un Animation Event en ese frame.
/// 7. Seleccionar ese evento → en el Inspector, Function = PlayImpact.
/// </summary>
public class LandingImpactVFX : MonoBehaviour
{
    [Header("VFX de impacto")]
    [Tooltip("GameObject con varios ParticleSystem hijos (nube de humo del impacto), ya colocado como hijo de este personaje. Empieza desactivado; se activa y reproduce vía PlayImpact(), llamado por Animation Event.")]
    [SerializeField] private GameObject impactEffect;

    [Tooltip("Segundos que el efecto queda activo después de reproducirse, antes de desactivarse solo.")]
    [SerializeField] private float effectDuration = 2f;

    private Coroutine deactivateRoutine;

    /// <summary>
    /// Llamado por un Animation Event en el frame exacto de impacto contra el
    /// suelo. Activa impactEffect y reproduce todos sus ParticleSystem hijos.
    /// </summary>
    public void PlayImpact()
    {
        if (impactEffect == null)
            return;

        impactEffect.SetActive(true);

        ParticleSystem[] particleSystems = impactEffect.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            particleSystems[i].Play();
        }

        if (deactivateRoutine != null)
            StopCoroutine(deactivateRoutine);

        deactivateRoutine = StartCoroutine(DeactivateAfterDelay());
    }

    private IEnumerator DeactivateAfterDelay()
    {
        yield return new WaitForSeconds(effectDuration);

        if (impactEffect != null)
            impactEffect.SetActive(false);

        deactivateRoutine = null;
    }
}
