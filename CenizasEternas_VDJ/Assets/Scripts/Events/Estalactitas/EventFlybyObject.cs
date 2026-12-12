using System;
using UnityEngine;

/// <summary>
/// Objeto cinemático que viaja de un punto A a un punto B en un tiempo determinado.
/// Al activarse hace LookAt al jugador para orientarse correctamente.
/// Al llegar a B se desactiva y dispara OnArrived.
///
/// SETUP:
/// - Asignar pointA, pointB y playerTransform en el Inspector.
/// - Este objeto se activa/desactiva externamente por LevelEvent1.
/// </summary>
public class EventFlybyObject : MonoBehaviour
{
    [Header("Puntos de ruta")]
    [Tooltip("Punto de inicio del recorrido.")]
    [SerializeField] private Transform pointA;

    [Tooltip("Punto de destino del recorrido.")]
    [SerializeField] private Transform pointB;

    [Header("Movimiento")]
    [Tooltip("Tiempo en segundos que tarda en ir de A a B.")]
    [SerializeField] private float travelDuration = 2f;

    [Tooltip("Curva de animación del recorrido. Permite acelerar/desacelerar.")]
    [SerializeField] private AnimationCurve travelCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Referencias")]
    [Tooltip("Transform del jugador para el LookAt inicial.")]
    [SerializeField] private Transform playerTransform;

    /// <summary>Se dispara cuando el objeto llega al punto B.</summary>
    public event Action OnArrived;

    private float elapsedTime;
    private bool isTraveling;

    // ─── Lifecycle ───────────────────────────────────────────────

    private void OnEnable()
    {
        // Snap a punto A
        if (pointA != null)
        {
            transform.position = pointA.position;
        }

        // Orientar hacia el jugador solo para la referencia visual de entrada
        if (playerTransform != null)
        {
            Vector3 directionToPlayer = playerTransform.position - transform.position;

            // Ignorar diferencia vertical para un LookAt más limpio
            directionToPlayer.y = 0f;

            if (directionToPlayer.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(directionToPlayer);
            }
        }

        elapsedTime = 0f;
        isTraveling = true;
    }

    private void OnDisable()
    {
        isTraveling = false;
    }

    private void Update()
    {
        if (!isTraveling)
            return;

        if (pointA == null || pointB == null)
            return;

        elapsedTime += Time.deltaTime;

        // Normalizar t y aplicar curva
        float t = Mathf.Clamp01(elapsedTime / travelDuration);
        float curvedT = travelCurve.Evaluate(t);

        transform.position = Vector3.LerpUnclamped(pointA.position, pointB.position, curvedT);

        if (t >= 1f)
        {
            isTraveling = false;
            gameObject.SetActive(false);
            OnArrived?.Invoke();
        }
    }

    // ─── Debug ───────────────────────────────────────────────────

    private void OnDrawGizmos()
    {
        if (pointA == null || pointB == null)
            return;

        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.8f);
        Gizmos.DrawLine(pointA.position, pointB.position);

        Gizmos.DrawWireSphere(pointA.position, 0.3f);

        Gizmos.color = new Color(1f, 0.4f, 0.1f, 0.8f);
        Gizmos.DrawWireSphere(pointB.position, 0.3f);
    }
}