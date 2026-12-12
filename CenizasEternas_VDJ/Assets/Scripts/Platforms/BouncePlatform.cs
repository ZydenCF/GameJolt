using UnityEngine;

/// <summary>
/// Implementación de ejemplo de IBouncePlatform.
/// Coloca este componente en cualquier plataforma para que haga rebotar al jugador al aterrizar.
/// La plataforma debe estar en el layer "Ground" para ser detectada por el ground check.
/// </summary>
public class BouncePlatform : MonoBehaviour, IBouncePlatform
{
    [Header("Configuración")]
    [Tooltip("Fuerza de rebote aplicada al jugador.")]
    [SerializeField] private float bounceForce = 20f;

    [Tooltip("Si está activo, reproduce un efecto visual al rebotar.")]
    [SerializeField] private bool playEffect = true;

    [Header("Efectos (Opcional)")]
    [Tooltip("Prefab de partículas a instanciar al rebotar.")]
    [SerializeField] private GameObject bounceEffectPrefab;

    [Tooltip("Escala de animación de la plataforma al rebotar (squash & stretch).")]
    [SerializeField] private bool animateOnBounce = true;

    [SerializeField] private float squashAmount = 0.8f;
    [SerializeField] private float stretchAmount = 1.2f;
    [SerializeField] private float animationDuration = 0.2f;

    [Header("Audio (Opcional)")]
    [Tooltip("Emisor de sonido para efectos. Asignar si se desea audio.")]
    [SerializeField] private SFXEmitter sfxEmitter;

    [Tooltip("Sonido al rebotar el jugador.")]
    [SerializeField] private AudioEventSO bounceSound;

    private Vector3 originalScale;
    private bool isAnimating;
    private float animationTimer;

    // ─── Implementación de IBouncePlatform ───────────────────────

    public float GetBounceForce()
    {
        if (sfxEmitter != null && bounceSound != null)
        {
            sfxEmitter.Play(bounceSound);
        }

        TriggerBounceEffects();
        return bounceForce;
    }

    private void Awake()
    {
        originalScale = transform.localScale;
    }

    private void Update()
    {
        UpdateBounceAnimation();
    }

    // ─── Efectos ─────────────────────────────────────────────────

    private void TriggerBounceEffects()
    {
        if (!playEffect)
            return;

        // Instanciar partículas si hay prefab asignado
        if (bounceEffectPrefab != null)
        {
            // [Cambio 03/07] Quaternion.identity forzaba la rotación a cero,
            // ignorando cómo esté armado el prefab en el editor. Se cambia a
            // la rotación propia del prefab para que cualquier VFX que se
            // asigne (no solo Mushroom Landing Dust) se vea como se armó.
            // GameObject effect = Instantiate(bounceEffectPrefab, transform.position + Vector3.up * 0.5f, Quaternion.identity);
            GameObject effect = Instantiate(bounceEffectPrefab, transform.position + Vector3.up * 0.5f, bounceEffectPrefab.transform.rotation);

            // [Cambio 03/07] Antes se usaba un tiempo fijo de 2s sin importar el
            // efecto asignado (podía cortarlo a la mitad o dejarlo de más).
            // Destroy(effect, 2f);
            // [Cambio 03/07] El cálculo de duración se movió a VfxUtility
            // (compartido con CrumblingPlatformTest); antes vivía en este script
            // como GetParticleSystemDuration() local (queda comentada abajo).
            float destroyDelay = VfxUtility.GetParticleSystemDuration(effect);
            Destroy(effect, destroyDelay);
        }

        // Iniciar animación de squash & stretch
        if (animateOnBounce)
        {
            isAnimating = true;
            animationTimer = 0f;
        }
    }

    /// <summary>
    /// Calcula cuánto tarda en terminar un ParticleSystem instanciado, para
    /// poder destruir el GameObject justo cuando termina de reproducirse (en
    /// vez de un tiempo fijo que puede cortar el efecto o dejarlo de más).
    /// Es una aproximación (duration + startLifetime máximo) que funciona bien
    /// para efectos "de un solo disparo" como polvo de aterrizaje; no contempa
    /// curvas de vida complejas ni sub-emitters con timings propios.
    /// </summary>
    // [Cambio 03/07] Movido a VfxUtility.GetParticleSystemDuration() para
    // compartirlo con CrumblingPlatformTest. Se deja comentado por trazabilidad.
    /*
    private float GetParticleSystemDuration(GameObject effectInstance)
    {
        ParticleSystem ps = effectInstance.GetComponent<ParticleSystem>();
        if (ps == null)
            ps = effectInstance.GetComponentInChildren<ParticleSystem>();

        // Fallback si el prefab no tiene ParticleSystem (ej: es otro tipo de
        // efecto, como un objeto animado a mano): mantenemos el valor anterior.
        if (ps == null)
            return 2f;

        ParticleSystem.MainModule main = ps.main;
        return main.duration + main.startLifetime.constantMax;
    }
    */

    private void UpdateBounceAnimation()
    {
        if (!isAnimating)
            return;

        animationTimer += Time.deltaTime;
        float t = animationTimer / animationDuration;

        if (t >= 1f)
        {
            // Terminar animación
            transform.localScale = originalScale;
            isAnimating = false;
            return;
        }

        // Squash al inicio, luego stretch, luego volver a normal
        float scaleY;
        float scaleXZ;

        if (t < 0.3f)
        {
            // Squash (comprimir en Y, expandir en XZ)
            float squashT = t / 0.3f;
            scaleY = Mathf.Lerp(1f, squashAmount, squashT);
            scaleXZ = Mathf.Lerp(1f, stretchAmount, squashT);
        }
        else if (t < 0.6f)
        {
            // Stretch (expandir en Y, comprimir en XZ)
            float stretchT = (t - 0.3f) / 0.3f;
            scaleY = Mathf.Lerp(squashAmount, stretchAmount, stretchT);
            scaleXZ = Mathf.Lerp(stretchAmount, squashAmount, stretchT);
        }
        else
        {
            // Volver a normal
            float normalT = (t - 0.6f) / 0.4f;
            scaleY = Mathf.Lerp(stretchAmount, 1f, normalT);
            scaleXZ = Mathf.Lerp(squashAmount, 1f, normalT);
        }

        transform.localScale = new Vector3(
            originalScale.x * scaleXZ,
            originalScale.y * scaleY,
            originalScale.z * scaleXZ
        );
    }

    // ─── Debug ───────────────────────────────────────────────────

    private void OnDrawGizmos()
    {
        // Visualizar la plataforma de rebote con un color distintivo
        Gizmos.color = new Color(0f, 1f, 0.5f, 0.5f);

        MeshFilter meshFilter = GetComponent<MeshFilter>();
        if (meshFilter != null && meshFilter.sharedMesh != null)
        {
            Gizmos.DrawMesh(meshFilter.sharedMesh, transform.position, transform.rotation, transform.localScale);
        }
        else
        {
            Gizmos.DrawCube(transform.position, transform.localScale);
        }

        // Flecha indicando fuerza de rebote
        Gizmos.color = Color.green;
        Vector3 arrowStart = transform.position + Vector3.up * transform.localScale.y * 0.5f;
        Vector3 arrowEnd = arrowStart + Vector3.up * (bounceForce * 0.1f);
        Gizmos.DrawLine(arrowStart, arrowEnd);
        Gizmos.DrawWireSphere(arrowEnd, 0.2f);
    }
}