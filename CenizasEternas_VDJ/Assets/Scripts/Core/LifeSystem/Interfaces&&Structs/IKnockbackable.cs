using UnityEngine;

/// <summary>
/// Interfaz para entidades que pueden recibir knockback.
/// Separada de IDamageable porque no todo lo que recibe daño tiene knockback.
/// </summary>
public interface IKnockbackable
{
    /// <summary>
    /// Aplica una fuerza de knockback a la entidad.
    /// </summary>
    /// <param name="direction">Dirección del knockback (normalizada).</param>
    /// <param name="force">Fuerza del knockback.</param>
    void ApplyKnockback(Vector3 direction, float force);
}