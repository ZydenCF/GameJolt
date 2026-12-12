using UnityEngine;

public class PlayerJumpsVFX : MonoBehaviour
{
    [SerializeField] private ParticleSystem[] groundJump;
    [SerializeField] private ParticleSystem[] airJump;

    [SerializeField] private GameObject dustTrail;

    private PlayerMotor motor;

    private void Awake()
    {
        motor = GetComponent<PlayerMotor>();
        if (motor.IsGrounded == true)
        {
            dustTrail.SetActive(true);
        }
        else
        {
            dustTrail.SetActive(false);
        }
    }

    private void OnEnable()
    {
        motor.OnJumped += HandleGroundJump;
        motor.OnDoubleJumped += HandleAirJump;
    }

    private void OnDisable()
    {
        motor.OnJumped -= HandleGroundJump;
        motor.OnDoubleJumped -= HandleAirJump;
    }

    private void Update()
    {
        if (motor.IsGrounded == true)
        {
            dustTrail.SetActive(true);
        }
        else
        {
            dustTrail.SetActive(false); 
        }
    }

    private void HandleGroundJump()
    {
        for (int i = 0; i < groundJump.Length; i++)
        {
            groundJump[i].Play();
        }
    }

    private void HandleAirJump() 
    {
        for (int i = 0; i < airJump.Length; i++)
        {
            airJump[i].Play();
        }
    }

}

