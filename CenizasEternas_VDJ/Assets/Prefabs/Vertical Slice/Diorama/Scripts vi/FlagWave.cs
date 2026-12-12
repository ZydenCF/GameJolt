using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class FlagWave : MonoBehaviour
{
    [Header("Tamaño de la bandera")]
    public int widthSegments = 20;
    public int heightSegments = 10;
    public float flagWidth = 2f;
    public float flagHeight = 1.2f;

    [Header("Viento")]
    public float waveSpeed = 2f;
    public float waveStrength = 0.15f;
    public float waveFrequency = 2f;
    public Vector2 windDirection = new Vector2(1f, 0.3f);

    private Mesh mesh;
    private Vector3[] originalVertices;
    private Vector3[] displacedVertices;

    void Start()
    {
        mesh = GenerateFlagMesh();
        GetComponent<MeshFilter>().mesh = mesh;

        originalVertices = mesh.vertices;
        displacedVertices = new Vector3[originalVertices.Length];
    }

    void Update()
    {
        AnimateFlag();
    }

    Mesh GenerateFlagMesh()
    {
        Mesh m = new Mesh();

        int cols = widthSegments + 1;
        int rows = heightSegments + 1;
        Vector3[] verts = new Vector3[cols * rows];
        Vector2[] uvs = new Vector2[verts.Length];
        int[] tris = new int[widthSegments * heightSegments * 6];

        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < cols; x++)
            {
                float u = (float)x / widthSegments;
                float v = (float)y / heightSegments;
                verts[y * cols + x] = new Vector3(u * flagWidth, v * flagHeight, 0);
                uvs[y * cols + x] = new Vector2(u, v);
            }
        }

        int t = 0;
        for (int y = 0; y < heightSegments; y++)
        {
            for (int x = 0; x < widthSegments; x++)
            {
                int i = y * cols + x;
                tris[t++] = i;
                tris[t++] = i + cols;
                tris[t++] = i + 1;
                tris[t++] = i + 1;
                tris[t++] = i + cols;
                tris[t++] = i + cols + 1;
            }
        }

        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        return m;
    }

    void AnimateFlag()
    {
        float time = Time.time;

        for (int i = 0; i < originalVertices.Length; i++)
        {
            Vector3 v = originalVertices[i];

            // El lado izquierdo (u=0) queda fijo — es donde va el mástil
            float anchorFactor = v.x / flagWidth;

            float wave = Mathf.Sin(
                v.x * waveFrequency * windDirection.x
                + v.y * waveFrequency * windDirection.y
                + time * waveSpeed
            );

            // Amplitud crece hacia el extremo libre
            float amplitude = wave * waveStrength * anchorFactor;
            // Segunda onda para más naturalidad
            float wave2 = Mathf.Sin(
                v.x * waveFrequency * 1.7f + time * waveSpeed * 1.3f
            ) * waveStrength * 0.4f * anchorFactor;

            displacedVertices[i] = new Vector3(v.x, v.y, amplitude + wave2);
        }

        mesh.vertices = displacedVertices;
        mesh.RecalculateNormals();
    }
}