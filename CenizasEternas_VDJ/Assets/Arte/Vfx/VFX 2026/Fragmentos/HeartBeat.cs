using UnityEngine;

public class HeartBeat : MonoBehaviour
{
    [Header("Heartbeat")]
    public float beatsPerMinute = 60f;
    public float intensity = 0.15f;

    private Vector3 originalScale;

    void Start()
    {
        originalScale = transform.localScale;
    }

    void Update()
    {
        float cycle = (Time.time * beatsPerMinute / 60f) % 1f;

        float pulse = Pulse(cycle);

        transform.localScale = originalScale * (1f + pulse * intensity);
    }

    float Pulse(float t)
    {
        float p = 0f;

        // Primer golpe (lub)
        p += Mathf.Exp(-Mathf.Pow((t - 0.18f) * 35f, 2));

        // Segundo golpe (dub)
        p += 0.65f * Mathf.Exp(-Mathf.Pow((t - 0.34f) * 45f, 2));

        return Mathf.Clamp01(p);
    }
}
