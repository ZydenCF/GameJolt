using System;
using UnityEngine;

/// <summary>
/// Estructura que encapsula toda la información relevante de un ataque.
/// Usamos struct para evitar allocations en el heap.
/// </summary>
public struct DamageInfo
{
    /// <summary>Cantidad de daño a aplicar.</summary>
    public int Amount;

    /// <summary>Dirección del impacto (normalizada). Usada para knockback.</summary>
    public Vector3 HitDirection;

    /// <summary>Fuerza del knockback a aplicar.</summary>
    public float KnockbackForce;

    /// <summary>Indica si se debe aplicar knockback.</summary>
    public bool ApplyKnockback;

    /// <summary>GameObject que causó el daño. Puede ser null (ej: caer al vacío).</summary>
    public GameObject Source;

    /// <summary>
    /// Constructor completo con todas las opciones.
    /// </summary>
    public DamageInfo(int amount, Vector3 hitDirection, float knockbackForce = 0f, bool applyKnockback = false, GameObject source = null)
    {
        Amount = amount;
        HitDirection = hitDirection.sqrMagnitude > 0.01f ? hitDirection.normalized : Vector3.zero;
        KnockbackForce = knockbackForce;
        ApplyKnockback = applyKnockback;
        Source = source;
    }

    /// <summary>
    /// Constructor simplificado para daño sin dirección ni knockback (ej: veneno, caída al vacío).
    /// </summary>
    public DamageInfo(int amount)
    {
        Amount = amount;
        HitDirection = Vector3.zero;
        KnockbackForce = 0f;
        ApplyKnockback = false;
        Source = null;
    }
}