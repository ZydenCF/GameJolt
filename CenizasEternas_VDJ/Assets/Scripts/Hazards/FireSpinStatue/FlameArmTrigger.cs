using System;
using UnityEngine;

/// <summary>
/// Delegado de trigger para los brazos de llamas de FireSpinStatue.
/// Se coloca en cada brazo hijo que tiene un BoxCollider (trigger).
/// Notifica al padre cuando un collider entra al trigger.
/// 
/// SETUP:
/// - Colocar en cada GameObject hijo que actúa como brazo de llama.
/// - El hijo debe tener un BoxCollider marcado como trigger.
/// - FireSpinStatue se suscribe automáticamente a OnPlayerEntered.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class FlameArmTrigger : MonoBehaviour
{
    /// <summary>Se dispara cuando un collider con tag "Player" entra al trigger.</summary>
    public event Action<Collider> OnPlayerEntered;

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        OnPlayerEntered?.Invoke(other);
    }
}