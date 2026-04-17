// Package.cs
// Collectible data package that agents compete for
using UnityEngine;

/// <summary>
/// Collectible package that agents race to collect.
/// Rotates and glows for visual appeal.
/// </summary>
public class Package : MonoBehaviour
{
    [Header("=== SETTINGS ===")]
    [Tooltip("Collection radius")]
    public float collectionRadius = 0.8f;

    [Tooltip("Rotation speed (degrees/sec)")]
    public float rotationSpeed = 90f;

    [Tooltip("Bob up/down animation")]
    public float bobHeight = 0.3f;
    public float bobSpeed = 2f;

    [Header("=== VISUAL ===")]
    public Color packageColor = Color.cyan;

    // Public properties
    public Vector3 Position => transform.position;
    public bool IsCollected { get; private set; }
    public DynamicGridController.GridStage SpawnedAtStage { get; set; }

    // Internal
    private float bobOffset;
    private Vector3 basePosition;
    private Renderer rend;
    private Light glowLight;

    void Start()
    {
        basePosition = transform.position;
        bobOffset = Random.Range(0f, Mathf.PI * 2f);  // Random start phase

        SetupVisuals();
    }

    void SetupVisuals()
    {
        // Get or create renderer
        rend = GetComponent<Renderer>();
        if (rend == null)
        {
            var meshFilter = gameObject.AddComponent<MeshFilter>();
            meshFilter.mesh = CreateCubeMesh();
            rend = gameObject.AddComponent<MeshRenderer>();
        }

        // Set material
        rend.material = new Material(Shader.Find("Standard"));
        rend.material.color = packageColor;
        rend.material.SetFloat("_Metallic", 0.5f);
        rend.material.SetFloat("_Glossiness", 0.8f);
        rend.material.EnableKeyword("_EMISSION");
        rend.material.SetColor("_EmissionColor", packageColor * 0.5f);

        // Add glow light
        glowLight = gameObject.AddComponent<Light>();
        glowLight.type = LightType.Point;
        glowLight.color = packageColor;
        glowLight.intensity = 2f;
        glowLight.range = 3f;
    }

    Mesh CreateCubeMesh()
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Mesh mesh = cube.GetComponent<MeshFilter>().sharedMesh;
        Destroy(cube);
        return mesh;
    }

    void Update()
    {
        if (IsCollected) return;

        // Rotation animation
        transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime);

        // Bob up/down animation
        float bob = Mathf.Sin(Time.time * bobSpeed + bobOffset) * bobHeight;
        transform.position = basePosition + Vector3.up * bob;

        // Pulse glow light
        if (glowLight != null)
        {
            glowLight.intensity = 2f + Mathf.Sin(Time.time * 3f) * 0.5f;
        }
    }

    /// <summary>
    /// Check if agent is close enough to collect
    /// </summary>
    public bool CanBeCollectedBy(Vector3 agentPosition)
    {
        if (IsCollected) return false;
        return Vector3.Distance(agentPosition, transform.position) < collectionRadius;
    }

    /// <summary>
    /// Collect this package (called by agent or manager)
    /// </summary>
    public void Collect()
    {
        if (IsCollected) return;

        IsCollected = true;

        // Visual feedback
        if (rend != null)
        {
            rend.enabled = false;
        }
        if (glowLight != null)
        {
            glowLight.enabled = false;
        }

        // Play collection effect (optional)
        PlayCollectionEffect();

        // Schedule destruction
        Destroy(gameObject, 0.5f);
    }

    void PlayCollectionEffect()
    {
        // Simple particle burst
        GameObject effect = new GameObject("CollectEffect");
        effect.transform.position = transform.position;

        ParticleSystem ps = effect.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startColor = packageColor;
        main.startLifetime = 0.5f;
        main.startSpeed = 5f;
        main.maxParticles = 20;

        var emission = ps.emission;
        emission.rateOverTime = 0;
        ps.Emit(20);

        Destroy(effect, 1f);
    }

    void OnDrawGizmos()
    {
        if (!IsCollected)
        {
            Gizmos.color = packageColor;
            Gizmos.DrawWireSphere(transform.position, collectionRadius);
        }
    }
}