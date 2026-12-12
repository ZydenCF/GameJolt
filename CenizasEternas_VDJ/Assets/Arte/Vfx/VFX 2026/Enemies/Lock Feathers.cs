using UnityEngine;

public class LockFeathers : MonoBehaviour
{
    public Transform target;
    public float moveSpeed = 5f;
    public float rotationSpeed = 10f;

    private Vector3 capturedPosition;

    void Start()
    {
        if (target != null)
        {
            capturedPosition = target.position;
        }
    }

    void Update()
    {
        Vector3 direction = capturedPosition - transform.position;

        transform.position = Vector3.Lerp(
            transform.position,
            capturedPosition,
            moveSpeed * Time.deltaTime
        );

        direction.y = 0f;

        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            );
        }
    }
}
