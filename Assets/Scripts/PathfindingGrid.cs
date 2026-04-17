// PathfindingGrid.cs - v10 OPTIMIZED
// Grid implementation with Experience Map integration

using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Concrete implementation of IPathfindingGrid.
/// v10: Integrated Experience Map for dynamic costs.
/// </summary>
public class PathfindingGrid : IPathfindingGrid
{
    private Func<bool[,]> gridAccessor;
    private int width;
    private int height;

    // v10: Experience Map integration
    private ExperienceMap experienceMap;
    private bool useExperienceCosts = true;

    // Cached directions
    private static readonly Vector2Int[] CardinalDirections = {
        Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left
    };

    private static readonly Vector2Int[] AllDirections = {
        new Vector2Int(0, 1),   // N
        new Vector2Int(1, 1),   // NE
        new Vector2Int(1, 0),   // E
        new Vector2Int(1, -1),  // SE
        new Vector2Int(0, -1),  // S
        new Vector2Int(-1, -1), // SW
        new Vector2Int(-1, 0),  // W
        new Vector2Int(-1, 1)   // NW
    };

    // Cached neighbor list to reduce allocations
    private List<Vector2Int> cachedNeighbors = new List<Vector2Int>(8);

    public int Width => width;
    public int Height => height;

    public PathfindingGrid(Func<bool[,]> gridAccessor, int width, int height)
    {
        this.gridAccessor = gridAccessor;
        this.width = width;
        this.height = height;
    }

    public void UpdateGridReference(Func<bool[,]> newAccessor)
    {
        this.gridAccessor = newAccessor;
    }

    public void UpdateDimensions(int newWidth, int newHeight)
    {
        this.width = newWidth;
        this.height = newHeight;
    }

    /// <summary>
    /// v10: Set experience map for dynamic costs
    /// </summary>
    public void SetExperienceMap(ExperienceMap map)
    {
        this.experienceMap = map;
    }

    /// <summary>
    /// v10: Enable/disable experience-based costs
    /// </summary>
    public void SetUseExperienceCosts(bool use)
    {
        this.useExperienceCosts = use;
    }

    public bool IsValidPosition(Vector2Int position)
    {
        return position.x >= 0 && position.x < width &&
               position.y >= 0 && position.y < height;
    }

    public bool IsWalkable(Vector2Int position)
    {
        if (!IsValidPosition(position)) return false;
        var grid = gridAccessor();
        if (grid == null) return false;
        return grid[position.x, position.y];
    }

    public List<Vector2Int> GetNeighbors(Vector2Int position)
    {
        cachedNeighbors.Clear();

        foreach (var dir in CardinalDirections)
        {
            Vector2Int neighbor = position + dir;
            if (IsWalkable(neighbor))
            {
                cachedNeighbors.Add(neighbor);
            }
        }

        return cachedNeighbors;
    }

    public List<Vector2Int> GetAllDirectionNeighbors(Vector2Int position)
    {
        cachedNeighbors.Clear();

        foreach (var dir in AllDirections)
        {
            Vector2Int neighbor = position + dir;
            if (!IsWalkable(neighbor)) continue;

            // For diagonals, check corner cutting
            if (dir.x != 0 && dir.y != 0)
            {
                bool horizontalFree = IsWalkable(position + new Vector2Int(dir.x, 0));
                bool verticalFree = IsWalkable(position + new Vector2Int(0, dir.y));

                if (!horizontalFree && !verticalFree) continue;
            }

            cachedNeighbors.Add(neighbor);
        }

        return cachedNeighbors;
    }

    public Vector2Int FindNearestWalkable(Vector2Int position)
    {
        if (IsWalkable(position)) return position;

        Queue<Vector2Int> queue = new Queue<Vector2Int>();
        HashSet<Vector2Int> visited = new HashSet<Vector2Int>();

        queue.Enqueue(position);
        visited.Add(position);

        int maxIterations = width * height;
        int iterations = 0;

        while (queue.Count > 0 && iterations < maxIterations)
        {
            iterations++;
            Vector2Int current = queue.Dequeue();

            if (IsWalkable(current)) return current;

            foreach (var dir in CardinalDirections)
            {
                Vector2Int next = current + dir;
                if (!visited.Contains(next) && IsValidPosition(next))
                {
                    queue.Enqueue(next);
                    visited.Add(next);
                }
            }
        }

        return new Vector2Int(-1, -1);
    }

    /// <summary>
    /// v10: Get movement cost WITH Experience Map integration
    /// </summary>
    public float GetMovementCost(Vector2Int from, Vector2Int to)
    {
        // Base cost: 1 for cardinal, sqrt(2) for diagonal
        Vector2Int diff = to - from;
        float baseCost = (diff.x != 0 && diff.y != 0) ? 1.41421356f : 1f;

        // v10: Apply experience-based cost modifier
        if (useExperienceCosts && experienceMap != null)
        {
            float expCost = experienceMap.GetCost(to);
            baseCost *= expCost;
        }

        return baseCost;
    }

    /// <summary>
    /// Check if there's a clear line of sight between two points
    /// </summary>
    public bool HasLineOfSight(Vector2Int from, Vector2Int to)
    {
        int x0 = from.x;
        int y0 = from.y;
        int x1 = to.x;
        int y1 = to.y;

        int dx = Mathf.Abs(x1 - x0);
        int dy = Mathf.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;
        int err = dx - dy;

        while (true)
        {
            if (!IsWalkable(new Vector2Int(x0, y0)))
            {
                return false;
            }

            if (x0 == x1 && y0 == y1) break;

            int e2 = 2 * err;

            if (e2 > -dy)
            {
                err -= dy;
                x0 += sx;
            }

            if (e2 < dx)
            {
                err += dx;
                y0 += sy;
            }
        }

        return true;
    }

    public Vector2Int WorldToGrid(Vector3 worldPos)
    {
        return new Vector2Int(
            Mathf.Clamp(Mathf.RoundToInt(worldPos.x), 0, width - 1),
            Mathf.Clamp(Mathf.RoundToInt(worldPos.z), 0, height - 1)
        );
    }

    public Vector3 GridToWorld(Vector2Int gridPos)
    {
        return new Vector3(gridPos.x, 0.5f, gridPos.y);
    }
}