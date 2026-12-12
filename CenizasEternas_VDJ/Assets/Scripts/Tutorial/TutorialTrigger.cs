using UnityEngine;
using UnityEngine.Video;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Contenedor de datos de un tutorial concreto (video, texto, waypoints, pose de cámara).
/// Ya no es interactuable por sí mismo: la activación se delega a dos hijos:
///   • <see cref="TutorialAutoTrigger"/>: collider que dispara el tutorial por colisión.
///       Solo está activo si <see cref="TutorialPolicyManager.AreTutorialsMandatory"/> es true.
///   • <see cref="TutorialAltar"/>: interactuable manual (E) siempre disponible para repetir el tutorial.
///
/// Ambos hijos llaman a <see cref="RunTutorial"/>, que centraliza el lock anti-spam y la
/// delegación a <see cref="TutorialManager"/>. Eliminamos el flag allowRepeat porque el altar
/// siempre permite repeticiones.
///
/// SETUP:
/// 1. GameObject padre con este componente y los datos del tutorial.
/// 2. Hijo "AutoTrigger" con Collider trigger + TutorialAutoTrigger.
/// 3. Hijo "Altar" con InteractZone (collider trigger) + TutorialAltar (al modelo del altar).
/// </summary>
public class TutorialTrigger : MonoBehaviour
{
    [Header("Contenido del Tutorial")]
    [Tooltip("Video que se mostrará en el cartel.")]
    [SerializeField] private VideoClip tutorialVideo;

    [Tooltip("Texto que se mostrará en el HUD durante el tutorial.")]
    [SerializeField][TextArea(2, 5)] private string tutorialText;

    [Header("Cámara")]
    [Tooltip("Transform con la posición y rotación que tendrá la cámara durante el tutorial. " +
             "Si está vacío, la cámara se calcula automáticamente entre el cartel y el jugador.")]
    [SerializeField] private Transform cameraFocusPose;

    [Header("Waypoints del Cartel")]
    [Tooltip("Puntos por los que se moverá el cartel. Si está vacío, usa localWaypoints.")]
    [SerializeField] private Transform[] waypoints;

    [Tooltip("Waypoints relativos a la posición del trigger (alternativa a Transforms).")]
    [SerializeField] private Vector3[] localWaypoints;

    // ─── Estado interno ─────────────────────────────────────────

    // Lock anti-spam compartido entre el AutoTrigger y el Altar: true desde el primer
    // RunTutorial hasta que el manager dispara OnTutorialEnded. Previene que la colisión
    // del AutoTrigger y la interacción del Altar disparen dos veces el mismo tutorial.
    private bool isCurrentlyRunning;

    private bool isSubscribedToEnd;

    /// <summary>Indica si este trigger tiene un tutorial en curso (incluido el retorno de cámara).</summary>
    public bool IsCurrentlyRunning => isCurrentlyRunning;

    // ─── API pública (llamada por AutoTrigger y Altar) ──────────

    /// <summary>
    /// Ejecuta el tutorial asociado a este trigger.
    /// Centraliza el lock anti-spam y la coordinación con TutorialManager.
    /// Devuelve true si el tutorial empezó, false si se ignoró (ya corriendo,
    /// otro tutorial activo o no hay manager).
    /// </summary>
    public bool RunTutorial(Transform player)
    {
        if (isCurrentlyRunning)
            return false;

        if (TutorialManager.Instance == null)
        {
            Debug.LogWarning($"[TutorialTrigger] No hay TutorialManager en escena. '{gameObject.name}' no puede ejecutarse.");
            return false;
        }

        // Bloquear si otro trigger ya está corriendo
        if (TutorialManager.Instance.IsActive)
            return false;

        if (player == null)
        {
            Debug.LogWarning($"[TutorialTrigger] '{gameObject.name}': player es null.");
            return false;
        }

        isCurrentlyRunning = true;
        SubscribeToTutorialEnd();

        Vector3[] worldWaypoints = BuildWorldWaypoints();
        TutorialManager.Instance.StartTutorial(
            tutorialVideo,
            tutorialText,
            worldWaypoints,
            player,
            cameraFocusPose
        );

        Debug.Log($"[TutorialTrigger] Trigger '{gameObject.name}' activado.");
        return true;
    }

    // ─── Suscripción al evento de fin del tutorial ───────────────

    private void OnDisable()
    {
        UnsubscribeFromTutorialEnd();
        // Si el GO se desactiva en medio de un tutorial, liberar el lock para
        // que al reactivarse pueda volver a usarse.
        isCurrentlyRunning = false;
    }

    private void SubscribeToTutorialEnd()
    {
        if (isSubscribedToEnd || TutorialManager.Instance == null)
            return;

        TutorialManager.Instance.OnTutorialEnded += HandleTutorialEnded;
        isSubscribedToEnd = true;
    }

    private void UnsubscribeFromTutorialEnd()
    {
        if (!isSubscribedToEnd || TutorialManager.Instance == null)
            return;

        TutorialManager.Instance.OnTutorialEnded -= HandleTutorialEnded;
        isSubscribedToEnd = false;
    }

    private void HandleTutorialEnded()
    {
        UnsubscribeFromTutorialEnd();
        isCurrentlyRunning = false;
    }

    // ─── Utilidades ──────────────────────────────────────────────

    /// <summary>
    /// Construye el array de waypoints en world space.
    /// Prioriza Transform[] sobre Vector3[] locales.
    /// </summary>
    private Vector3[] BuildWorldWaypoints()
    {
        if (waypoints != null && waypoints.Length > 0)
        {
            Vector3[] result = new Vector3[waypoints.Length];
            for (int i = 0; i < waypoints.Length; i++)
            {
                result[i] = waypoints[i] != null ? waypoints[i].position : transform.position;
            }
            return result;
        }

        if (localWaypoints != null && localWaypoints.Length > 0)
        {
            Vector3[] result = new Vector3[localWaypoints.Length];
            for (int i = 0; i < localWaypoints.Length; i++)
            {
                result[i] = transform.position + localWaypoints[i];
            }
            return result;
        }

        Debug.LogWarning($"[TutorialTrigger] No hay waypoints en '{gameObject.name}'. Usando posición del trigger.");
        return new Vector3[] { transform.position };
    }

    // ═══════════════════════════════════════════════════════════════
    // PREVIEW EN EDITOR
    // ═══════════════════════════════════════════════════════════════

#if UNITY_EDITOR

    [Header("Preview en Editor (solo en escena)")]
    [Tooltip("Simula la interacción: 0 = pose original, 1 = cámara en focus + cartel en último waypoint + HUD oculto.")]
    [Range(0f, 1f)]
    [SerializeField] private float editorPreviewT;

    [Tooltip("Cámara a animar. Si está vacío usa Camera.main.")]
    [SerializeField] private Camera editorPreviewCamera;

    [Tooltip("Cartel de tutorial a animar por los waypoints. Si está vacío busca uno en escena.")]
    [SerializeField] private TutorialSign editorPreviewSign;

    [Tooltip("HUD a desvanecer. Si está vacío busca un GameHUD en escena.")]
    [SerializeField] private GameHUD editorPreviewHUD;

    // ─── Snapshot serializado para restaurar la pose original ───
    [SerializeField, HideInInspector] private bool previewSnapshotTaken;
    [SerializeField, HideInInspector] private Vector3 snapshotCameraPos;
    [SerializeField, HideInInspector] private Quaternion snapshotCameraRot;
    [SerializeField, HideInInspector] private Vector3 snapshotSignPos;
    [SerializeField, HideInInspector] private Quaternion snapshotSignRot;
    [SerializeField, HideInInspector] private bool snapshotSignActive;
    [SerializeField, HideInInspector] private float snapshotHudAlpha;

    private void OnValidate()
    {
        if (Application.isPlaying)
            return;

        // delayCall evita warnings de "SendMessage cannot be called during OnValidate"
        // y nos da acceso seguro al árbol de escena.
        EditorApplication.delayCall += ApplyEditorPreviewSafe;
    }

    private void ApplyEditorPreviewSafe()
    {
        // El objeto puede haber sido destruido o estar en playmode al ejecutar el delayCall
        if (this == null || Application.isPlaying)
            return;

        ApplyEditorPreview();
    }

    /// <summary>
    /// Aplica la pose interpolada según editorPreviewT.
    /// - t == 0 → restaura el snapshot y lo olvida.
    /// - t  > 0 → captura snapshot si aún no existe e interpola hacia la pose de focus.
    /// </summary>
    private void ApplyEditorPreview()
    {
        ResolveEditorReferences();

        // Restaurar y salir si volvimos a t = 0
        if (editorPreviewT <= Mathf.Epsilon)
        {
            if (previewSnapshotTaken)
                RestoreEditorSnapshot();
            return;
        }

        // Capturar snapshot la primera vez que entramos en preview
        if (!previewSnapshotTaken)
            CaptureEditorSnapshot();

        ApplyCameraPreview(editorPreviewT);
        ApplySignPreview(editorPreviewT);
        ApplyHudPreview(editorPreviewT);
    }

    private void ResolveEditorReferences()
    {
        if (editorPreviewCamera == null)
            editorPreviewCamera = Camera.main;

        if (editorPreviewSign == null)
            editorPreviewSign = FindAnyObjectByType<TutorialSign>(FindObjectsInactive.Include);

        if (editorPreviewHUD == null)
            editorPreviewHUD = FindAnyObjectByType<GameHUD>(FindObjectsInactive.Include);
    }

    private void CaptureEditorSnapshot()
    {
        if (editorPreviewCamera != null)
        {
            snapshotCameraPos = editorPreviewCamera.transform.position;
            snapshotCameraRot = editorPreviewCamera.transform.rotation;
        }

        if (editorPreviewSign != null)
        {
            snapshotSignPos = editorPreviewSign.transform.position;
            snapshotSignRot = editorPreviewSign.transform.rotation;
            snapshotSignActive = editorPreviewSign.gameObject.activeSelf;
        }

        if (editorPreviewHUD != null && editorPreviewHUD.HudRoot != null)
        {
            snapshotHudAlpha = editorPreviewHUD.HudRoot.alpha;
        }
        else
        {
            snapshotHudAlpha = 1f;
        }

        previewSnapshotTaken = true;
    }

    private void RestoreEditorSnapshot()
    {
        if (editorPreviewCamera != null)
        {
            Undo.RecordObject(editorPreviewCamera.transform, "Restore Tutorial Preview");
            editorPreviewCamera.transform.SetPositionAndRotation(snapshotCameraPos, snapshotCameraRot);
        }

        if (editorPreviewSign != null)
        {
            Undo.RecordObject(editorPreviewSign.transform, "Restore Tutorial Preview");
            editorPreviewSign.transform.SetPositionAndRotation(snapshotSignPos, snapshotSignRot);

            if (editorPreviewSign.gameObject.activeSelf != snapshotSignActive)
            {
                Undo.RecordObject(editorPreviewSign.gameObject, "Restore Tutorial Preview");
                editorPreviewSign.gameObject.SetActive(snapshotSignActive);
            }
        }

        if (editorPreviewHUD != null && editorPreviewHUD.HudRoot != null)
        {
            Undo.RecordObject(editorPreviewHUD.HudRoot, "Restore Tutorial Preview");
            editorPreviewHUD.HudRoot.alpha = snapshotHudAlpha;
        }

        previewSnapshotTaken = false;
    }

    private void ApplyCameraPreview(float t)
    {
        if (editorPreviewCamera == null || cameraFocusPose == null)
            return;

        Vector3 targetPos = Vector3.Lerp(snapshotCameraPos, cameraFocusPose.position, t);
        Quaternion targetRot = Quaternion.Slerp(snapshotCameraRot, cameraFocusPose.rotation, t);

        Undo.RecordObject(editorPreviewCamera.transform, "Tutorial Preview");
        editorPreviewCamera.transform.SetPositionAndRotation(targetPos, targetRot);
    }

    private void ApplySignPreview(float t)
    {
        if (editorPreviewSign == null)
            return;

        Vector3[] points = BuildWorldWaypoints();
        if (points == null || points.Length == 0)
            return;

        // Asegurar que el cartel sea visible durante el preview
        if (!editorPreviewSign.gameObject.activeSelf)
        {
            Undo.RecordObject(editorPreviewSign.gameObject, "Tutorial Preview");
            editorPreviewSign.gameObject.SetActive(true);
        }

        // Posición interpolada a lo largo de los segmentos
        float scaled = Mathf.Clamp01(t) * Mathf.Max(1, points.Length - 1);
        int segmentIndex = Mathf.Clamp(Mathf.FloorToInt(scaled), 0, Mathf.Max(0, points.Length - 2));
        float localT = points.Length > 1 ? scaled - segmentIndex : 0f;

        Vector3 signPos = points.Length == 1
            ? points[0]
            : Vector3.Lerp(points[segmentIndex], points[segmentIndex + 1], localT);

        // Target a mirar:
        // - Durante el viaje: el siguiente waypoint del segmento actual.
        // - En el último segmento + hay cameraFocusPose: se va mezclando hacia la pose de cámara
        //   (replica el StartLookAtFinalTarget del runtime).
        Vector3 lookPoint = points.Length == 1
            ? points[0]
            : points[segmentIndex + 1];

        bool isLastSegment = points.Length > 1 && segmentIndex == points.Length - 2;
        if (cameraFocusPose != null && (isLastSegment || points.Length == 1))
        {
            float blend = points.Length == 1 ? t : localT;
            lookPoint = Vector3.Lerp(lookPoint, cameraFocusPose.position, blend);
        }

        Vector3 lookDir = lookPoint - signPos;
        lookDir.y = 0f;

        Quaternion signRot = lookDir.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(lookDir.normalized)
            : editorPreviewSign.transform.rotation;

        Undo.RecordObject(editorPreviewSign.transform, "Tutorial Preview");
        editorPreviewSign.transform.SetPositionAndRotation(signPos, signRot);
    }

    private void ApplyHudPreview(float t)
    {
        if (editorPreviewHUD == null || editorPreviewHUD.HudRoot == null)
            return;

        Undo.RecordObject(editorPreviewHUD.HudRoot, "Tutorial Preview");
        editorPreviewHUD.HudRoot.alpha = Mathf.Lerp(snapshotHudAlpha, 0f, t);
    }

#endif

    // ─── Gizmos ──────────────────────────────────────────────────

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Vector3[] points = BuildWorldWaypoints();

        if (points == null || points.Length == 0)
            return;

        // Dibujar waypoints y conexiones
        for (int i = 0; i < points.Length; i++)
        {
            Gizmos.color = i == 0 ? Color.green : (i == points.Length - 1 ? Color.red : Color.yellow);
            Gizmos.DrawSphere(points[i], 0.25f);

            if (i < points.Length - 1)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawLine(points[i], points[i + 1]);
            }
        }

        // Etiquetas en waypoints
        UnityEditor.Handles.color = Color.white;
        for (int i = 0; i < points.Length; i++)
        {
            string label = i == 0 ? "[Inicio]" : (i == points.Length - 1 ? "[Final]" : $"[{i}]");
            UnityEditor.Handles.Label(points[i] + Vector3.up * 0.5f, label);
        }

        // Dibujar la pose de cámara como un frustum simple
        if (cameraFocusPose != null)
        {
            Gizmos.color = new Color(1f, 0.5f, 0f, 1f); // naranja
            Gizmos.matrix = Matrix4x4.TRS(cameraFocusPose.position, cameraFocusPose.rotation, Vector3.one);
            Gizmos.DrawFrustum(Vector3.zero, 50f, 1.5f, 0.1f, 1.6f);
            Gizmos.matrix = Matrix4x4.identity;

            UnityEditor.Handles.color = new Color(1f, 0.6f, 0.1f, 1f);
            UnityEditor.Handles.Label(cameraFocusPose.position + Vector3.up * 0.3f, "[Pose Cámara]");
        }
    }
#endif
}
