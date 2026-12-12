using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Cartel de tutorial reutilizable.
/// Se mueve por waypoints usando SmoothDamp (inercia natural),
/// mirando siempre hacia el siguiente waypoint durante el recorrido.
/// Al llegar al último punto rota suavemente hacia el finalLookAtTarget
/// (típicamente la pose de cámara del tutorial, o el jugador como fallback).
///
/// SETUP:
/// 1. Colocar en la escena con un modelo 3D + World Canvas + Image.
/// 2. Asignar la referencia al Image del World Canvas.
/// 3. Desactivar el GameObject por defecto (se activa desde TutorialManager).
/// </summary>
public class TutorialSign : MonoBehaviour
{
    [Tooltip("VideoPlayer del World Canvas donde se reproduce el video del tutorial.")]
    [SerializeField] private VideoPlayer videoPlayer;

    [Header("Movimiento")]
    [Tooltip("Tiempo de suavizado para SmoothDamp (más alto = más inercia).")]
    [SerializeField] private float moveSmoothTime = 0.5f;

    [Tooltip("Velocidad máxima de movimiento.")]
    [SerializeField] private float maxMoveSpeed = 10f;

    [Header("Rotación")]
    [Tooltip("Velocidad de rotación durante el movimiento y al girar hacia el jugador.")]
    [SerializeField] private float rotationSpeed = 5f;

    /// <summary>
    /// Se dispara cuando el cartel llega al último waypoint y termina de rotar hacia el jugador.
    /// </summary>
    public event Action OnArrived;

    // ─── Estado interno ─────────────────────────────────────────

    private Vector3[] currentWaypoints;
    private int currentWaypointIndex;
    private Vector3 moveVelocity; // Velocidad interna de SmoothDamp
    private bool isMoving;
    private bool isRotatingToFinalTarget;
    private bool hasArrived;

    private Transform finalLookAtTarget;

    // ─── Configuración de llegada ────────────────────────────────

    private const float ARRIVAL_THRESHOLD = 0.05f;
    private const float ROTATION_ARRIVAL_ANGLE = 2f;

    // ─── Lifecycle ──────────────────────────────────────────────

    private void Update()
    {
        if (isMoving)
        {
            UpdateMovement();
            return;
        }

        if (isRotatingToFinalTarget)
        {
            UpdateLookAtFinalTarget();
        }
    }

    // ─── Movimiento por waypoints ────────────────────────────────

    /// <summary>
    /// Mueve el cartel hacia el waypoint actual usando SmoothDamp.
    /// Rota constantemente mirando hacia el waypoint de destino.
    /// Al llegar al último, inicia la rotación hacia el jugador.
    /// </summary>
    private void UpdateMovement()
    {
        if (currentWaypoints == null || currentWaypointIndex >= currentWaypoints.Length)
        {
            isMoving = false;
            return;
        }

        Vector3 targetPos = currentWaypoints[currentWaypointIndex];

        // Rotar mirando hacia el waypoint de destino
        RotateTowards(targetPos);

        // SmoothDamp para movimiento con inercia natural
        transform.position = Vector3.SmoothDamp(
            transform.position,
            targetPos,
            ref moveVelocity,
            moveSmoothTime,
            maxMoveSpeed
        );

        // Verificar llegada al waypoint actual
        float distance = Vector3.Distance(transform.position, targetPos);
        if (distance < ARRIVAL_THRESHOLD)
        {
            transform.position = targetPos;
            currentWaypointIndex++;

            // ¿Llegamos al último waypoint?
            if (currentWaypointIndex >= currentWaypoints.Length)
            {
                isMoving = false;
                moveVelocity = Vector3.zero;
                StartLookAtFinalTarget();
            }
        }
    }

    /// <summary>
    /// Rota el cartel suavemente hacia una posición objetivo.
    /// Solo rota en el eje Y (horizontal) para que no se incline.
    /// </summary>
    private void RotateTowards(Vector3 targetPosition)
    {
        Vector3 direction = targetPosition - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction);
        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            targetRotation,
            rotationSpeed * Time.deltaTime
        );
    }

    // ─── Rotación hacia el target final ──────────────────────────

    /// <summary>
    /// Inicia la rotación suave hacia el finalLookAtTarget después de llegar
    /// al último waypoint (típicamente la pose de cámara del tutorial).
    /// </summary>
    private void StartLookAtFinalTarget()
    {
        if (finalLookAtTarget == null)
        {
            // Sin referencia, reportar llegada directamente
            FinishArrival();
            return;
        }

        isRotatingToFinalTarget = true;
    }

    /// <summary>
    /// Rota suavemente hacia el finalLookAtTarget usando Slerp.
    /// Solo rota en el eje Y (horizontal) para que el cartel no se incline.
    /// </summary>
    private void UpdateLookAtFinalTarget()
    {
        if (finalLookAtTarget == null)
        {
            FinishArrival();
            return;
        }

        Vector3 directionToTarget = finalLookAtTarget.position - transform.position;
        directionToTarget.y = 0f;

        if (directionToTarget.sqrMagnitude < 0.001f)
        {
            FinishArrival();
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(directionToTarget);
        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            targetRotation,
            rotationSpeed * Time.deltaTime
        );

        // Verificar si ya está mirando al target final
        float angle = Quaternion.Angle(transform.rotation, targetRotation);
        if (angle < ROTATION_ARRIVAL_ANGLE)
        {
            transform.rotation = targetRotation;
            FinishArrival();
        }
    }

    /// <summary>
    /// Finaliza la secuencia de llegada y notifica a los suscriptores.
    /// </summary>
    private void FinishArrival()
    {
        isRotatingToFinalTarget = false;
        hasArrived = true;
        OnArrived?.Invoke();
        Debug.Log("[TutorialSign] Cartel llegó y rotó hacia el target final.");
    }

    // ─── API pública ─────────────────────────────────────────────

    /// <summary>
    /// Configura y activa el cartel para una secuencia de tutorial.
    /// Asigna el video, posiciona en el primer waypoint e inicia el movimiento.
    /// </summary>
    /// <param name="video">Video que se reproducirá en el cartel.</param>
    /// <param name="waypoints">Posiciones por las que se moverá el cartel.</param>
    /// <param name="lookAtTarget">
    /// Transform hacia el que el cartel rotará al llegar al último waypoint.
    /// Típicamente la pose de cámara del tutorial; si no hay, suele ser el jugador.
    /// </param>
    public void Activate(VideoClip video, Vector3[] waypoints, Transform lookAtTarget)
    {
        if (waypoints == null || waypoints.Length == 0)
        {
            Debug.LogWarning("[TutorialSign] Activate llamado sin waypoints.");
            return;
        }

        if (videoPlayer != null)
        {
            videoPlayer.source = VideoSource.VideoClip;
            videoPlayer.clip = video;
            videoPlayer.Play();
        }

        // Configurar movimiento
        finalLookAtTarget = lookAtTarget;
        currentWaypoints = waypoints;
        currentWaypointIndex = 0;
        moveVelocity = Vector3.zero;
        hasArrived = false;
        isRotatingToFinalTarget = false;

        // Posicionar en el primer waypoint
        transform.position = waypoints[0];

        // Orientar hacia el segundo waypoint si existe
        if (waypoints.Length > 1)
        {
            Vector3 initialDirection = waypoints[1] - waypoints[0];
            initialDirection.y = 0f;
            if (initialDirection.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(initialDirection);
            }
        }

        // Si solo hay un waypoint, no hay movimiento — ir directo a rotación
        if (waypoints.Length == 1)
        {
            isMoving = false;
            StartLookAtFinalTarget();
        }
        else
        {
            // Empezar a moverse desde el waypoint 0 hacia el 1
            currentWaypointIndex = 1;
            isMoving = true;
        }

        // Activar el GameObject
        gameObject.SetActive(true);
        Debug.Log($"[TutorialSign] Activado con {waypoints.Length} waypoints.");
    }

    /// <summary>
    /// Desactiva el cartel y limpia su estado.
    /// </summary>
    public void Deactivate()
    {
        isMoving = false;
        isRotatingToFinalTarget = false;
        hasArrived = false;
        currentWaypoints = null;
        finalLookAtTarget = null;
        moveVelocity = Vector3.zero;

        if (videoPlayer != null)
        {
            videoPlayer.Stop();
            videoPlayer.clip = null;
        }

        gameObject.SetActive(false);
        Debug.Log("[TutorialSign] Desactivado.");
    }

    /// <summary>Indica si el cartel ya llegó a su destino y rotó hacia el jugador.</summary>
    public bool HasArrived => hasArrived;
}