using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Plataforma que se mueve en un patrón fijo entre waypoints.
/// USA FIXEDUPDATE para movimiento determinístico que funciona bien con CharacterController.
/// 
/// Modos de recorrido:
/// - PingPong: va y vuelve entre waypoints.
/// - Loop: recorre todos los waypoints y vuelve al primero cíclicamente.
/// - OneWay: recorre todos los waypoints una sola vez y se detiene en el último.
/// 
/// IMPORTANTE: 
/// - El GameObject debe tener el tag "MovingPlatform"
/// - La plataforma debe estar en el layer "Ground"
/// </summary>
public class MovingPlatform : MonoBehaviour
{
    // ─── Configuración de movimiento ──────────────────────────────

    [Header("Movimiento")]
    [Tooltip("Puntos por los que pasa la plataforma. Si está vacío, usa localWaypoints.")]
    [SerializeField] private Transform[] waypoints;

    [Tooltip("Waypoints relativos a la posición inicial (si no se asignan transforms).")]
    [SerializeField] private Vector3[] localWaypoints;

    [Tooltip("Velocidad de movimiento de la plataforma.")]
    [SerializeField] private float moveSpeed = 3f;

    [Tooltip("Tiempo de espera en cada waypoint.")]
    [SerializeField] private float waitTime = 0.5f;

    // ─── Configuración de comportamiento ──────────────────────────

    [Header("Comportamiento")]
    [Tooltip("Si está activo, la plataforma va y vuelve. Si no, hace un loop.")]
    [SerializeField] private bool pingPong = true;

    [Tooltip("Si está activo, la plataforma solo hace el recorrido de ida y se detiene al llegar al último waypoint. Ignora pingPong y loop.")]
    [SerializeField] private bool oneWay = false;

    [Tooltip("Si está activo, la plataforma empieza a moverse automáticamente.")]
    [SerializeField] private bool startActive = true;

    [Tooltip("Si es true, la plataforma se mueve. Si es false, se detiene en el waypoint actual.")]
    [SerializeField] private bool canMove = true;

    public bool CanMove { get => canMove; set => canMove = value; }

    // ─── Estado interno ───────────────────────────────────────────

    private Vector3[] worldWaypoints;
    private int currentWaypointIndex;
    private int direction = 1;
    private float waitTimer;
    private bool isWaiting;
    private bool isActive;
    private bool hasFinished; // Solo usado en modo oneWay

    private Vector3 lastPosition;
    private Vector3 deltaMovement;

    /// <summary>Cuánto se movió la plataforma este FixedUpdate.</summary>
    public Vector3 DeltaMovement => deltaMovement;

    // ─── Inicialización ───────────────────────────────────────────

    private void Start()
    {
        InitializeWaypoints();
        isActive = startActive;
        lastPosition = transform.position;

        if (!gameObject.CompareTag("MovingPlatform"))
            Debug.LogWarning($"[MovingPlatform] '{gameObject.name}' no tiene el tag 'MovingPlatform'.", this);
    }

    private void InitializeWaypoints()
    {
        if (waypoints != null && waypoints.Length > 0)
        {
            worldWaypoints = new Vector3[waypoints.Length];
            for (int i = 0; i < waypoints.Length; i++)
            {
                worldWaypoints[i] = waypoints[i] != null ? waypoints[i].position : transform.position;
            }
            return;
        }

        if (localWaypoints != null && localWaypoints.Length > 0)
        {
            worldWaypoints = new Vector3[localWaypoints.Length + 1];
            worldWaypoints[0] = transform.position;

            for (int i = 0; i < localWaypoints.Length; i++)
            {
                worldWaypoints[i + 1] = transform.position + localWaypoints[i];
            }
            return;
        }

        worldWaypoints = new Vector3[] { transform.position };
        Debug.LogWarning($"[MovingPlatform] No hay waypoints en '{gameObject.name}'.", this);
    }

    // ─── Movimiento ───────────────────────────────────────────────

    private void FixedUpdate()
    {
        if (!canMove)
        {
            deltaMovement = Vector3.zero;
            return;
        }

        if (!isActive || worldWaypoints.Length <= 1)
        {
            deltaMovement = Vector3.zero;
            return;
        }

        // En modo oneWay, si ya terminó el recorrido, no mover más
        if (oneWay && hasFinished)
        {
            deltaMovement = Vector3.zero;
            return;
        }

        lastPosition = transform.position;

        if (isWaiting)
        {
            UpdateWait();
            deltaMovement = Vector3.zero;
            return;
        }

        MoveTowardsWaypoint();
        deltaMovement = transform.position - lastPosition;
    }

    private void MoveTowardsWaypoint()
    {
        Vector3 targetPosition = worldWaypoints[currentWaypointIndex];
        Vector3 newPosition = Vector3.MoveTowards(
            transform.position,
            targetPosition,
            moveSpeed * Time.fixedDeltaTime
        );

        transform.position = newPosition;

        if (Vector3.Distance(transform.position, targetPosition) < 0.01f)
        {
            transform.position = targetPosition;
            OnReachedWaypoint();
        }
    }

    private void OnReachedWaypoint()
    {
        // En modo oneWay, si llegamos al último waypoint, detenerse
        if (oneWay && currentWaypointIndex >= worldWaypoints.Length - 1)
        {
            hasFinished = true;
            return;
        }

        if (waitTime > 0f)
        {
            isWaiting = true;
            waitTimer = waitTime;
            return;
        }

        AdvanceToNextWaypoint();
    }

    private void UpdateWait()
    {
        waitTimer -= Time.fixedDeltaTime;

        if (waitTimer <= 0f)
        {
            isWaiting = false;
            AdvanceToNextWaypoint();
        }
    }

    private void AdvanceToNextWaypoint()
    {
        if (pingPong)
        {
            currentWaypointIndex += direction;

            if (currentWaypointIndex >= worldWaypoints.Length)
            {
                currentWaypointIndex = worldWaypoints.Length - 2;
                direction = -1;
            }
            else if (currentWaypointIndex < 0)
            {
                currentWaypointIndex = 1;
                direction = 1;
            }
        }
        else
        {
            currentWaypointIndex = (currentWaypointIndex + 1) % worldWaypoints.Length;
        }
    }

    // ─── API pública ──────────────────────────────────────────────

    public void SetActive(bool active)
    {
        isActive = active;
    }

    public void ResetToStart()
    {
        if (worldWaypoints != null && worldWaypoints.Length > 0)
        {
            transform.position = worldWaypoints[0];
            currentWaypointIndex = 0;
            direction = 1;
            isWaiting = false;
            hasFinished = false;
        }
    }

    // ─── API para editor ──────────────────────────────────────────

    /// <summary>Obtiene los waypoints para visualización en editor.</summary>
    public Vector3[] GetWaypointsForEditor()
    {
        if (Application.isPlaying && worldWaypoints != null)
            return worldWaypoints;

        if (waypoints != null && waypoints.Length > 0)
        {
            Vector3[] preview = new Vector3[waypoints.Length];
            for (int i = 0; i < waypoints.Length; i++)
            {
                preview[i] = waypoints[i] != null ? waypoints[i].position : transform.position;
            }
            return preview;
        }

        if (localWaypoints != null && localWaypoints.Length > 0)
        {
            Vector3[] preview = new Vector3[localWaypoints.Length + 1];
            preview[0] = transform.position;
            for (int i = 0; i < localWaypoints.Length; i++)
            {
                preview[i + 1] = transform.position + localWaypoints[i];
            }
            return preview;
        }

        return new Vector3[] { transform.position };
    }

    /// <summary>Velocidad de movimiento para cálculos en editor.</summary>
    public float GetMoveSpeed() => moveSpeed;

    /// <summary>Indica si es modo ping-pong para cálculos en editor.</summary>
    public bool IsPingPong() => pingPong;

    /// <summary>Indica si es modo solo ida para cálculos en editor.</summary>
    public bool IsOneWay() => oneWay;
}

// ─── Editor personalizado ────────────────────────────────────────

#if UNITY_EDITOR
[CustomEditor(typeof(MovingPlatform))]
public class MovingPlatformEditor : Editor
{
    private GUIStyle labelStyle;
    private GUIStyle totalLabelStyle;

    private void OnEnable()
    {
        labelStyle = null;
        totalLabelStyle = null;
    }

    private void InitStyles()
    {
        labelStyle ??= new GUIStyle(EditorStyles.boldLabel)
        {
            normal = { textColor = Color.white },
            fontSize = 11,
            alignment = TextAnchor.MiddleCenter
        };

        totalLabelStyle ??= new GUIStyle(EditorStyles.boldLabel)
        {
            normal = { textColor = Color.green },
            fontSize = 13,
            alignment = TextAnchor.MiddleLeft
        };
    }

    private void OnSceneGUI()
    {
        MovingPlatform platform = (MovingPlatform)target;
        Vector3[] points = platform.GetWaypointsForEditor();

        if (points == null || points.Length < 2)
            return;

        InitStyles();

        float speed = platform.GetMoveSpeed();
        if (speed <= 0f) speed = 1f;

        float totalDistance = 0f;
        float totalTime = 0f;

        // Dibujar waypoints y conexiones
        for (int i = 0; i < points.Length; i++)
        {
            Handles.color = Color.yellow;
            Handles.SphereHandleCap(0, points[i], Quaternion.identity, 0.4f, EventType.Repaint);
            Handles.Label(points[i] + Vector3.up * 0.7f, $"[{i}]", labelStyle);

            if (i < points.Length - 1)
            {
                Vector3 start = points[i];
                Vector3 end = points[i + 1];
                float distance = Vector3.Distance(start, end);
                float time = distance / speed;

                totalDistance += distance;
                totalTime += time;

                Handles.color = Color.cyan;
                Handles.DrawLine(start, end, 2f);

                Vector3 midPoint = (start + end) * 0.5f;
                Vector3 dir = (end - start).normalized;
                Vector3 perpendicular = Vector3.Cross(dir, Vector3.up).normalized;
                Vector3 labelPos = midPoint + perpendicular * 0.5f + Vector3.up * 0.3f;

                string info = $"{distance:F2}m | {time:F2}s";
                Handles.Label(labelPos, info, labelStyle);
            }
        }

        // Si es loop (no pingPong y no oneWay), dibujar línea de vuelta
        if (!platform.IsPingPong() && !platform.IsOneWay() && points.Length > 1)
        {
            Vector3 start = points[^1];
            Vector3 end = points[0];
            float distance = Vector3.Distance(start, end);
            float time = distance / speed;

            totalDistance += distance;
            totalTime += time;

            Handles.color = new Color(0f, 1f, 1f, 0.5f);
            Handles.DrawDottedLine(start, end, 4f);

            Vector3 midPoint = (start + end) * 0.5f;
            Vector3 dir = (end - start).normalized;
            Vector3 perpendicular = Vector3.Cross(dir, Vector3.up).normalized;
            Vector3 labelPos = midPoint + perpendicular * 0.5f + Vector3.up * 0.3f;

            string info = $"{distance:F2}m | {time:F2}s (loop)";
            Handles.Label(labelPos, info, labelStyle);
        }

        // Mostrar totales cerca del primer waypoint
        if (points.Length > 1)
        {
            Vector3 totalLabelPos = points[0] + Vector3.up * 1.5f + Vector3.right * 0.5f;
            string totalInfo;

            if (platform.IsOneWay())
            {
                totalInfo = $"Solo ida: {totalDistance:F2}m | {totalTime:F2}s";
            }
            else if (platform.IsPingPong())
            {
                totalInfo = $"Total: {totalDistance:F2}m | {totalTime:F2}s (ida)\n" +
                           $"Ida y vuelta: {totalDistance * 2:F2}m | {totalTime * 2:F2}s";
            }
            else
            {
                totalInfo = $"Ciclo completo: {totalDistance:F2}m | {totalTime:F2}s";
            }

            Handles.Label(totalLabelPos, totalInfo, totalLabelStyle);
        }
    }

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        MovingPlatform platform = (MovingPlatform)target;
        Vector3[] points = platform.GetWaypointsForEditor();

        if (points == null || points.Length < 2)
            return;

        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Información de Ruta", EditorStyles.boldLabel);

        float speed = platform.GetMoveSpeed();
        if (speed <= 0f) speed = 1f;

        float totalDistance = 0f;

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        for (int i = 0; i < points.Length - 1; i++)
        {
            float distance = Vector3.Distance(points[i], points[i + 1]);
            float time = distance / speed;
            totalDistance += distance;

            EditorGUILayout.LabelField($"[{i}] → [{i + 1}]", $"{distance:F2}m  |  {time:F2}s");
        }

        if (!platform.IsPingPong() && !platform.IsOneWay() && points.Length > 1)
        {
            float loopDistance = Vector3.Distance(points[^1], points[0]);
            float loopTime = loopDistance / speed;
            totalDistance += loopDistance;

            EditorGUILayout.LabelField($"[{points.Length - 1}] → [0] (loop)", $"{loopDistance:F2}m  |  {loopTime:F2}s");
        }

        EditorGUILayout.Space(5);
        EditorGUILayout.LabelField("", GUI.skin.horizontalSlider);

        float totalTime = totalDistance / speed;

        if (platform.IsOneWay())
        {
            EditorGUILayout.LabelField("Total (solo ida)", $"{totalDistance:F2}m  |  {totalTime:F2}s");
        }
        else if (platform.IsPingPong())
        {
            EditorGUILayout.LabelField("Total (ida)", $"{totalDistance:F2}m  |  {totalTime:F2}s");
            EditorGUILayout.LabelField("Total (ida y vuelta)", $"{totalDistance * 2:F2}m  |  {totalTime * 2:F2}s");
        }
        else
        {
            EditorGUILayout.LabelField("Total (ciclo)", $"{totalDistance:F2}m  |  {totalTime:F2}s");
        }

        EditorGUILayout.EndVertical();
    }
}
#endif