using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Orquestador del Evento 2 — Cinemática final.
///
/// Flujo:
///   1. El jugador entra al trigger de inicio.
///   2. Se desactivan todos los inputs del jugador.
///   3. La cámara se pone en modo OTS mirando al cinematic target desde el jugador.
///   4. El cinematic target se mueve de punto A a punto B con curva de animación.
///   5. Al llegar a B: FadeOut y se carga la escena destino (menú principal).
///
/// SETUP:
/// - Poner este script en un GameObject con BoxCollider (Is Trigger).
/// - Asignar cinematicTarget (el GO que se moverá), pointA, pointB.
/// - Asignar cameraController, respawnUI.
/// - Asignar targetSceneName con el nombre exacto de la escena destino.
/// </summary>
public class LevelEvent2 : MonoBehaviour
{
    // ─── Trigger de inicio ───────────────────────────────────────

    [Header("Cámara")]
    [Tooltip("Referencia al CameraController de la escena.")]
    [SerializeField] private CameraController cameraController;

    [Tooltip("Velocidad del lerp de rotación de la cámara al seguir el target.")]
    [SerializeField] private float cameraLookAtSpeed = 5f;

    [Header("Jugador")]
    [Tooltip("Referencia al PlayerAnimator para forzar Idle al iniciar la cinemática.")]
    [SerializeField] private PlayerAnimator playerAnimator;

    // ─── Animaciones de la cinemática ────────────────────────────

    [Header("Ending Animations")]
    [Tooltip("Animator del personaje Zarik (estado destino: 'Zarik Ending Anim').")]
    [SerializeField] private Animator zarikAnimator;

    [Tooltip("Animator del suelo/rocas (estado destino: 'Rocas Ending Anim').")]
    [SerializeField] private Animator rocasAnimator;

    // ─── Animaciones de la cinemática ────────────────────────────
    /*
    [Header("Cinematic Target")]
    [Tooltip("GameObject que la cámara mirará y que se mueve de A a B.")]
    [SerializeField] private Transform cinematicTarget;

    [Tooltip("Punto de inicio del recorrido.")]
    [SerializeField] private Transform pointA;

    [Tooltip("Punto de destino del recorrido.")]
    [SerializeField] private Transform pointB;

    [Tooltip("Tiempo en segundos que tarda en ir de A a B.")]
    [SerializeField] private float travelDuration = 4f;

    [Tooltip("Curva de animación del recorrido. Permite acelerar/desacelerar.")]
    [SerializeField] private AnimationCurve travelCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    */

    // ─── Final ──────────────────────────────────────────────────

    [Header("Final")]
    [Tooltip("Referencia al UI de fade.")]
    [SerializeField] private RespawnUI respawnUI;

    [Tooltip("Nombre exacto de la escena a cargar al terminar (ej: 'MainMenu').")]
    [SerializeField] private string targetSceneName = "MainMenu";

    [Tooltip("Segundos de espera en negro antes de cargar la escena.")]
    [SerializeField] private float holdBlackDuration = 1f;

    // ─── Nombres de estados del Animator ─────────────────────────

    // Nombres exactos de los estados en los Animator Controllers
    private const string ZarikAnimStateName = "Zarik Ending Anim";
    private const string RocasAnimStateName = "Rocas Ending Anim";
    private const string EndingAnimTrigger = "Ending Anim";

    // ─── Estado interno ──────────────────────────────────────────

    private enum EventState
    {
        Idle,
        Active,
        Finished
    }

    private EventState currentState = EventState.Idle;
   // private float travelElapsed;

    // ─── Detección de triggers ───────────────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        if (currentState == EventState.Idle)
        {
            StartCinematic();
        }
    }

    // ─── Update ──────────────────────────────────────────────────

    private void Update()
    {
        if (currentState != EventState.Active)
            return;

        //UpdateTargetMovement();
    }

    // ─── Flujo ───────────────────────────────────────────────────

    private void StartCinematic()
    {
        currentState = EventState.Active;
        //travelElapsed = 0f;

        // Pasar a estado Cinematic — oculta HUD automáticamente
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SetGameState(GameManager.GameState.Cinematic);
        }

        // Desactivar todos los inputs del jugador
        if (InputManager.Instance != null)
        {
            InputManager.Instance.DisableInput();
        }

        // Forzar animación a Idle para que no se quede corriendo
        if (playerAnimator != null)
        {
            playerAnimator.ForceIdleState();
        }

        // Posicionar el target en el punto A
        /*
        if (cinematicTarget != null && pointA != null)
        {
            cinematicTarget.position = pointA.position;
        }
        */

        // Activar cámara OTS mirando al target desde la posición del jugador
        if (cameraController != null) // && cinematicTarget != null)
        {
           // cameraController.StartLookAtOverride(cinematicTarget, cameraLookAtSpeed);
        }

        StartCoroutine(RunEndingSequence());
    }

    /// <summary>
    /// Mueve el cinematic target de A a B usando la curva de animación.
    /// Al llegar a B, inicia la secuencia de cierre.
    /// </summary>
    /// 
    /*
    private void UpdateTargetMovement()
    {
        if (cinematicTarget == null || pointA == null || pointB == null)
            return;

        travelElapsed += Time.deltaTime;

        float t = Mathf.Clamp01(travelElapsed / travelDuration);
        float curvedT = travelCurve.Evaluate(t);

        cinematicTarget.position = Vector3.LerpUnclamped(pointA.position, pointB.position, curvedT);

        // Llegó al destino
        if (t >= 1f)
        {
            currentState = EventState.Finished;
            StartCoroutine(FinishCinematic());
        }
    }
    */

    // ─── Secuencia de animaciones ─────────────────────────────────

    /// <summary>
    /// Dispara ambas animaciones simultáneamente y espera a que ambas terminen.
    /// Fase 1: esperar que el Animator salga del estado Empty.
    /// Fase 2: esperar que normalizedTime llegue a 1 (animación completa).
    /// </summary>
    private IEnumerator RunEndingSequence()
    {
        // Disparar ambos triggers al mismo tiempo
        if (zarikAnimator != null)
        {
            zarikAnimator.SetTrigger(EndingAnimTrigger);
        }

        if (rocasAnimator != null)
        {
            rocasAnimator.SetTrigger(EndingAnimTrigger);
        }

        // Fase 1 — esperar a que ambos Animators entren al estado de la animación
        yield return new WaitUntil(() =>
            IsInState(zarikAnimator, ZarikAnimStateName) &&
            IsInState(rocasAnimator, RocasAnimStateName)
        );

        // Fase 2 — esperar a que ambas animaciones lleguen al final
        yield return new WaitUntil(() =>
            IsAnimationFinished(zarikAnimator, ZarikAnimStateName) &&
            IsAnimationFinished(rocasAnimator, RocasAnimStateName)
        );

        currentState = EventState.Finished;
        StartCoroutine(FinishCinematic());
    }

    // ─── Helpers de Animator ──────────────────────────────────────

    /// <summary>
    /// Devuelve true si el Animator está actualmente en el estado indicado (layer 0).
    /// </summary>
    private bool IsInState(Animator animator, string stateName)
    {
        if (animator == null)
            return true; // Si no hay referencia, no bloqueamos la espera

        return animator.GetCurrentAnimatorStateInfo(0).IsName(stateName);
    }

    /// <summary>
    /// Devuelve true si la animación en el estado indicado ha llegado al final (normalizedTime >= 1).
    /// </summary>
    private bool IsAnimationFinished(Animator animator, string stateName)
    {
        if (animator == null)
            return true;

        AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
        return stateInfo.IsName(stateName) && stateInfo.normalizedTime >= 1f;
    }

    // ─── Cierre ──────────────────────────────────────────────────

    private IEnumerator FinishCinematic()
    {
        // Detener el LookAt Override de la cámara
        if (cameraController != null)
        {
            cameraController.StopLookAtOverride();
        }

        // FadeOut (pantalla a negro)
        if (respawnUI != null)
        {
            yield return StartCoroutine(respawnUI.FadeIn());
        }

        // Esperar en negro
        yield return new WaitForSecondsRealtime(holdBlackDuration);

        // Restaurar inputs antes de cambiar de escena
        if (InputManager.Instance != null)
        {
            InputManager.Instance.EnableInput();
        }

        // Cambiar GameState a Menu antes de cargar la escena
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SetGameState(GameManager.GameState.Menu);
        }

        Time.timeScale = 1f;
        SceneManager.LoadScene(targetSceneName);
    }

    // ─── Debug ───────────────────────────────────────────────────
    /*
    private void OnDrawGizmos()
    {
        if (pointA == null || pointB == null)
            return;

        // Línea del recorrido A → B
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.8f);
        Gizmos.DrawLine(pointA.position, pointB.position);

        // Punto A
        Gizmos.DrawWireSphere(pointA.position, 0.3f);

        // Punto B
        Gizmos.color = new Color(1f, 0.4f, 0.1f, 0.8f);
        Gizmos.DrawWireSphere(pointB.position, 0.3f);

        // Cinematic target posición actual
        if (cinematicTarget != null)
        {
            Gizmos.color = new Color(1f, 1f, 0f, 0.6f);
            Gizmos.DrawWireSphere(cinematicTarget.position, 0.4f);
        }

#if UNITY_EDITOR
        if (pointA != null)
        {
            UnityEditor.Handles.Label(pointA.position + Vector3.up * 1f, "A (Inicio)");
        }

        if (pointB != null)
        {
            UnityEditor.Handles.Label(pointB.position + Vector3.up * 1f, "B (Fin)");
        }
#endif
    }
    */
}