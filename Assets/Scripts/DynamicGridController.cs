// DynamicGridController.cs
// Manages evolving grid: Dense Maze → Opening Space → Open Arena
using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Dynamic grid that evolves over time from dense maze to open space.
/// Used for Algorithm Race demo.
/// </summary>
public class DynamicGridController : MonoBehaviour
{
    [Header("=== GRID SETTINGS ===")]
    [Tooltip("Grid dimensions")]
    public int width = 30;
    public int height = 30;

    [Header("=== EVOLUTION STAGES ===")]
    [Tooltip("Initial obstacle density (0.4 = dense maze)")]
    [Range(0f, 0.5f)]
    public float stage1Density = 0.4f;

    [Tooltip("Duration of each stage (seconds)")]
    public float stageDuration = 15f;

    [Header("=== VISUALIZATION ===")]
    public bool showGrid = true;
    public Material obstacleMaterial;
    public Material floorMaterial;

    [Header("=== SYNCHRONIZATION ===")]
    [Tooltip("Shared seed for synchronized generation (0 = random)")]
    public int sharedSeed = 12345;

    // Public grid access
    public bool[,] Grid { get; private set; }
    public int CurrentStage { get; private set; } = 1;

    // Internal
    private float stageTimer = 0f;
    private List<GameObject> obstacleObjects = new List<GameObject>();
    private List<Vector2Int> removableWalls = new List<Vector2Int>();
    private int seed;

    public enum GridStage
    {
        DenseMaze = 1,      // 40% obstacles
        OpeningSpace = 2,   // 20% obstacles
        OpenArena = 3       // 10% obstacles
    }

    void Start()
    {
        // Use shared seed if specified, otherwise random
        if (sharedSeed != 0)
        {
            seed = sharedSeed;
            Random.InitState(seed);
        }
        else
        {
            seed = Random.Range(0, 10000);
        }

        GenerateStage1_DenseMaze();
        Debug.Log($"[{gameObject.name}] Using seed: {seed}");
    }

    void Update()
    {
        stageTimer += Time.deltaTime;

        if (stageTimer >= stageDuration)
        {
            stageTimer = 0f;
            AdvanceStage();
        }
    }

    void AdvanceStage()
    {
        CurrentStage++;

        switch (CurrentStage)
        {
            case 2:
                TransitionToStage2_OpeningSpace();
                break;
            case 3:
                TransitionToStage3_OpenArena();
                break;
            default:
                // Stay at stage 3
                break;
        }

        Debug.Log($"[{gameObject.name}] Advanced to Stage {CurrentStage}");
    }

    // === STAGE 1: Dense Maze (40% obstacles) ===
    void GenerateStage1_DenseMaze()
    {
        Grid = new bool[width, height];

        // Generate dense maze using Perlin noise
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                float noise = Mathf.PerlinNoise(x * 0.2f + seed, y * 0.2f + seed);
                Grid[x, y] = noise > stage1Density;  // Walkable if > density

                if (!Grid[x, y])
                {
                    CreateObstacleVisual(x, y);
                    removableWalls.Add(new Vector2Int(x, y));
                }
            }
        }

        // Ensure start positions are clear
        EnsureClearArea(5, 5, 3);       // Bottom-left corner
        EnsureClearArea(width - 6, 5, 3); // Bottom-right corner

        Debug.Log($"[{gameObject.name}] Stage 1: Generated {removableWalls.Count} obstacles");
    }

    // === STAGE 2: Opening Space (remove 50% of walls) ===
    void TransitionToStage2_OpeningSpace()
    {
        int wallsToRemove = removableWalls.Count / 2;

        for (int i = 0; i < wallsToRemove; i++)
        {
            if (removableWalls.Count == 0) break;

            int randomIndex = Random.Range(0, removableWalls.Count);
            Vector2Int wall = removableWalls[randomIndex];

            RemoveWall(wall.x, wall.y);
            removableWalls.RemoveAt(randomIndex);
        }

        Debug.Log($"[{gameObject.name}] Stage 2: Removed {wallsToRemove} walls, {removableWalls.Count} remain");
    }

    // === STAGE 3: Open Arena (remove most remaining walls) ===
    void TransitionToStage3_OpenArena()
    {
        int wallsToRemove = (int)(removableWalls.Count * 0.7f);

        for (int i = 0; i < wallsToRemove; i++)
        {
            if (removableWalls.Count == 0) break;

            int randomIndex = Random.Range(0, removableWalls.Count);
            Vector2Int wall = removableWalls[randomIndex];

            RemoveWall(wall.x, wall.y);
            removableWalls.RemoveAt(randomIndex);
        }

        Debug.Log($"[{gameObject.name}] Stage 3: Open arena, {removableWalls.Count} obstacles remain");
    }

    void RemoveWall(int x, int y)
    {
        Grid[x, y] = true;  // Now walkable

        // Find and destroy visual
        Vector3 worldPos = GridToWorld(new Vector2Int(x, y));
        foreach (var obj in obstacleObjects)
        {
            if (obj != null && Vector3.Distance(obj.transform.position, worldPos) < 0.1f)
            {
                Destroy(obj);
                obstacleObjects.Remove(obj);
                break;
            }
        }
    }

    void CreateObstacleVisual(int x, int y)
    {
        Vector3 pos = GridToWorld(new Vector2Int(x, y));
        GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.name = $"Obstacle_{x}_{y}";
        obstacle.transform.position = pos + Vector3.up * 0.5f;
        obstacle.transform.localScale = new Vector3(0.9f, 1f, 0.9f);
        obstacle.transform.parent = transform;

        if (obstacleMaterial != null)
        {
            obstacle.GetComponent<Renderer>().material = obstacleMaterial;
        }
        else
        {
            obstacle.GetComponent<Renderer>().material.color = new Color(0.8f, 0.2f, 0.2f);
        }

        obstacleObjects.Add(obstacle);
    }

    void EnsureClearArea(int centerX, int centerY, int radius)
    {
        for (int x = centerX - radius; x <= centerX + radius; x++)
        {
            for (int y = centerY - radius; y <= centerY + radius; y++)
            {
                if (x >= 0 && x < width && y >= 0 && y < height)
                {
                    if (!Grid[x, y])
                    {
                        RemoveWall(x, y);
                        removableWalls.Remove(new Vector2Int(x, y));
                    }
                }
            }
        }
    }

    // === HELPERS ===

    public Vector3 GridToWorld(Vector2Int gridPos)
    {
        return transform.position + new Vector3(gridPos.x, 0f, gridPos.y);
    }

    public Vector2Int WorldToGrid(Vector3 worldPos)
    {
        Vector3 local = worldPos - transform.position;
        return new Vector2Int(
            Mathf.Clamp(Mathf.RoundToInt(local.x), 0, width - 1),
            Mathf.Clamp(Mathf.RoundToInt(local.z), 0, height - 1)
        );
    }

    public bool IsWalkable(Vector2Int pos)
    {
        if (pos.x < 0 || pos.x >= width || pos.y < 0 || pos.y >= height)
            return false;
        return Grid[pos.x, pos.y];
    }

    public bool IsWalkable(Vector3 worldPos)
    {
        return IsWalkable(WorldToGrid(worldPos));
    }

    // === VISUALIZATION ===

    void OnDrawGizmos()
    {
        if (!showGrid || Grid == null) return;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                if (Grid[x, y])
                {
                    Gizmos.color = new Color(1f, 1f, 1f, 0.1f);
                    Vector3 pos = GridToWorld(new Vector2Int(x, y));
                    Gizmos.DrawWireCube(pos, new Vector3(0.9f, 0.1f, 0.9f));
                }
            }
        }
    }

    // === PUBLIC API ===

    /// <summary>
    /// Get current stage progress (0-1)
    /// </summary>
    public float GetStageProgress()
    {
        return Mathf.Clamp01(stageTimer / stageDuration);
    }

    /// <summary>
    /// Get obstacle density (0-1)
    /// </summary>
    public float GetObstacleDensity()
    {
        int obstacles = 0;
        int total = width * height;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                if (!Grid[x, y]) obstacles++;
            }
        }

        return (float)obstacles / total;
    }
}