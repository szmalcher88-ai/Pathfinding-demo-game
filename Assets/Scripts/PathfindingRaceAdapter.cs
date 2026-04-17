// PathfindingRaceAdapter.cs
// Adapter to use adaptive LinUCB with external DynamicGridController
// Complete implementation with all pathfinding algorithms
using UnityEngine;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch;

/// <summary>
/// Adaptive pathfinder using LinUCB for algorithm selection.
/// Works with DynamicGridController for Algorithm Race demo.
/// </summary>
public class PathfindingRaceAdapter : MonoBehaviour
{
    [Header("=== REFERENCES ===")]
    public DynamicGridController gridController;

    [Header("=== SETTINGS ===")]
    public float moveSpeed = 8f;
    public float reachDistance = 0.3f;

    [Header("=== VISUAL ===")]
    public Color astarColor = Color.green;
    public Color bfsColor = Color.blue;
    public Color jpsColor = Color.yellow;

    [Header("=== DEBUG/TESTING ===")]
    [Tooltip("Press Y to test random pathfinding")]
    public bool enableTestMode = true;

    // Stats (public for RaceManager)
    public int PackagesCollected { get; set; }
    public float TotalPathTime { get; private set; }
    public int PathsCalculated { get; private set; }

    // Algorithm usage tracking
    public int AStarUsed => selector?.AStarSelections ?? 0;
    public int BFSUsed => selector?.BFSSelections ?? 0;
    public int JPSUsed => selector?.JPSSelections ?? 0;

    // Internal
    private AlgorithmSelector selector;
    private List<Vector3> currentPath;
    private Vector3? currentTarget;
    private PathfindingAlgorithm lastAlgorithm;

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

        selector = new AlgorithmSelector();
        selector.CurrentMode = AlgorithmSelector.Mode.LinUCB;
    }

    void Update()
    {
        MoveAlongPath();

        // TEST MODE: Press Y to find random path
        if (enableTestMode && Input.GetKeyDown(KeyCode.Y))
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

    public void FindPathTo(Vector3 target)
    {
        if (gridController == null || gridController.Grid == null) return;

        currentTarget = target;

        Vector2Int start = gridController.WorldToGrid(transform.position);
        Vector2Int end = gridController.WorldToGrid(target);

        // Ensure walkable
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

        // Extract features and select algorithm (LinUCB)
        float[] features = ExtractFeatures(start, end);
        lastAlgorithm = selector.Select(features);

        Stopwatch sw = Stopwatch.StartNew();

        List<Vector2Int> pathGrid = null;

        switch (lastAlgorithm)
        {
            case PathfindingAlgorithm.AStar:
                pathGrid = RunAStar(start, end);
                break;
            case PathfindingAlgorithm.BFS:
                pathGrid = RunBFS(start, end);
                break;
            case PathfindingAlgorithm.JPS:
                pathGrid = RunJPS(start, end);
                if (pathGrid == null || pathGrid.Count == 0)
                {
                    pathGrid = RunAStar(start, end);  // Fallback
                }
                break;
        }

        sw.Stop();

        float timeMs = (sw.ElapsedTicks * 1000000f / Stopwatch.Frequency) / 1000f;
        TotalPathTime += timeMs;
        PathsCalculated++;

        // Update LinUCB with reward
        float reward = -timeMs;
        selector.Update(lastAlgorithm, features, reward);

        // Convert path to world coordinates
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

    // === FEATURE EXTRACTION ===

    float[] ExtractFeatures(Vector2Int start, Vector2Int end)
    {
        int width = gridController.width;
        int height = gridController.height;

        // Feature 1: Local obstacle density
        float obstacleDensity = CalculateLocalDensity(start, 5);

        // Feature 2: Normalized distance
        float maxDistance = Mathf.Sqrt(width * width + height * height);
        float distance = Vector2Int.Distance(start, end);
        float normalizedDistance = distance / maxDistance;

        // Feature 3: Open space ratio
        float openSpaceRatio = CalculateOpenSpaceRatio(start, end);

        return new float[] { obstacleDensity, normalizedDistance, openSpaceRatio };
    }

    float CalculateLocalDensity(Vector2Int center, int radius)
    {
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

    float CalculateOpenSpaceRatio(Vector2Int start, Vector2Int end)
    {
        int samples = 10;
        int openCount = 0;

        for (int i = 0; i <= samples; i++)
        {
            float t = (float)i / samples;
            int x = Mathf.RoundToInt(Mathf.Lerp(start.x, end.x, t));
            int y = Mathf.RoundToInt(Mathf.Lerp(start.y, end.y, t));

            if (x >= 0 && x < gridController.width && y >= 0 && y < gridController.height)
            {
                int localOpen = 0;
                int localTotal = 0;

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int nx = x + dx;
                        int ny = y + dy;
                        if (nx >= 0 && nx < gridController.width && ny >= 0 && ny < gridController.height)
                        {
                            localTotal++;
                            if (gridController.Grid[nx, ny]) localOpen++;
                        }
                    }
                }

                if (localTotal > 0 && (float)localOpen / localTotal > 0.7f)
                {
                    openCount++;
                }
            }
        }

        return (float)openCount / (samples + 1);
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

    // === JPS ALGORITHM (simplified - uses A* pathfinding with straight-line preference) ===

    List<Vector2Int> RunJPS(Vector2Int start, Vector2Int end)
    {
        // Simplified JPS: Use A* but with diagonal movement allowed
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
        int maxIterations = gridController.width * gridController.height;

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

            // JPS: Also check diagonal neighbors
            foreach (Vector2Int neighbor in GetDiagonalNeighbors(current.Position))
            {
                if (closedSet.Contains(neighbor)) continue;

                float moveCost = (neighbor.x != current.Position.x && neighbor.y != current.Position.y) ? 1.414f : 1f;
                float tentativeG = current.G + moveCost;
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

    List<Vector2Int> GetDiagonalNeighbors(Vector2Int pos)
    {
        var neighbors = new List<Vector2Int>(8);

        // Cardinal directions
        Vector2Int[] dirs = {
            Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left,
            new Vector2Int(1, 1), new Vector2Int(1, -1),
            new Vector2Int(-1, -1), new Vector2Int(-1, 1)
        };

        foreach (var dir in dirs)
        {
            Vector2Int check = pos + dir;
            if (gridController.IsWalkable(check))
            {
                // For diagonal moves, check if path is clear
                if (dir.x != 0 && dir.y != 0)
                {
                    Vector2Int side1 = pos + new Vector2Int(dir.x, 0);
                    Vector2Int side2 = pos + new Vector2Int(0, dir.y);

                    if (gridController.IsWalkable(side1) || gridController.IsWalkable(side2))
                    {
                        neighbors.Add(check);
                    }
                }
                else
                {
                    neighbors.Add(check);
                }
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

    // === VISUALIZATION ===

    void OnDrawGizmosSelected()
    {
        if (currentPath == null || currentPath.Count == 0) return;

        Color pathColor = lastAlgorithm switch
        {
            PathfindingAlgorithm.AStar => astarColor,
            PathfindingAlgorithm.BFS => bfsColor,
            PathfindingAlgorithm.JPS => jpsColor,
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
        if (total == 0) return "Learning...";

        return $"A*: {100f * AStarUsed / total:F0}%, " +
               $"BFS: {100f * BFSUsed / total:F0}%, " +
               $"JPS: {100f * JPSUsed / total:F0}%";
    }

    public void ResetStats()
    {
        PackagesCollected = 0;
        TotalPathTime = 0f;
        PathsCalculated = 0;
        if (selector != null)
        {
            selector.ResetStatistics();
        }
    }
}