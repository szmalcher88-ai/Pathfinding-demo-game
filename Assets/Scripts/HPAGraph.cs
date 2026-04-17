// HPAGraph.cs - v10 OPTIMIZED
// Hierarchical graph with proper cache utilization

using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Represents a cluster (region) in the hierarchical graph
/// </summary>
public class Cluster
{
    public int Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int MinX { get; set; }
    public int MaxX { get; set; }
    public int MinY { get; set; }
    public int MaxY { get; set; }

    public List<ClusterEntrance> Entrances { get; set; } = new List<ClusterEntrance>();

    // v10: Improved cache structure
    public Dictionary<(int, int), List<Vector2Int>> IntraClusterPaths { get; set; }
        = new Dictionary<(int, int), List<Vector2Int>>();

    public Dictionary<(int, int), float> IntraClusterDistances { get; set; }
        = new Dictionary<(int, int), float>();

    public bool ContainsPoint(Vector2Int point)
    {
        return point.x >= MinX && point.x <= MaxX &&
               point.y >= MinY && point.y <= MaxY;
    }

    public Vector2Int Center => new Vector2Int((MinX + MaxX) / 2, (MinY + MaxY) / 2);
}

/// <summary>
/// Represents an entrance point between two clusters
/// </summary>
public class ClusterEntrance
{
    public int Id { get; set; }
    public Vector2Int Position { get; set; }
    public Cluster Cluster1 { get; set; }
    public Cluster Cluster2 { get; set; }
    public int SymmetricEntranceId { get; set; }

    public Dictionary<int, float> IntraClusterConnections { get; set; }
        = new Dictionary<int, float>();

    public float InterClusterDistance { get; set; } = 1f;
}

/// <summary>
/// Abstract node for high-level pathfinding
/// </summary>
public class AbstractNode
{
    public int Id { get; set; }
    public Vector2Int Position { get; set; }
    public Cluster Cluster { get; set; }
    public bool IsTemporary { get; set; }
    public int EntranceId { get; set; } = -1; // v10: Link back to entrance

    public Dictionary<int, float> Connections { get; set; } = new Dictionary<int, float>();
}

/// <summary>
/// Hierarchical Pathfinding Graph - v10 OPTIMIZED
/// </summary>
public class HPAGraph
{
    public int ClusterSize { get; private set; }
    public int ClustersX { get; private set; }
    public int ClustersY { get; private set; }

    public Cluster[,] Clusters { get; private set; }
    public List<ClusterEntrance> AllEntrances { get; private set; }
    public Dictionary<int, AbstractNode> AbstractNodes { get; private set; }

    // v10: Position to entrance lookup for fast queries
    private Dictionary<Vector2Int, ClusterEntrance> positionToEntrance;

    // v10: Entrance ID to abstract node ID mapping
    private Dictionary<int, int> entranceToNodeId;

    private IPathfindingGrid lowLevelGrid;
    private IPathfinder lowLevelPathfinder;

    public int TotalClusters => ClustersX * ClustersY;
    public int TotalEntrances => AllEntrances?.Count ?? 0;
    public int TotalAbstractNodes => AbstractNodes?.Count ?? 0;
    public float PreprocessingTimeMs { get; private set; }

    private int nextEntranceId = 0;
    private int nextAbstractNodeId = 0;

    public HPAGraph(int clusterSize = 10)
    {
        ClusterSize = clusterSize;
        AllEntrances = new List<ClusterEntrance>();
        AbstractNodes = new Dictionary<int, AbstractNode>();
        positionToEntrance = new Dictionary<Vector2Int, ClusterEntrance>();
        entranceToNodeId = new Dictionary<int, int>();
    }

    public void Build(IPathfindingGrid grid, IPathfinder pathfinder)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        lowLevelGrid = grid;
        lowLevelPathfinder = pathfinder;

        CreateClusters(grid.Width, grid.Height);
        IdentifyEntrances();
        BuildAbstractGraph();
        PrecomputeIntraClusterPaths();

        stopwatch.Stop();
        PreprocessingTimeMs = stopwatch.ElapsedMilliseconds;

        Debug.Log($"[HPA*] Graph built: {TotalClusters} clusters, {TotalEntrances} entrances, " +
                  $"{TotalAbstractNodes} abstract nodes in {PreprocessingTimeMs:F1}ms");
    }

    public void Rebuild()
    {
        if (lowLevelGrid == null) return;

        AllEntrances.Clear();
        AbstractNodes.Clear();
        positionToEntrance.Clear();
        entranceToNodeId.Clear();
        nextEntranceId = 0;
        nextAbstractNodeId = 0;

        Build(lowLevelGrid, lowLevelPathfinder);
    }

    private void CreateClusters(int gridWidth, int gridHeight)
    {
        ClustersX = Mathf.CeilToInt((float)gridWidth / ClusterSize);
        ClustersY = Mathf.CeilToInt((float)gridHeight / ClusterSize);

        Clusters = new Cluster[ClustersX, ClustersY];

        int clusterId = 0;
        for (int cx = 0; cx < ClustersX; cx++)
        {
            for (int cy = 0; cy < ClustersY; cy++)
            {
                Clusters[cx, cy] = new Cluster
                {
                    Id = clusterId++,
                    X = cx,
                    Y = cy,
                    MinX = cx * ClusterSize,
                    MaxX = Mathf.Min((cx + 1) * ClusterSize - 1, gridWidth - 1),
                    MinY = cy * ClusterSize,
                    MaxY = Mathf.Min((cy + 1) * ClusterSize - 1, gridHeight - 1)
                };
            }
        }
    }

    private void IdentifyEntrances()
    {
        // Horizontal borders
        for (int cx = 0; cx < ClustersX - 1; cx++)
        {
            for (int cy = 0; cy < ClustersY; cy++)
            {
                FindEntrancesBetweenClusters(Clusters[cx, cy], Clusters[cx + 1, cy], true);
            }
        }

        // Vertical borders
        for (int cx = 0; cx < ClustersX; cx++)
        {
            for (int cy = 0; cy < ClustersY - 1; cy++)
            {
                FindEntrancesBetweenClusters(Clusters[cx, cy], Clusters[cx, cy + 1], false);
            }
        }
    }

    private void FindEntrancesBetweenClusters(Cluster c1, Cluster c2, bool horizontal)
    {
        List<Vector2Int> borderCells1 = new List<Vector2Int>();
        List<Vector2Int> borderCells2 = new List<Vector2Int>();

        if (horizontal)
        {
            int x1 = c1.MaxX;
            int x2 = c2.MinX;

            for (int y = Mathf.Max(c1.MinY, c2.MinY); y <= Mathf.Min(c1.MaxY, c2.MaxY); y++)
            {
                if (lowLevelGrid.IsWalkable(new Vector2Int(x1, y)) &&
                    lowLevelGrid.IsWalkable(new Vector2Int(x2, y)))
                {
                    borderCells1.Add(new Vector2Int(x1, y));
                    borderCells2.Add(new Vector2Int(x2, y));
                }
            }
        }
        else
        {
            int y1 = c1.MaxY;
            int y2 = c2.MinY;

            for (int x = Mathf.Max(c1.MinX, c2.MinX); x <= Mathf.Min(c1.MaxX, c2.MaxX); x++)
            {
                if (lowLevelGrid.IsWalkable(new Vector2Int(x, y1)) &&
                    lowLevelGrid.IsWalkable(new Vector2Int(x, y2)))
                {
                    borderCells1.Add(new Vector2Int(x, y1));
                    borderCells2.Add(new Vector2Int(x, y2));
                }
            }
        }

        CreateEntrancesFromBorder(c1, c2, borderCells1, borderCells2);
    }

    private void CreateEntrancesFromBorder(Cluster c1, Cluster c2,
        List<Vector2Int> border1, List<Vector2Int> border2)
    {
        if (border1.Count == 0) return;

        int segmentStart = 0;

        for (int i = 1; i <= border1.Count; i++)
        {
            bool isEnd = i == border1.Count;
            bool isDiscontinuous = !isEnd && (Vector2Int.Distance(border1[i], border1[i - 1]) > 1.5f);

            if (isEnd || isDiscontinuous)
            {
                int segmentEnd = i - 1;
                int middle = (segmentStart + segmentEnd) / 2;

                var entrance1 = new ClusterEntrance
                {
                    Id = nextEntranceId++,
                    Position = border1[middle],
                    Cluster1 = c1,
                    Cluster2 = c2
                };

                var entrance2 = new ClusterEntrance
                {
                    Id = nextEntranceId++,
                    Position = border2[middle],
                    Cluster1 = c2,
                    Cluster2 = c1
                };

                entrance1.SymmetricEntranceId = entrance2.Id;
                entrance2.SymmetricEntranceId = entrance1.Id;

                c1.Entrances.Add(entrance1);
                c2.Entrances.Add(entrance2);

                AllEntrances.Add(entrance1);
                AllEntrances.Add(entrance2);

                // v10: Add to position lookup
                positionToEntrance[entrance1.Position] = entrance1;
                positionToEntrance[entrance2.Position] = entrance2;

                segmentStart = i;
            }
        }
    }

    private void BuildAbstractGraph()
    {
        // Create abstract node for each entrance
        for (int i = 0; i < AllEntrances.Count; i++)
        {
            var entrance = AllEntrances[i];

            var node = new AbstractNode
            {
                Id = nextAbstractNodeId++,
                Position = entrance.Position,
                Cluster = entrance.Cluster1,
                IsTemporary = false,
                EntranceId = entrance.Id
            };

            AbstractNodes[node.Id] = node;
            entranceToNodeId[entrance.Id] = node.Id;
        }

        // Connect symmetric entrances (inter-cluster edges)
        for (int i = 0; i < AllEntrances.Count; i += 2)
        {
            var e1 = AllEntrances[i];
            var e2 = AllEntrances[i + 1];

            if (entranceToNodeId.TryGetValue(e1.Id, out int nodeId1) &&
                entranceToNodeId.TryGetValue(e2.Id, out int nodeId2))
            {
                float distance = Vector2Int.Distance(e1.Position, e2.Position);
                AbstractNodes[nodeId1].Connections[nodeId2] = distance;
                AbstractNodes[nodeId2].Connections[nodeId1] = distance;
            }
        }
    }

    private void PrecomputeIntraClusterPaths()
    {
        foreach (var cluster in Clusters)
        {
            if (cluster.Entrances.Count < 2) continue;

            for (int i = 0; i < cluster.Entrances.Count; i++)
            {
                for (int j = i + 1; j < cluster.Entrances.Count; j++)
                {
                    var e1 = cluster.Entrances[i];
                    var e2 = cluster.Entrances[j];

                    var path = lowLevelPathfinder.FindPath(e1.Position, e2.Position, lowLevelGrid);

                    if (path != null && path.Count > 0)
                    {
                        float distance = path.Count - 1;

                        // Store with consistent key ordering
                        var key = (Mathf.Min(e1.Id, e2.Id), Mathf.Max(e1.Id, e2.Id));
                        cluster.IntraClusterPaths[key] = new List<Vector2Int>(path);
                        cluster.IntraClusterDistances[(e1.Id, e2.Id)] = distance;
                        cluster.IntraClusterDistances[(e2.Id, e1.Id)] = distance;

                        // Connect in abstract graph
                        if (entranceToNodeId.TryGetValue(e1.Id, out int nodeId1) &&
                            entranceToNodeId.TryGetValue(e2.Id, out int nodeId2))
                        {
                            AbstractNodes[nodeId1].Connections[nodeId2] = distance;
                            AbstractNodes[nodeId2].Connections[nodeId1] = distance;
                        }
                    }
                }
            }
        }
    }

    public Cluster GetClusterAt(Vector2Int point)
    {
        int cx = point.x / ClusterSize;
        int cy = point.y / ClusterSize;

        if (cx >= 0 && cx < ClustersX && cy >= 0 && cy < ClustersY)
        {
            return Clusters[cx, cy];
        }

        return null;
    }

    /// <summary>
    /// v10: Get cached intra-cluster path if available
    /// </summary>
    public List<Vector2Int> GetCachedIntraClusterPath(Cluster cluster, int entranceId1, int entranceId2)
    {
        var key = (Mathf.Min(entranceId1, entranceId2), Mathf.Max(entranceId1, entranceId2));

        if (cluster.IntraClusterPaths.TryGetValue(key, out var path))
        {
            // Return copy to prevent modification
            var result = PathListPool.Get();

            // Check if path needs to be reversed
            if (path.Count > 0)
            {
                if (path[0] == GetEntrancePosition(entranceId1))
                {
                    result.AddRange(path);
                }
                else
                {
                    for (int i = path.Count - 1; i >= 0; i--)
                    {
                        result.Add(path[i]);
                    }
                }
            }

            return result;
        }

        return null;
    }

    private Vector2Int GetEntrancePosition(int entranceId)
    {
        if (entranceId >= 0 && entranceId < AllEntrances.Count)
        {
            return AllEntrances[entranceId].Position;
        }
        return new Vector2Int(-1, -1);
    }

    public int InsertTemporaryNode(Vector2Int position, Cluster cluster)
    {
        var node = new AbstractNode
        {
            Id = nextAbstractNodeId++,
            Position = position,
            Cluster = cluster,
            IsTemporary = true,
            EntranceId = -1
        };

        foreach (var entrance in cluster.Entrances)
        {
            var path = lowLevelPathfinder.FindPath(position, entrance.Position, lowLevelGrid);

            if (path != null && path.Count > 0)
            {
                float distance = path.Count - 1;

                if (entranceToNodeId.TryGetValue(entrance.Id, out int entranceNodeId))
                {
                    node.Connections[entranceNodeId] = distance;
                    AbstractNodes[entranceNodeId].Connections[node.Id] = distance;
                }
            }
        }

        AbstractNodes[node.Id] = node;
        return node.Id;
    }

    public void RemoveTemporaryNode(int nodeId)
    {
        if (!AbstractNodes.ContainsKey(nodeId)) return;

        var node = AbstractNodes[nodeId];
        if (!node.IsTemporary) return;

        foreach (var connectedId in node.Connections.Keys)
        {
            if (AbstractNodes.ContainsKey(connectedId))
            {
                AbstractNodes[connectedId].Connections.Remove(nodeId);
            }
        }

        AbstractNodes.Remove(nodeId);
    }

    /// <summary>
    /// v10: Get low-level path, using cache when possible
    /// </summary>
    public List<Vector2Int> GetLowLevelPath(Vector2Int from, Vector2Int to)
    {
        // Check if both points are entrances in same cluster
        if (positionToEntrance.TryGetValue(from, out var fromEntrance) &&
            positionToEntrance.TryGetValue(to, out var toEntrance))
        {
            // Check if they're in the same cluster
            if (fromEntrance.Cluster1 == toEntrance.Cluster1)
            {
                var cached = GetCachedIntraClusterPath(
                    fromEntrance.Cluster1,
                    fromEntrance.Id,
                    toEntrance.Id
                );

                if (cached != null)
                {
                    return cached;
                }
            }
        }

        // Fallback to fresh pathfinding
        return lowLevelPathfinder.FindPath(from, to, lowLevelGrid);
    }

    /// <summary>
    /// v10: Get entrance at position if exists
    /// </summary>
    public ClusterEntrance GetEntranceAt(Vector2Int position)
    {
        positionToEntrance.TryGetValue(position, out var entrance);
        return entrance;
    }

    /// <summary>
    /// v10: Get abstract node ID for entrance
    /// </summary>
    public int GetNodeIdForEntrance(int entranceId)
    {
        entranceToNodeId.TryGetValue(entranceId, out int nodeId);
        return nodeId;
    }
}