using System;
using UnityEngine;

/// <summary>
/// Sistema de dash del jugador.
/// En suelo el dash se puede encadenar mientras haya magia, con un cooldown breve
/// entre dashes para evitar spam (groundDashCooldown).
/// En el aire solo se permite un dash por airborne phase; se resetea al aterrizar.
/// La dirección del dash es hacia donde se presiona movimiento,
/// o hacia el forward del jugador si no hay input.
/// </summary>
[RequireComponent(typeof(PlayerMotor))]
[RequireComponent(typeof(PlayerController))]
public class PlayerDash : MonoBehaviour
{
    [Header("Dash")]
    [Tooltip("Distancia total del dash.")]
    [SerializeField] private float dashDistance = 8f;

    [Tooltip("Duraci�n del dash en segundos.")]
    [SerializeField] private float dashDuration = 0.2f;

    [Tooltip("Costo de magia por dash.")]
    [SerializeField] private float dashMagicCost = 15f;

    [Tooltip("Cooldown entre dashes en SUELO. No aplica al dash aéreo (ese ya está limitado a 1 por salto).")]
    [SerializeField] private float groundDashCooldown = 0.35f;

    /// <summary>Se dispara al iniciar el dash.</summary>
    public event Action OnDashStarted;

    /// <summary>Se dispara al terminar el dash.</summary>
    public event Action OnDashFinished;

    private PlayerMotor motor;
    private PlayerController playerController;

    private bool isDashing;
    private float dashTimer;
    private Vector3 dashDirection;
    private float dashSpeed;

    // Solo se permite un dash mientras el jugador está en el aire.
    // Se resetea al aterrizar (PlayerController.HandleLanded llama ResetAirDash).
    private bool hasUsedAirDash;

    // Cooldown de dashes en suelo. No bloquea el dash aéreo (que se limita aparte).
    private float groundCooldownTimer;

    public Vector3 DashDirection => dashDirection;
    public float DashSpeed => dashSpeed;
    public bool IsDashing => isDashing;

    private void Awake()
    {
        motor = GetComponent<PlayerMotor>();
        playerController = GetComponent<PlayerController>();
        dashSpeed = dashDistance / dashDuration;
    }

    private void Update()
    {
        UpdateDash();
        UpdateGroundCooldown();
    }

    /// <summary>
    /// Intenta ejecutar un dash.
    /// En el aire: solo se permite uno por airborne phase (se resetea al aterrizar).
    /// En suelo: encadenable mientras haya magia y el cooldown haya terminado.
    /// </summary>
    public bool TryDash()
    {
        if (isDashing)
            return false;

        bool isAirborne = playerController.IsAirborne;

        if (isAirborne)
        {
            // En el aire ya se gastó el dash: bloquear hasta aterrizar
            if (hasUsedAirDash)
                return false;
        }
        else
        {
            // En suelo: respetar cooldown corto entre dashes
            if (groundCooldownTimer > 0f)
                return false;
        }

        if (!MagicSystem.Instance.TryConsume(dashMagicCost))
            return false;

        if (isAirborne)
            hasUsedAirDash = true;

        StartDash();
        return true;
    }

    /// <summary>
    /// Resetea el dash aéreo. Llamado por PlayerController al aterrizar.
    /// </summary>
    public void ResetAirDash()
    {
        hasUsedAirDash = false;
    }

    private void StartDash()
    {
        isDashing = true;
        dashTimer = dashDuration;

        // Direcci�n: hacia donde tiene presionado movimiento, o forward del jugador
        dashDirection = motor.GetMoveDirectionOrForward();

        // Rotar al jugador hacia la direcci�n del dash instant�neamente
        if (dashDirection.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.LookRotation(dashDirection);
        }

        // Cancelar velocidad actual para que el dash sea limpio
        motor.StopAllVelocity();

        OnDashStarted?.Invoke();
    }

    private void UpdateDash()
    {
        if (!isDashing)
            return;

        dashTimer -= Time.deltaTime;

        if (dashTimer <= 0f)
        {
            EndDash();
            return;
        }

        // Mover directamente durante el dash (sin gravedad ni input)
        Vector3 motion = dashSpeed * Time.deltaTime * dashDirection;
        motor.MoveDirectly(motion);
    }

    /// <summary>
    /// Cancela el dash manualmente. Usado por bounce platforms para terminar el dash
    /// pero preservar el momentum.
    /// </summary>
    public void CancelDash()
    {
        if (!isDashing)
            return;

        isDashing = false;
        groundCooldownTimer = groundDashCooldown;
        OnDashFinished?.Invoke();
    }

    private void EndDash()
    {
        isDashing = false;
        groundCooldownTimer = groundDashCooldown;
        OnDashFinished?.Invoke();
    }

    private void UpdateGroundCooldown()
    {
        if (groundCooldownTimer <= 0f)
            return;

        groundCooldownTimer -= Time.deltaTime;
    }
}