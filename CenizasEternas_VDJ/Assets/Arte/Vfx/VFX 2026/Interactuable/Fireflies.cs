using UnityEngine;

public class Fireflies : MonoBehaviour
{
    [Header("Configuración de Referencias")]
    // Aquí es donde arrastras el objeto con el Trigger al Inspector
    [SerializeField] private Collider zonaActivacion;
    [SerializeField] private ParticleSystem particulas;

    [Header("Configuración de Gravedad")]
    [SerializeField] private float gravedadActivada = -0.1f;
    [SerializeField] private float gravedadOriginal = 0f;

    private bool playerEnArea = false;
    private bool estadoGravedad = false;

    void Update()
    {
        if (playerEnArea && Input.GetKeyDown(KeyCode.E))
        {
            CambiarGravedad();
        }
    }

    private void CambiarGravedad()
    {
        if (particulas == null) return;

        var main = particulas.main;
        estadoGravedad = !estadoGravedad;
        main.gravityModifier = estadoGravedad ? gravedadActivada : gravedadOriginal;
    }

    // Usamos el colider asignado para verificar la entrada/salida
    private void OnTriggerEnter(Collider other)
    {
        // Verifica si quien entró es el Player y si es nuestra zona definida
        if (other.CompareTag("Player"))
        {
            playerEnArea = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerEnArea = false;
        }
    }
}
