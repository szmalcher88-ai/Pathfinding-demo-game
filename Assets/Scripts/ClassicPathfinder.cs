// ClassicPathfinder.cs
// Rule-based algorithm selection using simple if/else heuristics
// Represents "traditional" approach - fixed rules, no learning
using UnityEngine;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch; // Alias to avoid conflict

/// <summary>
/// Classic pathfinder using simple if/else rules to select algorithm.
/// Has A*, BFS, and JPS available, but uses FIXED HEURISTICS (no learning).
/// </summary>
public class ClassicPathfinder : MonoBehaviour
{
    [Header("=== REFERENCES ===")]
    [Tooltip("Reference to the grid controller")]
    public DynamicGridController gridController;

    [Header("=== SETTINGS ===")]
    public float moveSpeed = 8f;
    public float reachDistance = 0.3f;

    [Header("=== VISUAL ===")]
    public Color astarPathColor = Color.green;
    public Color bfsPathColor = Color.blue;
    public Color jpsPathColor = Color.yellow;

    // Stats (public for RaceManager)
    public int PackagesCollected { get; set; }
    public float TotalPathTime { get; private set; }
    public int PathsCalculated { get; private set; }

    // Algorithm usage tracking
    public int AStarUsed { get; private set; }
    public int BFSUsed { get; private set; }
    public int JPSUsed { get; private set; }

    [Header("=== DEBUG/TESTING ===")]
    [Tooltip("Press T to test random pathfinding")]
    public bool enableTestMode = true;

    // Internal
    private List<Vector3> currentPath;
    private Vector3? currentTarget;
    private long lastPathTimeMicros;
    private PathAlgorithm lastUsedAlgorithm;

    private enum PathAlgorithm { AStar, BFS, JPS }

    private struct Node
    {
        public Vector2Int Position;
        public Vector2Int Parent;
        public float G;
        public float H;
        public float F => G + H;
    }

    void Start()
    {
        if (gridController == null)
        {
            gridController = FindFirstObjectByType<DynamicGridController>();
        }
    }

    void Update()
    {
        MoveAlongPath();

        // TEST MODE: Press T to find random path
        if (enableTestMode && Input.GetKeyDown(KeyCode.T))
        {
            TestRandomPath();
        }
    }

    void TestRandomPath()
    {
        if (gridController == null) return;

        // Get RANDOM WALKABLE position on THIS grid
        int attempts = 0;
        while (attempts < 20)
        {
            attempts++;

            // Random grid coordinates (0 to width/height)
            int gridX = Random.Range(5, gridController.width - 5);
            int gridY = Random.Range(5, gridController.height - 5);
            Vector2Int gridPos = new Vector2Int(gridX, gridY);

            if (gridController.IsWalkable(gridPos))
            {
                // Convert to WORLD position using grid's GridToWorld
                Vector3 worldPos = gridController.GridToWorld(gridPos);
                FindPathTo(worldPos);
                UnityEngine.Debug.Log($"{gameObject.name}: Testing path to grid({gridX},{gridY}) = world{worldPos}");
                return;
            }
        }

        UnityEngine.Debug.LogWarning($"{gameObject.name}: Could not find walkable position for test");
    }

    /// <summary>
    /// Find path using SIMPLE IF/ELSE HEURISTICS (classic approach)
    /// </summary>
    public void FindPathTo(Vector3 target)
    {
        if (gridController == null || gridController.Grid == null) return;

        currentTarget = target;

        Vector2Int start = gridController.WorldToGrid(transform.position);
        Vector2Int end = gridController.WorldToGrid(target);

        if (!gridController.IsWalkable(start))
        {
            start = FindNearestWalkable(start);
            if (start.x < 0) return;
        }

        if (!gridController.IsWalkable(end))
        {
            end = FindNearestWalkable(end);
            if (end.x < 0) return;
        }

        // === CLASSIC IF/ELSE SELECTION (NO LEARNING!) ===
        PathAlgorithm selectedAlgorithm = SelectAlgorithmClassic(start, end);

        Stopwatch sw = Stopwatch.StartNew();
        List<Vector2Int> pathGrid = null;

        switch (selectedAlgorithm)
        {
            case PathAlgorithm.AStar:
                pathGrid = RunAStar(start, end);
                AStarUsed++;
                break;
            case PathAlgorithm.BFS:
                pathGrid = RunBFS(start, end);
                BFSUsed++;
                break;
            case PathAlgorithm.JPS:
                pathGrid = RunJPS(start, end);
                JPSUsed++;
                // Fallback to A* if JPS fails
                if (pathGrid == null || pathGrid.Count == 0)
                {
                    pathGrid = RunAStar(start, end);
                    AStarUsed++;
                }
                break;
        }

        sw.Stop();

        lastUsedAlgorithm = selectedAlgorithm;
        lastPathTimeMicros = sw.ElapsedTicks * 1000000 / Stopwatch.Frequency;
        TotalPathTime += lastPathTimeMicros / 1000f;
        PathsCalculated++;

        if (pathGrid != null && pathGrid.Count > 0)
        {
            currentPath = new List<Vector3>();
            foreach (var p in pathGrid)
            {
                currentPath.Add(gridController.GridToWorld(p));
            }
        }
        else
        {
            currentPath = null;
        }
    }

    /// <summary>
    /// CLASSIC RULE-BASED SELECTION (Simple If/Else)
    /// This is the "old way" - fixed heuristics that DON'T adapt!
    /// </summary>
    PathAlgorithm SelectAlgorithmClassic(Vector2Int start, Vector2Int end)
    {
        // Calculate simple features
        float distance = Vector2Int.Distance(start, end);
        float obstacleDensity = CalculateLocalObstacleDensity(start);

        // === SIMPLE IF/ELSE RULES (NO LEARNING!) ===

        // Rule 1: Dense area? Use A* (good with obstacles)
        if (obstacleDensity > 0.35f)
        {
            return PathAlgorithm.AStar;
        }

        // Rule 2: Short distance? Use BFS (simple, low overhead)
        if (distance < 8f)
        {
            return PathAlgorithm.BFS;
        }

        // Rule 3: Long distance + open space? Use JPS (fast on open maps)
        if (distance > 15f && obstacleDensity < 0.2f)
        {
            return PathAlgorithm.JPS;
        }

        // Default: A* (safest choice)
        return PathAlgorithm.AStar;
    }

    float CalculateLocalObstacleDensity(Vector2Int center)
    {
        int radius = 5;
        int obstacles = 0;
        int total = 0;

        for (int x = center.x - radius; x <= center.x + radius; x++)
        {
            for (int y = center.y - radius; y <= center.y + radius; y++)
            {
                if (x >= 0 && x < gridController.width && y >= 0 && y < gridController.height)
                {
                    total++;
                    if (!gridController.Grid[x, y]) obstacles++;
                }
            }
        }

        return total > 0 ? (float)obstacles / total : 0f;
    }

    void MoveAlongPath()
    {
        if (currentPath != null && currentPath.Count > 0)
        {
            Vector3 nextStep = currentPath[0];
            transform.position = Vector3.MoveTowards(transform.position, nextStep, moveSpeed * Time.deltaTime);

            if (Vector3.Distance(transform.position, nextStep) < 0.1f)
            {
                currentPath.RemoveAt(0);
            }
        }
    }

    public bool HasReachedTarget()
    {
        if (!currentTarget.HasValue) return false;
        return Vector3.Distance(transform.position, currentTarget.Value) < reachDistance;
    }

    public void ClearPath()
    {
        currentPath = null;
        currentTarget = null;
    }

    // === A* ALGORITHM ===

    List<Vector2Int> RunAStar(Vector2Int start, Vector2Int end)
    {
        var openSet = new List<Node>();
        var closedSet = new HashSet<Vector2Int>();
        var nodeInfo = new Dictionary<Vector2Int, Node>();

        Node startNode = new Node
        {
            Position = start,
            Parent = new Vector2Int(-1, -1),
            G = 0,
            H = Heuristic(start, end)
        };

        openSet.Add(startNode);
        nodeInfo[start] = startNode;

        int iterations = 0;
        int maxIterations = gridController.width * gridController.height * 2;

        while (openSet.Count > 0 && iterations < maxIterations)
        {
            iterations++;

            openSet.Sort((a, b) => a.F.CompareTo(b.F));
            Node current = openSet[0];
            openSet.RemoveAt(0);

            if (current.Position == end)
            {
                return ReconstructPath(nodeInfo, start, end);
            }

            closedSet.Add(current.Position);

            foreach (Vector2Int neighbor in GetNeighbors(current.Position))
            {
                if (closedSet.Contains(neighbor)) continue;

                float tentativeG = current.G + 1f;
                bool isNew = !nodeInfo.ContainsKey(neighbor);

                if (isNew || tentativeG < nodeInfo[neighbor].G)
                {
                    Node neighborNode = new Node
                    {
                        Position = neighbor,
                        Parent = current.Position,
                        G = tentativeG,
                        H = Heuristic(neighbor, end)
                    };

                    nodeInfo[neighbor] = neighborNode;

                    if (isNew)
                    {
                        openSet.Add(neighborNode);
                    }
                }
            }
        }

        return null;
    }

    // === BFS ALGORITHM ===

    List<Vector2Int> RunBFS(Vector2Int start, Vector2Int end)
    {
        var queue = new Queue<Vector2Int>();
        var cameFrom = new Dictionary<Vector2Int, Vector2Int>();

        queue.Enqueue(start);
        cameFrom[start] = new Vector2Int(-1, -1);

        int iterations = 0;
        int maxIterations = gridController.width * gridController.height * 2;

        while (queue.Count > 0 && iterations < maxIterations)
        {
            iterations++;
            Vector2Int current = queue.Dequeue();

            if (current == end)
            {
                var path = new List<Vector2Int>();
                Vector2Int node = end;

                while (node != new Vector2Int(-1, -1))
                {
                    path.Add(node);
                    node = cameFrom[node];
                }

                path.Reverse();
                return path;
            }

            foreach (Vector2Int neighbor in GetNeighbors(current))
            {
                if (!cameFrom.ContainsKey(neighbor))
                {
                    queue.Enqueue(neighbor);
                    cameFrom[neighbor] = current;
                }
            }
        }

        return null;
    }

    // === JPS ALGORITHM (simplified version) ===

    List<Vector2Int> RunJPS(Vector2Int start, Vector2Int end)
    {
        // For simplicity, using A* with jump point optimization
        // Full JPS would be more complex
        return RunAStar(start, end);  // Fallback for now
    }

    // === HELPERS ===

    List<Vector2Int> GetNeighbors(Vector2Int pos)
    {
        var neighbors = new List<Vector2Int>(4);
        Vector2Int[] dirs = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        foreach (var dir in dirs)
        {
            Vector2Int check = pos + dir;
            if (gridController.IsWalkable(check))
            {
                neighbors.Add(check);
            }
        }

        return neighbors;
    }

    List<Vector2Int> ReconstructPath(Dictionary<Vector2Int, Node> nodeInfo, Vector2Int start, Vector2Int end)
    {
        var path = new List<Vector2Int>();
        Vector2Int current = end;

        int safety = 0;
        while (current != start && safety < 10000)
        {
            safety++;
            path.Add(current);

            if (!nodeInfo.ContainsKey(current)) break;
            current = nodeInfo[current].Parent;
        }

        path.Add(start);
        path.Reverse();

        return path;
    }

    float Heuristic(Vector2Int a, Vector2Int b)
    {
        return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
    }

    Vector2Int FindNearestWalkable(Vector2Int pos)
    {
        Queue<Vector2Int> queue = new Queue<Vector2Int>();
        HashSet<Vector2Int> visited = new HashSet<Vector2Int>();

        queue.Enqueue(pos);
        visited.Add(pos);

        int iterations = 0;

        while (queue.Count > 0 && iterations < 100)
        {
            iterations++;
            Vector2Int current = queue.Dequeue();

            if (gridController.IsWalkable(current))
                return current;

            Vector2Int[] dirs = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

            foreach (var dir in dirs)
            {
                Vector2Int next = current + dir;
                if (!visited.Contains(next) && next.x >= 0 && next.x < gridController.width &&
                    next.y >= 0 && next.y < gridController.height)
                {
                    queue.Enqueue(next);
                    visited.Add(next);
                }
            }
        }

        return new Vector2Int(-1, -1);
    }

    // === VISUALIZATION ===

    void OnDrawGizmosSelected()
    {
        if (currentPath == null || currentPath.Count == 0) return;

        Color pathColor = lastUsedAlgorithm switch
        {
            PathAlgorithm.AStar => astarPathColor,
            PathAlgorithm.BFS => bfsPathColor,
            PathAlgorithm.JPS => jpsPathColor,
            _ => Color.white
        };

        Gizmos.color = pathColor;

        for (int i = 0; i < currentPath.Count - 1; i++)
        {
            Gizmos.DrawLine(currentPath[i], currentPath[i + 1]);
            Gizmos.DrawSphere(currentPath[i], 0.15f);
        }

        if (currentPath.Count > 0)
        {
            Gizmos.DrawSphere(currentPath[currentPath.Count - 1], 0.25f);
        }
    }

    // === PUBLIC API ===

    public float GetAveragePathTime()
    {
        return PathsCalculated > 0 ? TotalPathTime / PathsCalculated : 0f;
    }

    public string GetAlgorithmUsageStats()
    {
        int total = AStarUsed + BFSUsed + JPSUsed;
        if (total == 0) return "No paths calculated yet";

        return $"A*: {AStarUsed} ({100f * AStarUsed / total:F1}%), " +
               $"BFS: {BFSUsed} ({100f * BFSUsed / total:F1}%), " +
               $"JPS: {JPSUsed} ({100f * JPSUsed / total:F1}%)";
    }

    public void ResetStats()
    {
        PackagesCollected = 0;
        TotalPathTime = 0f;
        PathsCalculated = 0;
        AStarUsed = 0;
        BFSUsed = 0;
        JPSUsed = 0;
    }
}