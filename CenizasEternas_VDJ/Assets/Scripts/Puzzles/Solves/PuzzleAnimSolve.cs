using UnityEngine;

public class PuzzleAnimSolve : MonoBehaviour, IPuzzleSolve
{
    [SerializeField] private Collider objectColl;
    [SerializeField] private Animator animController;

    [Header("Audio (Opcional)")]
    [Tooltip("Emisor de sonido del objeto. Si se asigna junto con 'solveEvent', se reproduce el SFX al resolver el puzzle.")]
    [SerializeField] private SFXEmitter sfxEmitter;
    [Tooltip("Evento de audio que suena al completar el puzzle.")]
    [SerializeField] private AudioEventSO solveEvent;

    public void Execute()
    {
        if (objectColl == null)
        {
            Debug.LogError($"[{name}] PuzzleAnimSolve: 'objectColl' no asignado.", this);
            return;
        }
        if (animController == null)
        {
            Debug.LogError($"[{name}] PuzzleAnimSolve: 'animController' no asignado.", this);
            return;
        }

        if (objectColl != null)
        {
            objectColl.enabled = false;
        }

        animController.SetTrigger("Solve");

        if (sfxEmitter != null && solveEvent != null)
        {
            sfxEmitter.Play(solveEvent);
        }
    }

}
