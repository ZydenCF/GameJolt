using UnityEngine;

/// <summary>
/// Interfaz para cualquier entidad que pueda recibir daño.
/// Permite que sistemas externos (ej: hitboxes, proyectiles) dañen entidades
/// sin conocer su implementación concreta.
/// </summary>
public interface IDamageable
{
    /// <summary>Indica si la entidad sigue viva.</summary>
    bool IsAlive { get; }

    /// <summary>Aplica daño a la entidad.</summary>
    void TakeDamage(DamageInfo damageInfo);
}