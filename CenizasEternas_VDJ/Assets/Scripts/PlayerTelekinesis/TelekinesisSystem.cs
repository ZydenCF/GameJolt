using System;
using UnityEngine;

/// <summary>
/// Sistema de telekinesis del jugador.
/// Maneja la detección de objetos agarrables, el hold con drain de magia,
/// el lanzamiento hacia donde apunta el crosshair, y la liberación automática
/// por falta de magia o salir del modo apuntado.
/// Los objetos se achican al ser agarrados y se agrandan al ser lanzados/soltados (lerpeados).
/// </summary>
public class TelekinesisSystem : MonoBehaviour
{
    [Header("Detección")]
    [Tooltip("Rango máximo para agarrar objetos.")]
    [SerializeField] private float grabRange = 20f;

    [Tooltip("Layers de objetos agarrables.")]
    [SerializeField] private LayerMask grabbableLayer;

    [Header("Hold")]
    [Tooltip("Transform del punto donde se sostiene el objeto (asignado en el jugador).")]
    [SerializeField] private Transform holdPoint;

    [Tooltip("Hold point alternativo, usado por objetos que implementan ICustomHoldSettings.UseAlternateHoldPoint (ej: Apallimay, sostenido sobre la cabeza del jugador en vez de en la mano).")]
    [SerializeField] private Transform alternateHoldPoint;

    [Tooltip("Escala del objeto mientras está en hold (proporción de la original).")]
    [SerializeField] private float holdScaleMultiplier = 0.1f;

    [Tooltip("Velocidad del lerp de escala al agarrar/soltar.")]
    [SerializeField] private float scaleLerpSpeed = 8f;

    [Tooltip("Velocidad del lerp de posición al ir hacia el hold point.")]
    [SerializeField] private float positionLerpSpeed = 15f;

    [Tooltip("Costo de magia por segundo mientras se sostiene un objeto.")]
    [SerializeField] private float holdMagicDrainRate = 8f;

    [Header("Lanzamiento")]
    [Tooltip("Fuerza de lanzamiento del objeto.")]
    [SerializeField] private float throwForce = 40f;

    [Header("Penalización por Hold")]
    [Tooltip("Multiplicador de velocidad mientras se sostiene un objeto (0-1). Ej: 0.5 = 50% de velocidad.")]
    [Range(0f, 1f)]
    [SerializeField] private float holdSpeedMultiplier = 0.5f;

    [Tooltip("Multiplicador de salto mientras se sostiene un objeto (0-1). Ej: 0.7 = 70% de fuerza de salto.")]
    [Range(0f, 1f)]
    [SerializeField] private float holdJumpMultiplier = 0.7f;

    [Header("Referencias")]
    [Tooltip("Transform de la cámara para calcular la dirección de apuntado.")]
    [SerializeField] private Transform cameraTransform;

    [Tooltip("GameObject del crosshair UI (se activa/desactiva con el modo apuntado).")]
    [SerializeField] private GameObject crosshairUI;

    /// <summary>Se dispara cuando se agarra un objeto.</summary>
    public event Action OnObjectGrabbed;

    /// <summary>Se dispara cuando se lanza un objeto.</summary>
    public event Action OnObjectThrown;

    /// <summary>Se dispara cuando se suelta un objeto sin lanzar.</summary>
    public event Action OnObjectDropped;

    private PlayerController playerController;
    private PlayerMotor playerMotor;
    private InputManager inputManager;
    private MagicSystem magicSystem;

    private IGrabbable currentGrabbable;
    private bool isHolding;

    // Estado del lerp de escala y posición durante el hold
    private Vector3 targetHoldScale;
    private bool isLerpingToHold;

    // Estado del lerp de escala durante el lanzamiento/soltar
    private IGrabbable releasingObject;
    private Vector3 releaseOriginalScale;
    private bool isLerpingRelease;
    private float releaseLerpProgress;

    public bool IsHolding => isHolding;
    public IGrabbable CurrentGrabbable => currentGrabbable;
    public Transform HoldPoint => holdPoint;
    public Transform AlternateHoldPoint => alternateHoldPoint;

    // Hold point efectivamente en uso para el grabbable actual (holdPoint o
    // alternateHoldPoint, según ICustomHoldSettings.UseAlternateHoldPoint).
    // Se decide una vez al agarrar y se usa durante todo el hold/lanzamiento,
    // en vez de resolverlo cada frame.
    private Transform activeHoldPoint;

    // Flag para hold forzado sin drain de magia (ej: Apallimay en hold)
    private bool holdWithoutMagicDrain;

    private void Awake()
    {
        playerController = GetComponent<PlayerController>();
        playerMotor = GetComponent<PlayerMotor>();
    }

    private void OnEnable()
    {
        inputManager = InputManager.Instance;
        magicSystem = MagicSystem.Instance;

        // Usamos OnAttackPressed para ambas acciones (agarrar y lanzar)
        // El contexto (si tiene objeto o no) determina qué hacer
        inputManager.OnAttackPressed += HandleAttackInput;

        // Escuchar el flag de aiming en lugar del estado
        playerController.OnAimingChanged += HandleAimingChanged;
        magicSystem.OnMagicDepleted += HandleMagicDepleted;
    }

    private void OnDisable()
    {
        if (inputManager != null)
        {
            inputManager.OnAttackPressed -= HandleAttackInput;
        }

        if (playerController != null)
        {
            playerController.OnAimingChanged -= HandleAimingChanged;
        }

        if (magicSystem != null)
        {
            magicSystem.OnMagicDepleted -= HandleMagicDepleted;
        }
    }

    private void Update()
    {
        UpdateHold();
        UpdateReleaseLerp();
    }

    // ─── Input unificado ─────────────────────────────────────────

    /// <summary>
    /// Maneja el input de ataque en modo apuntado.
    /// Si no tiene objeto, intenta agarrar. Si tiene objeto, lo lanza.
    /// </summary>
    private void HandleAttackInput()
    {
        // Solo funciona en modo apuntado
        if (!playerController.IsAiming)
            return;

        if (isHolding)
        {
            ThrowObject();
        }
        else
        {
            TryGrab();
        }
    }

    // ─── Agarrar ─────────────────────────────────────────────────

    private void TryGrab()
    {
        if (cameraTransform == null)
            return;

        // Raycast desde el centro de la cámara hacia adelante
        Ray ray = new(cameraTransform.position, cameraTransform.forward);

        if (!Physics.Raycast(ray, out RaycastHit hit, grabRange, grabbableLayer, QueryTriggerInteraction.Ignore))
            return;

        IGrabbable grabbable = hit.collider.GetComponent<IGrabbable>();
        if (grabbable == null || grabbable.IsGrabbed)
            return;

        GrabObject(grabbable);
    }

    private void GrabObject(IGrabbable grabbable)
    {
        currentGrabbable = grabbable;
        isHolding = true;
        isLerpingToHold = true;

        // [Cambio] Antes se resolvía el hold point/escala ANTES de OnGrab(),
        // así que un grabbable que decide su ICustomHoldSettings recién
        // dentro de OnGrab() (ej: Apallimay.useHeadHoldPoint, según
        // currentState) quedaba resuelto con el valor viejo -- llegaba tarde.
        // Orden anterior:
        // activeHoldPoint = GetHoldPointFor(grabbable);
        // float scaleMultiplier = GetHoldScaleMultiplierFor(grabbable);
        // targetHoldScale = grabbable.OriginalScale * scaleMultiplier;
        // grabbable.OnGrab();

        // Notificar al objeto que fue agarrado PRIMERO: así puede actualizar
        // su propio estado (ej: ICustomHoldSettings) antes de que se lo consulte.
        grabbable.OnGrab();

        // Resolver hold point y multiplicador de escala: usar los overrides de
        // ICustomHoldSettings si el grabbable la implementa (ej: Apallimay),
        // si no, los genéricos del sistema.
        activeHoldPoint = GetHoldPointFor(grabbable);
        float scaleMultiplier = GetHoldScaleMultiplierFor(grabbable);

        // Calcular la escala objetivo para el hold
        targetHoldScale = grabbable.OriginalScale * scaleMultiplier;

        // Aplicar penalización de movimiento por sostener objeto
        playerMotor.SetMovementPenalty(holdSpeedMultiplier, holdJumpMultiplier);

        OnObjectGrabbed?.Invoke();
    }

    /// <summary>
    /// Fuerza a recalcular el hold point activo para el objeto que se está
    /// sosteniendo actualmente, según el estado ACTUAL de
    /// ICustomHoldSettings.UseAlternateHoldPoint (no el que tenía al momento
    /// de agarrarlo). Útil para objetos cuyo hold point cambia a mitad del
    /// hold (ej: Apallimay, que arranca en la cabeza mientras ataca, y pasa a
    /// la mano cuando el jugador rompe su control completando el mash). No
    /// hace nada si no hay nada en hold actualmente.
    /// </summary>
    public void RefreshActiveHoldPoint()
    {
        if (!isHolding || currentGrabbable == null)
            return;

        activeHoldPoint = GetHoldPointFor(currentGrabbable);
    }

    /// <summary>
    /// Hold point efectivo para este grabbable: el alternativo (ej: cabeza) si
    /// implementa ICustomHoldSettings.UseAlternateHoldPoint y hay uno asignado
    /// en el inspector; si no, el genérico (mano).
    /// </summary>
    private Transform GetHoldPointFor(IGrabbable grabbable)
    {
        if (grabbable is ICustomHoldSettings customHold && customHold.UseAlternateHoldPoint && alternateHoldPoint != null)
            return alternateHoldPoint;

        return holdPoint;
    }

    /// <summary>
    /// Multiplicador de escala de hold efectivo para este grabbable: el
    /// override de ICustomHoldSettings si lo provee; si no, el genérico.
    /// </summary>
    private float GetHoldScaleMultiplierFor(IGrabbable grabbable)
    {
        if (grabbable is ICustomHoldSettings customHold && customHold.HoldScaleMultiplierOverride.HasValue)
            return customHold.HoldScaleMultiplierOverride.Value;

        return holdScaleMultiplier;
    }

    /// <summary>
    /// Fuerza el agarre de un IGrabbable desde un sistema externo, sin raycast.
    /// Usado por ApallimayEnemy cuando el jugador no lo agarró a tiempo y el
    /// enemigo se inserta solo en el hold point.
    /// No consume magia mientras el Apallimay está en hold forzado — el enemigo
    /// controla ese comportamiento desde su propio estado.
    /// </summary>
    public void ForceGrab(IGrabbable grabbable)
    {
        if (grabbable == null || grabbable.IsGrabbed)
            return;

        // Si ya hay un objeto en hold, soltarlo primero
        if (isHolding)
            DropObject();

        holdWithoutMagicDrain = true;
        GrabObject(grabbable);
    }

    // ─── Hold (mantener objeto) ──────────────────────────────────

    private void UpdateHold()
    {
        if (!isHolding || currentGrabbable == null)
            return;

        // Solo drenar magia si no estamos en un hold forzado sin drain (ej: Apallimay)
        if (!holdWithoutMagicDrain)
        {
            bool hasMagic = magicSystem.TryDrain(holdMagicDrainRate);
            if (!hasMagic)
            {
                // Se maneja en HandleMagicDepleted
                return;
            }
        }

        Transform objectTransform = currentGrabbable.Transform;
        Rigidbody objectRb = currentGrabbable.Rigidbody;

        // Calcular posición lerpeada hacia el hold point (activeHoldPoint: el
        // alternativo si corresponde, si no el genérico -- resuelto una vez al agarrar).
        // [Cambio] Antes usaba siempre holdPoint genérico:
        // Vector3 targetPosition = isLerpingToHold
        //     ? Vector3.Lerp(objectTransform.position, holdPoint.position, positionLerpSpeed * Time.deltaTime)
        //     : holdPoint.position;
        Vector3 targetPosition = isLerpingToHold
            ? Vector3.Lerp(objectTransform.position, activeHoldPoint.position, positionLerpSpeed * Time.deltaTime)
            : activeHoldPoint.position;

        // Usar MovePosition para Rigidbody kinematic para evitar conflictos de física
        // que producen vibración al asignar transform.position directamente
        if (objectRb != null && objectRb.isKinematic)
            objectRb.MovePosition(targetPosition);
        else
            objectTransform.position = targetPosition;

        // Lerpear escala hacia la escala de hold
        objectTransform.localScale = Vector3.Lerp(
            objectTransform.localScale,
            targetHoldScale,
            scaleLerpSpeed * Time.deltaTime
        );

        // Verificar si el lerp de posición al hold está "completo"
        // float distanceToHold = Vector3.Distance(objectTransform.position, holdPoint.position); // [Cambio] ver nota arriba
        float distanceToHold = Vector3.Distance(objectTransform.position, activeHoldPoint.position);
        if (isLerpingToHold && distanceToHold < 0.05f)
            isLerpingToHold = false;
    }

    // ─── Lanzar ──────────────────────────────────────────────────

    private void ThrowObject()
    {
        if (currentGrabbable == null)
            return;

        // Calcular dirección de lanzamiento desde la cámara
        Vector3 direction = GetAimDirection();

        // Iniciar lerp de escala de vuelta al tamaño original mientras se lanza
        StartReleaseLerp(currentGrabbable, true, direction, throwForce);

        magicSystem.StopDrain();
        playerMotor.ClearMovementPenalty();

        OnObjectThrown?.Invoke();

        currentGrabbable = null;
        isHolding = false;
        isLerpingToHold = false;
        holdWithoutMagicDrain = false;
    }

    // ─── Soltar (sin lanzar) ─────────────────────────────────────

    private void DropObject()
    {
        if (currentGrabbable == null)
            return;

        // Iniciar lerp de escala de vuelta al tamaño original, sin fuerza
        StartReleaseLerp(currentGrabbable, false, Vector3.zero, 0f);

        magicSystem.StopDrain();
        playerMotor.ClearMovementPenalty();

        OnObjectDropped?.Invoke();

        currentGrabbable = null;
        isHolding = false;
        isLerpingToHold = false;
        holdWithoutMagicDrain = false;
    }

    // ─── Lerp de escala al soltar/lanzar ─────────────────────────

    private void StartReleaseLerp(IGrabbable grabbable, bool thrown, Vector3 direction, float force)
    {
        releasingObject = grabbable;
        releaseOriginalScale = grabbable.OriginalScale;
        isLerpingRelease = true;
        releaseLerpProgress = 0f;

        // Notificar al objeto según si fue lanzado o soltado
        if (thrown)
        {
            grabbable.OnThrow(direction, force);
        }
        else
        {
            grabbable.OnDrop();
        }
    }

    private void UpdateReleaseLerp()
    {
        if (!isLerpingRelease || releasingObject == null)
            return;

        releaseLerpProgress += scaleLerpSpeed * Time.deltaTime;

        Transform objectTransform = releasingObject.Transform;
        objectTransform.localScale = Vector3.Lerp(
            objectTransform.localScale,
            releaseOriginalScale,
            releaseLerpProgress
        );

        // Verificar si el lerp terminó
        float scaleDistance = Vector3.Distance(objectTransform.localScale, releaseOriginalScale);
        if (scaleDistance < 0.01f)
        {
            objectTransform.localScale = releaseOriginalScale;
            isLerpingRelease = false;
            releasingObject = null;
        }
    }

    // ─── Dirección de apuntado ───────────────────────────────────

    /// <summary>
    /// Calcula la dirección de apuntado desde la cámara hacia donde está el crosshair.
    /// Usa un raycast para determinar el punto objetivo en el mundo.
    /// </summary>
    private Vector3 GetAimDirection()
    {
        if (cameraTransform == null)
            return transform.forward;

        Ray ray = new(cameraTransform.position, cameraTransform.forward);

        // Usar activeHoldPoint (el que esté vigente para el objeto actual);
        // fallback a holdPoint genérico por seguridad si por algún motivo no se resolvió.
        // [Cambio] Antes usaba siempre holdPoint.position directo en las dos
        // líneas de abajo (ver "originPoint" en su lugar).
        Transform originPoint = activeHoldPoint != null ? activeHoldPoint : holdPoint;

        // Si el raycast golpea algo, apuntar hacia ese punto
        if (Physics.Raycast(ray, out RaycastHit hit, 100f, ~0, QueryTriggerInteraction.Ignore))
        {
            // Vector3 direction = (hit.point - holdPoint.position).normalized; // [Cambio] ver nota arriba
            Vector3 direction = (hit.point - originPoint.position).normalized;
            return direction;
        }

        // Si no golpea nada, apuntar hacia adelante de la cámara a distancia lejana
        Vector3 farPoint = cameraTransform.position + cameraTransform.forward * 100f;
        // return (farPoint - holdPoint.position).normalized; // [Cambio] ver nota arriba
        return (farPoint - originPoint.position).normalized;
    }

    // ─── Handlers de eventos ─────────────────────────────────────

    /// <summary>
    /// Reacciona al cambio del flag de aiming.
    /// Al desactivar aiming, el objeto en hold NO se suelta — sigue flotando
    /// y drenando magia (si aplica) hasta ser lanzado o hasta quedarse sin magia.
    /// Solo controla la visibilidad del crosshair.
    /// </summary>
    private void HandleAimingChanged(bool aiming)
    {
        // Mostrar/ocultar crosshair según el modo apuntado
        if (crosshairUI != null)
            crosshairUI.SetActive(aiming);
    }

    private void HandleMagicDepleted()
    {
        if (!isHolding)
            return;

        // Se quedó sin magia mientras sostenía un objeto, soltarlo
        DropObject();
    }
}