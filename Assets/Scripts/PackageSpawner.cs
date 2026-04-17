// PackageSpawner.cs
// Spawns packages on both grids simultaneously
using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Spawns collectible packages on both grids at the same positions.
/// Ensures fair competition between Classic and Adaptive teams.
/// </summary>
public class PackageSpawner : MonoBehaviour
{
    [Header("=== REFERENCES ===")]
    public DynamicGridController leftGrid;
    public DynamicGridController rightGrid;
    public GameObject packagePrefab;

    [Header("=== SPAWN SETTINGS ===")]
    [Tooltip("Total packages to spawn over entire race")]
    public int totalPackages = 50;

    [Tooltip("Initial packages to spawn at start")]
    public int initialPackages = 10;

    [Tooltip("Minimum distance from agents (grid cells)")]
    public int minDistanceFromAgents = 5;

    [Tooltip("Spawn interval (seconds)")]
    public float spawnInterval = 3f;

    [Header("=== VISUAL ===")]
    public Color leftPackageColor = new Color(0.2f, 1f, 0.2f);   // Green
    public Color rightPackageColor = new Color(1f, 1f, 0.2f);    // Yellow

    // Public stats
    public int LeftPackagesCollected { get; set; }
    public int RightPackagesCollected { get; set; }
    public int PackagesSpawned { get; private set; }

    // Internal
    private List<Package> leftPackages = new List<Package>();
    private List<Package> rightPackages = new List<Package>();
    private float spawnTimer = 0f;
    private List<Transform> leftAgents = new List<Transform>();
    private List<Transform> rightAgents = new List<Transform>();

    void Start()
    {
        // Find agent references
        FindAgents();

        // Spawn initial packages
        for (int i = 0; i < initialPackages; i++)
        {
            SpawnPackagePair();
        }
    }

    void Update()
    {
        // Clean up collected packages
        leftPackages.RemoveAll(p => p == null || p.IsCollected);
        rightPackages.RemoveAll(p => p == null || p.IsCollected);

        // Spawn new packages periodically
        if (PackagesSpawned < totalPackages)
        {
            spawnTimer += Time.deltaTime;
            if (spawnTimer >= spawnInterval)
            {
                spawnTimer = 0f;
                SpawnPackagePair();
            }
        }
    }

    void FindAgents()
    {
        // Find all agents on left side
        var leftTeam = GameObject.Find("LeftTeam");
        if (leftTeam != null)
        {
            foreach (Transform child in leftTeam.transform)
            {
                leftAgents.Add(child);
            }
        }

        // Find all agents on right side
        var rightTeam = GameObject.Find("RightTeam");
        if (rightTeam != null)
        {
            foreach (Transform child in rightTeam.transform)
            {
                rightAgents.Add(child);
            }
        }

        Debug.Log($"PackageSpawner: Found {leftAgents.Count} left agents, {rightAgents.Count} right agents");
    }

    /// <summary>
    /// Spawn a package on both grids at the same relative position
    /// </summary>
    void SpawnPackagePair()
    {
        if (leftGrid == null || rightGrid == null)
        {
            Debug.LogError("PackageSpawner: Grid references missing!");
            return;
        }

        // Find valid spawn position (same relative position on both grids)
        Vector2Int gridPos = FindValidSpawnPosition();

        if (gridPos.x < 0)
        {
            Debug.LogWarning("PackageSpawner: Could not find valid spawn position");
            return;
        }

        // Spawn on left grid
        Vector3 leftWorldPos = leftGrid.GridToWorld(gridPos) + Vector3.up * 1f;
        Package leftPackage = SpawnPackage(leftWorldPos, leftPackageColor);
        leftPackages.Add(leftPackage);

        // Spawn on right grid (same relative position)
        Vector3 rightWorldPos = rightGrid.GridToWorld(gridPos) + Vector3.up * 1f;
        Package rightPackage = SpawnPackage(rightWorldPos, rightPackageColor);
        rightPackages.Add(rightPackage);

        PackagesSpawned++;

        Debug.Log($"Spawned package pair #{PackagesSpawned} at grid position {gridPos}");
    }

    Package SpawnPackage(Vector3 position, Color color)
    {
        GameObject packageObj;

        if (packagePrefab != null)
        {
            packageObj = Instantiate(packagePrefab, position, Quaternion.identity);
        }
        else
        {
            // Create default package cube
            packageObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            packageObj.transform.position = position;
            packageObj.transform.localScale = Vector3.one * 0.6f;
        }

        packageObj.name = $"Package_{PackagesSpawned}";

        // Add Package component if not present
        Package package = packageObj.GetComponent<Package>();
        if (package == null)
        {
            package = packageObj.AddComponent<Package>();
        }

        package.packageColor = color;
        package.SpawnedAtStage = (DynamicGridController.GridStage)leftGrid.CurrentStage;

        return package;
    }

    Vector2Int FindValidSpawnPosition()
    {
        int attempts = 0;
        int maxAttempts = 50;

        while (attempts < maxAttempts)
        {
            attempts++;

            // Random position in grid
            int x = Random.Range(2, leftGrid.width - 2);
            int y = Random.Range(2, leftGrid.height - 2);
            Vector2Int pos = new Vector2Int(x, y);

            // Check if walkable on both grids
            if (!leftGrid.IsWalkable(pos) || !rightGrid.IsWalkable(pos))
                continue;

            // Check distance from all agents
            if (!IsValidDistance(pos, leftGrid, leftAgents))
                continue;

            if (!IsValidDistance(pos, rightGrid, rightAgents))
                continue;

            // Check not too close to existing packages
            if (IsTooCloseToPackages(pos))
                continue;

            return pos;
        }

        return new Vector2Int(-1, -1);
    }

    bool IsValidDistance(Vector2Int gridPos, DynamicGridController grid, List<Transform> agents)
    {
        Vector3 worldPos = grid.GridToWorld(gridPos);

        foreach (var agent in agents)
        {
            if (agent == null) continue;

            float dist = Vector3.Distance(agent.position, worldPos);
            if (dist < minDistanceFromAgents)
                return false;
        }

        return true;
    }

    bool IsTooCloseToPackages(Vector2Int gridPos)
    {
        float minDist = 3f;

        foreach (var package in leftPackages)
        {
            if (package == null || package.IsCollected) continue;

            Vector2Int packageGridPos = leftGrid.WorldToGrid(package.Position);
            float dist = Vector2Int.Distance(gridPos, packageGridPos);

            if (dist < minDist)
                return true;
        }

        return false;
    }

    // === PUBLIC API ===

    public int GetTotalPackagesRemaining()
    {
        return totalPackages - LeftPackagesCollected - RightPackagesCollected;
    }

    public Package GetNearestPackage(Vector3 position, bool isLeftSide)
    {
        List<Package> packages = isLeftSide ? leftPackages : rightPackages;

        Package nearest = null;
        float minDist = float.MaxValue;

        foreach (var package in packages)
        {
            if (package == null || package.IsCollected) continue;

            float dist = Vector3.Distance(position, package.Position);
            if (dist < minDist)
            {
                minDist = dist;
                nearest = package;
            }
        }

        return nearest;
    }

    public void ResetStats()
    {
        LeftPackagesCollected = 0;
        RightPackagesCollected = 0;
        PackagesSpawned = 0;

        // Clear existing packages
        foreach (var package in leftPackages)
        {
            if (package != null) Destroy(package.gameObject);
        }
        foreach (var package in rightPackages)
        {
            if (package != null) Destroy(package.gameObject);
        }

        leftPackages.Clear();
        rightPackages.Clear();
    }
}