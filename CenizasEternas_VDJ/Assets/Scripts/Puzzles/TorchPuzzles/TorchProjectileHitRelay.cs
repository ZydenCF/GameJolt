using System;
using UnityEngine;

/// <summary>
/// Script mínimo de relay para el child trigger del TorchProjectile.
/// Detecta colisiones con antorchas y con geometría, y notifica al padre.
/// Patrón idéntico a FlameArmTrigger: el child no tiene lógica, solo redirige.
///
/// SETUP:
/// - Colocar en un child del TorchProjectile que tenga SphereCollider marcado como trigger.
/// - El child NO debe estar en la layer TelekinesisGrabbable (esa es para el otro child).
/// - TorchProjectile se suscribe a los eventos en OnEnable.
/// </summary>
[RequireComponent(typeof(Collider))]
public class TorchProjectileHitRelay : MonoBehaviour
{
    /// <summary>Se dispara al entrar en contacto con cualquier collider.</summary>
    public event Action<Collider> OnHitDetected;

    private void Awake()
    {
        // Forzar que el collider sea trigger para no bloquear física
        Collider col = GetComponent<Collider>();
        col.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        OnHitDetected?.Invoke(other);
    }
}