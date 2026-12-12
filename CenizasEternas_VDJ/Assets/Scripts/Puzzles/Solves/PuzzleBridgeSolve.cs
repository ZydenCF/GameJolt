using UnityEngine;

public class PuzzleBridgeSolve : MonoBehaviour, IPuzzleSolve
{
    [SerializeField] private Collider[] collidersToEnabled;
    [SerializeField] private Animator animControllers;

    public void Execute()
    {
        if (collidersToEnabled == null || collidersToEnabled.Length == 0)
        {
            Debug.LogError($"[{name}] PuzzleBridgeSolve: 'collidersToEnabled' no asignado o vacío.", this);
            return;
        }
        if (animControllers == null)
        {
            Debug.LogError($"[{name}] PuzzleBridgeSolve: 'animControllers' no asignado.", this);
            return;
        }
        foreach (var col in collidersToEnabled)
        {
            if (col != null)
            {
                col.enabled = true;
            }
        }
        animControllers.SetTrigger("Solve");
    }
}
