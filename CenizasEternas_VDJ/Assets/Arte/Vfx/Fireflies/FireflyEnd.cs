using UnityEngine;

public class FireflyEnd : MonoBehaviour
{
    
    public ParticleSystem particleSystemObject;   
    public GameObject forceField;                 

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            RemoveEffects();
        }
    }

    private void RemoveEffects()
    {
        
        if (particleSystemObject != null)
        {
            
            var emission = particleSystemObject.emission;
            emission.enabled = false;

            
            float life = particleSystemObject.main.startLifetime.constantMax;

            
            Destroy(particleSystemObject.gameObject, life);
        }

        
        if (forceField != null)
        {
            Destroy(forceField.gameObject);
        }
    }
}