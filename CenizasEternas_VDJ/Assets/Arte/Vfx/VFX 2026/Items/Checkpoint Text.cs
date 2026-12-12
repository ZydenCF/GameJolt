using UnityEngine;
using System.Collections;

public class CheckpointText : MonoBehaviour
{
    [Header("Objetivo a mirar")]
    public Transform target;

    [Header("Movimiento")]
    public float firstHeight = 2f;
    public float secondHeight = 4f;
    public float firstSpeed = 5f;

    [Header("Espera")]
    public float minWait = 3f;
    public float maxWait = 4f;

    [Header("Fade")]
    [Tooltip("Tiempo total de la segunda subida + desapariciÃ³n")]
    public float fadeDuration = 2f;

    private Renderer rend;
    private Material mat;
    private bool hasPlayed;

    // [Cambio] Ya no arranca sola en Start(); ahora se dispara explicitamente
    // con PlayAnimation(), llamado por Checkpoint al activarse. Esto evita
    // depender de que SetActive(true) dispare Start() (que resulto poco
    // confiable de diagnosticar). Se deja comentada por trazabilidad.
    /*
    private void Start()
    {
        rend = GetComponent<Renderer>();

        if (rend == null)
        {
            Debug.LogError("No se encontro un Renderer en el objeto.");
            enabled = false;
            return;
        }

        // Instancia unica del material
        mat = rend.material;

        StartCoroutine(AnimationRoutine());
    }
    */

    /// <summary>
    /// Dispara la animacion (subida + espera + fade + destruccion). Publico
    /// para que Checkpoint (u otro dueno) la llame directamente, en vez de
    /// depender de que el GameObject se active y Start() corra por su cuenta.
    /// Ignora llamados repetidos (solo se reproduce una vez).
    /// </summary>
    public void PlayAnimation()
    {
        Debug.Log($"[CheckpointText] PlayAnimation() llamado en {gameObject.name}. hasPlayed={hasPlayed}");

        if (hasPlayed)
            return;

        hasPlayed = true;

        rend = GetComponent<Renderer>();

        if (rend == null)
        {
            Debug.LogError($"[CheckpointText] No se encontro un Renderer en {gameObject.name}.");
            return;
        }

        // Instancia unica del material
        mat = rend.material;

        StartCoroutine(AnimationRoutine());
    }

    private void Update()
    {
        if (target != null)
        {
            transform.LookAt(target);
        }
    }

    IEnumerator AnimationRoutine()
    {
        Vector3 startPos = transform.position;

        // ==========================
        // Primera subida rÃ¡pida
        // ==========================
        Vector3 middlePos = startPos + Vector3.up * firstHeight;

        while (Vector3.Distance(transform.position, middlePos) > 0.01f)
        {
            transform.position = Vector3.MoveTowards(
                transform.position,
                middlePos,
                firstSpeed * Time.deltaTime);

            yield return null;
        }

        transform.position = middlePos;

        // ==========================
        // Espera
        // ==========================
        yield return new WaitForSeconds(Random.Range(minWait, maxWait));

        // ==========================
        // PreparaciÃ³n segunda fase
        // ==========================
        Vector3 finalPos = startPos + Vector3.up * secondHeight;

        Color baseColor = Color.white;
        if (mat.HasProperty("_BaseColor"))
            baseColor = mat.GetColor("_BaseColor");

        Color emissionColor = Color.black;
        if (mat.HasProperty("_EmissionColor"))
            emissionColor = mat.GetColor("_EmissionColor");

        float halfDuration = fadeDuration * 0.5f;

        // ==========================
        // FASE 1
        // Sigue subiendo mientras
        // la emisiÃ³n se apaga
        // ==========================
        float elapsed = 0f;

        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(elapsed / halfDuration);

            // Primer 50% de la subida
            transform.position = Vector3.Lerp(
                middlePos,
                Vector3.Lerp(middlePos, finalPos, 0.5f),
                t);

            if (mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor(
                    "_EmissionColor",
                    Color.Lerp(emissionColor, Color.black, t)
                );
            }

            yield return null;
        }

        // ==========================
        // FASE 2
        // Completa la subida mientras
        // desaparece el Base Color
        // ==========================
        elapsed = 0f;

        Vector3 phase2StartPos = transform.position;

        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(elapsed / halfDuration);

            // Completa la subida
            transform.position = Vector3.Lerp(
                phase2StartPos,
                finalPos,
                t);

            if (mat.HasProperty("_BaseColor"))
            {
                Color c = baseColor;
                c.a = Mathf.Lerp(1f, 0f, t);
                mat.SetColor("_BaseColor", c);
            }

            yield return null;
        }

        Destroy(gameObject);
    }
}