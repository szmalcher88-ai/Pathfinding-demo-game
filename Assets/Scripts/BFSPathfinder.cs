// BFSPathfinder.cs - FAZA 1: FUNDAMENT
// BFS implementation using IPathfinder interface

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Breadth-First Search pathfinding algorithm.
/// Optimal for unweighted graphs, guarantees shortest path by number of steps.
/// Best for short distances or when all moves have equal cost.
/// </summary>
public class BFSPathfinder : IPathfinder
{
    public string Name => "BFS";

    private Queue<Vector2Int> queue;
    private Dictionary<Vector2Int, Vector2Int> cameFrom;

    public BFSPathfinder()
    {
        queue = new Queue<Vector2Int>();
        cameFrom = new Dictionary<Vector2Int, Vector2Int>();
    }

    public void Reset()
    {
        queue.Clear();
        cameFrom.Clear();
    }

    public List<Vector2Int> FindPath(Vector2Int start, Vector2Int goal, IPathfindingGrid grid)
    {
        Reset();

        queue.Enqueue(start);
        cameFrom[start] = new Vector2Int(-1, -1);

        int iterations = 0;
        int maxIterations = grid.Width * grid.Height * 2;

        while (queue.Count > 0 && iterations < maxIterations)
        {
            iterations++;

            Vector2Int current = queue.Dequeue();

            if (current == goal)
            {
                return ReconstructPath(start, goal);
            }

            foreach (Vector2Int neighbor in grid.GetNeighbors(current))
            {
                if (!cameFrom.ContainsKey(neighbor))
                {
                    queue.Enqueue(neighbor);
                    cameFrom[neighbor] = current;
                }
            }
        }

        return null; // No path found
    }

    private List<Vector2Int> ReconstructPath(Vector2Int start, Vector2Int goal)
    {
        var path = new List<Vector2Int>();
        Vector2Int current = goal;
        int safety = 0;

        while (current != new Vector2Int(-1, -1) && safety < 10000)
        {
            safety++;
            path.Add(current);
            current = cameFrom[current];
        }

        path.Reverse();
        return path;
    }
}