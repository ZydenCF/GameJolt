using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gestiona la interacción del jugador con objetos IInteractable.
/// Selecciona el mejor candidato por distancia + alineación con cámara.
/// Se suscribe a InputManager.OnInteractPressed y bloquea la interacción
/// durante estados bloqueantes del PlayerController.
/// 
/// SETUP: Colocar en el mismo GameObject que PlayerController.
/// La UI de prompt es opcional (se asigna en el inspector).
/// </summary>
[DisallowMultipleComponent]
public class PlayerInteractor : MonoBehaviour
{
    // ─── Configuración ────────────────────────────────────────────

    [Header("Selección")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private bool prioritizeByView = true;
    [SerializeField, Range(0f, 2f)] private float facingWeight = 0.75f;
    [SerializeField] private float maxScoreDistance = 3.5f;

    [Header("UI (opcional)")]
    [SerializeField] private InteractionPromptUI promptUI;

    // ─── Estado interno ───────────────────────────────────────────

    private readonly HashSet<IInteractable> _inRange = new();
    private IInteractable _currentTarget;
    private bool _isDirty;

    private InputManager inputManager;
    private PlayerController playerController;

    // ─── Inicialización ───────────────────────────────────────────

    private void Awake()
    {
        playerController = GetComponent<PlayerController>();

        if (playerCamera == null)
            playerCamera = Camera.main;
    }

    private void OnEnable()
    {
        inputManager = InputManager.Instance;

        if (inputManager != null)
            inputManager.OnInteractPressed += HandleInteractPressed;
    }

    private void OnDisable()
    {
        if (inputManager != null)
            inputManager.OnInteractPressed -= HandleInteractPressed;

        // Limpiar estado al desactivar (cambio de escena, respawn, etc.)
        _inRange.Clear();
        _currentTarget = null;
        _isDirty = false;

        if (promptUI != null)
            promptUI.Hide();
    }

    // ─── Update ───────────────────────────────────────────────────

    private void LateUpdate()
    {
        // Limpiar interactuables destruidos
        CleanDestroyedInteractables();

        // Recalcular si hay cambios o si la vista prioriza (la cámara puede girar)
        if (_inRange.Count > 0 && (_isDirty || prioritizeByView))
        {
            RecomputeCurrentTarget();
            _isDirty = false;
        }

        UpdateUI();
    }

    // ─── API pública (llamada por InteractZone) ───────────────────

    public void RegisterInteractable(IInteractable interactable)
    {
        if (interactable == null) return;

        if (_inRange.Add(interactable))
            _isDirty = true;
    }

    public void UnregisterInteractable(IInteractable interactable)
    {
        if (interactable == null) return;

        if (_inRange.Remove(interactable))
        {
            if (_currentTarget == interactable)
                _currentTarget = null;

            _isDirty = true;
        }
    }

    // ─── Input ────────────────────────────────────────────────────

    private void HandleInteractPressed()
    {
        if (_currentTarget == null) return;

        // No interactuar durante estados bloqueantes (dash, ataque, knockback, muerte)
        if (playerController != null && playerController.IsInBlockingState)
            return;

        if (_currentTarget.CanInteract(this))
            _currentTarget.Interact(this);
    }

    // ─── Selección de mejor candidato ─────────────────────────────

    private void RecomputeCurrentTarget()
    {
        IInteractable best = null;
        float bestScore = float.NegativeInfinity;

        foreach (IInteractable it in _inRange)
        {
            if (it is not Component comp || comp == null) continue;
            if (!it.CanInteract(this)) continue;

            float score = ComputeScore(comp.transform.position);
            if (score > bestScore)
            {
                bestScore = score;
                best = it;
            }
        }

        _currentTarget = best;
    }

    private float ComputeScore(Vector3 targetPos)
    {
        // Distancia (normalizada inversa: más cerca = mayor score)
        float dist = Vector3.Distance(transform.position, targetPos);
        float distScore = 1f - Mathf.Clamp01(dist / Mathf.Max(0.001f, maxScoreDistance));

        // Alineación con la dirección de la cámara
        float faceScore = 0f;
        if (prioritizeByView && playerCamera != null)
        {
            Vector3 camFwd = playerCamera.transform.forward;
            Vector3 dir = (targetPos - playerCamera.transform.position).normalized;
            faceScore = Mathf.Clamp01(Vector3.Dot(camFwd, dir));
        }

        return distScore + faceScore * facingWeight;
    }

    // ─── Limpieza de referencias destruidas ───────────────────────

    /// <summary>
    /// Elimina interactuables cuyo GameObject fue destruido.
    /// Evita NullReferenceException en el HashSet.
    /// </summary>
    private void CleanDestroyedInteractables()
    {
        if (_inRange.Count == 0) return;

        // RemoveWhere evita allocations de una lista temporal
        int removed = _inRange.RemoveWhere(it => it is not Component comp || comp == null);

        if (removed > 0)
        {
            _isDirty = true;

            // Verificar si el target actual fue destruido
            if (_currentTarget is not Component targetComp || targetComp == null)
                _currentTarget = null;
        }
    }

    // ─── UI ───────────────────────────────────────────────────────

    private void UpdateUI()
    {
        if (promptUI == null) return;

        if (_currentTarget != null && _currentTarget.CanInteract(this))
            promptUI.Show(_currentTarget.Prompt);
        else
            promptUI.Hide();
    }
}
