using UnityEngine;

public class FireflyStart : MonoBehaviour
{
    public ParticleSystem particleSystemObject;
    public GameObject forceField;
    public Material trailMaterial;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            ActivateEffects();
        }
    }

    private void ActivateEffects()
    {
        if (particleSystemObject != null)
        {
            var trails = particleSystemObject.trails;
            trails.enabled = true;

            
            if (trailMaterial != null)
            {
                var renderer = particleSystemObject.GetComponent<ParticleSystemRenderer>();
                if (renderer != null)
                {
                    renderer.trailMaterial = trailMaterial;
                }
            }
        }

        if (forceField != null)
        {
            forceField.SetActive(true);
        }
    }
}
