// HPAStarPathfinder.cs - v10 OPTIMIZED
// HPA* with proper cache utilization and temporary node caching

using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Hierarchical Pathfinding A* - v10 OPTIMIZED
/// Uses cached intra-cluster paths and temporary node reuse.
/// </summary>
public class HPAStarPathfinder : IPathfinder
{
    public string Name => "HPA*";

    private HPAGraph graph;
    private IPathfinder fallbackPathfinder;

    // Statistics
    public int AbstractNodesExpanded { get; private set; }
    public int LowLevelPathsComputed { get; private set; }
    public int CachedPathsUsed { get; private set; }
    public float LastAbstractSearchTimeMs { get; private set; }
    public float LastRefinementTimeMs { get; private set; }

    // A* data structures (reusable)
    private Dictionary<int, float> gScore;
    private Dictionary<int, float> fScore;
    private Dictionary<int, int> cameFrom;
    private HashSet<int> closedSet;
    private List<int> openSet;

    // v10: Temporary node cache
    private int cachedStartNodeId = -1;
    private int cachedGoalNodeId = -1;
    private Vector2Int cachedStartPos;
    private Vector2Int cachedGoalPos;
    private Cluster cachedStartCluster;
    private Cluster cachedGoalCluster;
    private const float NodeCacheDistance = 2f;

    public HPAStarPathfinder(HPAGraph graph, IPathfinder fallbackPathfinder)
    {
        this.graph = graph;
        this.fallbackPathfinder = fallbackPathfinder;

        gScore = new Dictionary<int, float>();
        fScore = new Dictionary<int, float>();
        cameFrom = new Dictionary<int, int>();
        closedSet = new HashSet<int>();
        openSet = new List<int>();
    }

    public void Reset()
    {
        gScore.Clear();
        fScore.Clear();
        cameFrom.Clear();
        closedSet.Clear();
        openSet.Clear();
        AbstractNodesExpanded = 0;
        LowLevelPathsComputed = 0;
        CachedPathsUsed = 0;
    }

    public void UpdateGraph(HPAGraph newGraph)
    {
        this.graph = newGraph;
        InvalidateCache();
    }

    /// <summary>
    /// v10: Invalidate temporary node cache
    /// </summary>
    public void InvalidateCache()
    {
        if (cachedStartNodeId >= 0 && graph != null)
        {
            graph.RemoveTemporaryNode(cachedStartNodeId);
        }
        if (cachedGoalNodeId >= 0 && graph != null)
        {
            graph.RemoveTemporaryNode(cachedGoalNodeId);
        }

        cachedStartNodeId = -1;
        cachedGoalNodeId = -1;
        cachedStartCluster = null;
        cachedGoalCluster = null;
    }

    public List<Vector2Int> FindPath(Vector2Int start, Vector2Int goal, IPathfindingGrid grid)
    {
        Reset();

        if (graph == null)
        {
            return fallbackPathfinder.FindPath(start, goal, grid);
        }

        Cluster startCluster = graph.GetClusterAt(start);
        Cluster goalCluster = graph.GetClusterAt(goal);

        if (startCluster == null || goalCluster == null)
        {
            return fallbackPathfinder.FindPath(start, goal, grid);
        }

        // Same cluster - use low-level directly
        if (startCluster == goalCluster)
        {
            LowLevelPathsComputed++;
            return fallbackPathfinder.FindPath(start, goal, grid);
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        // v10: Smart temporary node management
        int startNodeId = GetOrCreateTemporaryNode(start, startCluster, true);
        int goalNodeId = GetOrCreateTemporaryNode(goal, goalCluster, false);

        // Find abstract path
        List<int> abstractPath = FindAbstractPath(startNodeId, goalNodeId);

        stopwatch.Stop();
        LastAbstractSearchTimeMs = stopwatch.ElapsedTicks * 1000f / System.Diagnostics.Stopwatch.Frequency;

        if (abstractPath == null || abstractPath.Count == 0)
        {
            return fallbackPathfinder.FindPath(start, goal, grid);
        }

        stopwatch.Restart();

        // Refine with cache utilization
        List<Vector2Int> refinedPath = RefineAbstractPathOptimized(abstractPath, start, goal);

        stopwatch.Stop();
        LastRefinementTimeMs = stopwatch.ElapsedTicks * 1000f / System.Diagnostics.Stopwatch.Frequency;

        return refinedPath;
    }

    /// <summary>
    /// v10: Reuse temporary nodes when possible
    /// </summary>
    private int GetOrCreateTemporaryNode(Vector2Int position, Cluster cluster, bool isStart)
    {
        if (isStart)
        {
            // Check if we can reuse cached start node
            if (cachedStartNodeId >= 0 &&
                cachedStartCluster == cluster &&
                Vector2Int.Distance(cachedStartPos, position) < NodeCacheDistance)
            {
                // Update connections if position changed slightly
                if (cachedStartPos != position)
                {
                    graph.RemoveTemporaryNode(cachedStartNodeId);
                    cachedStartNodeId = graph.InsertTemporaryNode(position, cluster);
                    cachedStartPos = position;
                }
                return cachedStartNodeId;
            }

            // Remove old cached node
            if (cachedStartNodeId >= 0)
            {
                graph.RemoveTemporaryNode(cachedStartNodeId);
            }

            // Create new
            cachedStartNodeId = graph.InsertTemporaryNode(position, cluster);
            cachedStartPos = position;
            cachedStartCluster = cluster;
            return cachedStartNodeId;
        }
        else
        {
            // Check if we can reuse cached goal node
            if (cachedGoalNodeId >= 0 &&
                cachedGoalCluster == cluster &&
                Vector2Int.Distance(cachedGoalPos, position) < NodeCacheDistance)
            {
                if (cachedGoalPos != position)
                {
                    graph.RemoveTemporaryNode(cachedGoalNodeId);
                    cachedGoalNodeId = graph.InsertTemporaryNode(position, cluster);
                    cachedGoalPos = position;
                }
                return cachedGoalNodeId;
            }

            if (cachedGoalNodeId >= 0)
            {
                graph.RemoveTemporaryNode(cachedGoalNodeId);
            }

            cachedGoalNodeId = graph.InsertTemporaryNode(position, cluster);
            cachedGoalPos = position;
            cachedGoalCluster = cluster;
            return cachedGoalNodeId;
        }
    }

    private List<int> FindAbstractPath(int startId, int goalId)
    {
        if (!graph.AbstractNodes.ContainsKey(startId) || !graph.AbstractNodes.ContainsKey(goalId))
        {
            return null;
        }

        Vector2Int goalPos = graph.AbstractNodes[goalId].Position;

        gScore[startId] = 0;
        fScore[startId] = Heuristic(graph.AbstractNodes[startId].Position, goalPos);
        openSet.Add(startId);

        int maxIterations = graph.TotalAbstractNodes * 2 + 100;
        int iterations = 0;

        while (openSet.Count > 0 && iterations < maxIterations)
        {
            iterations++;

            int current = GetLowestFScore();
            openSet.Remove(current);

            if (current == goalId)
            {
                return ReconstructAbstractPath(startId, goalId);
            }

            closedSet.Add(current);
            AbstractNodesExpanded++;

            var currentNode = graph.AbstractNodes[current];

            foreach (var connection in currentNode.Connections)
            {
                int neighborId = connection.Key;
                float edgeCost = connection.Value;

                if (closedSet.Contains(neighborId)) continue;
                if (!graph.AbstractNodes.ContainsKey(neighborId)) continue;

                float tentativeG = gScore[current] + edgeCost;

                bool isNew = !gScore.ContainsKey(neighborId);

                if (isNew || tentativeG < gScore[neighborId])
                {
                    cameFrom[neighborId] = current;
                    gScore[neighborId] = tentativeG;
                    fScore[neighborId] = tentativeG +
                        Heuristic(graph.AbstractNodes[neighborId].Position, goalPos);

                    if (isNew)
                    {
                        openSet.Add(neighborId);
                    }
                }
            }
        }

        return null;
    }

    private int GetLowestFScore()
    {
        int best = openSet[0];
        float bestScore = fScore.ContainsKey(best) ? fScore[best] : float.MaxValue;

        for (int i = 1; i < openSet.Count; i++)
        {
            int nodeId = openSet[i];
            float score = fScore.ContainsKey(nodeId) ? fScore[nodeId] : float.MaxValue;

            if (score < bestScore)
            {
                best = nodeId;
                bestScore = score;
            }
        }

        return best;
    }

    private List<int> ReconstructAbstractPath(int startId, int goalId)
    {
        List<int> path = new List<int>();
        int current = goalId;

        int safety = 0;
        while (current != startId && safety < 10000)
        {
            safety++;
            path.Add(current);

            if (!cameFrom.ContainsKey(current)) break;
            current = cameFrom[current];
        }

        path.Add(startId);
        path.Reverse();

        return path;
    }

    /// <summary>
    /// v10: Refine with cache utilization
    /// </summary>
    private List<Vector2Int> RefineAbstractPathOptimized(List<int> abstractPath, Vector2Int start, Vector2Int goal)
    {
        var refinedPath = PathListPool.Get();

        if (abstractPath.Count == 0) return refinedPath;

        Vector2Int currentPos = start;

        for (int i = 0; i < abstractPath.Count; i++)
        {
            int nodeId = abstractPath[i];

            if (!graph.AbstractNodes.ContainsKey(nodeId)) continue;

            var node = graph.AbstractNodes[nodeId];
            Vector2Int nodePos = node.Position;

            if (i == 0 && nodePos == start) continue;

            if (currentPos != nodePos)
            {
                List<Vector2Int> segment = null;

                // v10: Try to use cached path first
                if (node.EntranceId >= 0 && i > 0)
                {
                    int prevNodeId = abstractPath[i - 1];
                    if (graph.AbstractNodes.TryGetValue(prevNodeId, out var prevNode) &&
                        prevNode.EntranceId >= 0 &&
                        prevNode.Cluster == node.Cluster)
                    {
                        segment = graph.GetCachedIntraClusterPath(
                            node.Cluster,
                            prevNode.EntranceId,
                            node.EntranceId
                        );

                        if (segment != null)
                        {
                            CachedPathsUsed++;
                        }
                    }
                }

                // Fallback to fresh pathfinding
                if (segment == null)
                {
                    segment = graph.GetLowLevelPath(currentPos, nodePos);
                    LowLevelPathsComputed++;
                }

                if (segment != null && segment.Count > 0)
                {
                    int startIndex = (refinedPath.Count > 0 && segment[0] == refinedPath[refinedPath.Count - 1]) ? 1 : 0;

                    for (int j = startIndex; j < segment.Count; j++)
                    {
                        refinedPath.Add(segment[j]);
                    }

                    // Return pooled segment if it came from cache
                    if (segment != null && segment.Count > 0)
                    {
                        PathListPool.Return(segment);
                    }
                }
            }

            currentPos = nodePos;
        }

        // Final segment to goal
        if (currentPos != goal)
        {
            var finalSegment = graph.GetLowLevelPath(currentPos, goal);
            LowLevelPathsComputed++;

            if (finalSegment != null && finalSegment.Count > 0)
            {
                int startIndex = (refinedPath.Count > 0 && finalSegment[0] == refinedPath[refinedPath.Count - 1]) ? 1 : 0;

                for (int j = startIndex; j < finalSegment.Count; j++)
                {
                    refinedPath.Add(finalSegment[j]);
                }
            }
        }

        // Ensure start and goal
        if (refinedPath.Count == 0 || refinedPath[0] != start)
        {
            refinedPath.Insert(0, start);
        }

        if (refinedPath.Count == 0 || refinedPath[refinedPath.Count - 1] != goal)
        {
            refinedPath.Add(goal);
        }

        return refinedPath;
    }

    private float Heuristic(Vector2Int a, Vector2Int b)
    {
        return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
    }

    public string GetStatistics()
    {
        return $"HPA*: {AbstractNodesExpanded} abstract, {LowLevelPathsComputed} computed, " +
               $"{CachedPathsUsed} cached, Abstract: {LastAbstractSearchTimeMs:F3}ms, " +
               $"Refine: {LastRefinementTimeMs:F3}ms";
    }
}