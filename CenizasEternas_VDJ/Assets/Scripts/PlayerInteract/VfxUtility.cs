using UnityEngine;

/// <summary>
/// Utilidades estáticas para instanciar efectos de partículas "de un solo
/// disparo" (spawn → reproducir → autodestruirse), calculando la duración
/// real del ParticleSystem en vez de depender de un tiempo fijo hardcodeado.
///
/// Extraído de BouncePlatform para poder reutilizarlo también en
/// CrumblingPlatformTest y cualquier otro script que dispare VFX puntuales.
/// </summary>
public static class VfxUtility
{
    /// <summary>
    /// Instancia effectPrefab en la posición/rotación indicadas y lo destruye
    /// automáticamente cuando termina de reproducirse. Si el prefab no tiene
    /// ParticleSystem, usa un fallback de 2 segundos.
    /// </summary>
    public static GameObject SpawnAutoDestroyingEffect(GameObject effectPrefab, Vector3 position, Quaternion rotation)
    {
        if (effectPrefab == null)
            return null;

        GameObject instance = Object.Instantiate(effectPrefab, position, rotation);
        float destroyDelay = GetParticleSystemDuration(instance);
        Object.Destroy(instance, destroyDelay);
        return instance;
    }

    /// <summary>
    /// Instancia effectPrefab en la posición/rotación indicadas, reproduce
    /// TODOS los ParticleSystem que encuentre en su jerarquía (útil para
    /// prefabs armados con varios sub-efectos, ej: "VFX Explo" con capas de
    /// fuego + humo + chispas), y lo destruye automáticamente cuando termina
    /// de reproducirse el más largo de todos. A diferencia de
    /// SpawnAutoDestroyingEffect (que asume Play On Awake y solo mira un
    /// ParticleSystem para la duración), este método llama Play() explícito
    /// en cada uno y no depende de esa configuración.
    /// </summary>
    public static GameObject SpawnAutoDestroyingMultiEffect(GameObject effectPrefab, Vector3 position, Quaternion rotation)
    {
        if (effectPrefab == null)
            return null;

        GameObject instance = Object.Instantiate(effectPrefab, position, rotation);

        ParticleSystem[] particleSystems = instance.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
        float maxDuration = 2f; // fallback si el prefab no tiene ningún ParticleSystem

        for (int i = 0; i < particleSystems.Length; i++)
        {
            particleSystems[i].Play();

            ParticleSystem.MainModule main = particleSystems[i].main;
            float duration = main.duration + main.startLifetime.constantMax;
            if (duration > maxDuration)
                maxDuration = duration;
        }

        Object.Destroy(instance, maxDuration);
        return instance;
    }

    /// <summary>
    /// Calcula cuánto tarda en terminar un ParticleSystem instanciado (o el
    /// primero que encuentre en sus hijos). Es una aproximación
    /// (duration + startLifetime máximo) que funciona bien para efectos de un
    /// solo disparo como polvo o rocas cayendo; no contempla curvas de vida
    /// complejas ni sub-emitters con timings propios.
    /// </summary>
    public static float GetParticleSystemDuration(GameObject effectInstance)
    {
        if (effectInstance == null)
            return 2f;

        ParticleSystem ps = effectInstance.GetComponent<ParticleSystem>();
        if (ps == null)
            ps = effectInstance.GetComponentInChildren<ParticleSystem>();

        // Fallback si el prefab no tiene ParticleSystem (ej: es otro tipo de
        // efecto, como un objeto animado a mano).
        if (ps == null)
            return 2f;

        ParticleSystem.MainModule main = ps.main;
        return main.duration + main.startLifetime.constantMax;
    }
}