// PathSmoother.cs - FAZA 1: FUNDAMENT
// Line-of-sight based path smoothing

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Path smoothing system using line-of-sight checks.
/// Removes unnecessary waypoints while maintaining path validity.
/// </summary>
public class PathSmoother
{
    private IPathfindingGrid grid;
    private int maxIterations;

    // Statistics
    public int LastOriginalCount { get; private set; }
    public int LastSmoothedCount { get; private set; }
    public float LastReductionPercent => LastOriginalCount > 0
        ? 100f * (1f - (float)LastSmoothedCount / LastOriginalCount)
        : 0f;

    public PathSmoother(IPathfindingGrid grid, int maxIterations = 2)
    {
        this.grid = grid;
        this.maxIterations = maxIterations;
    }

    /// <summary>
    /// Smooth a path by removing unnecessary waypoints.
    /// Uses line-of-sight checks to determine if points can be skipped.
    /// </summary>
    /// <param name="originalPath">Original path in world coordinates</param>
    /// <returns>Smoothed path with fewer waypoints</returns>
    public List<Vector3> SmoothPath(List<Vector3> originalPath)
    {
        if (originalPath == null || originalPath.Count <= 2)
        {
            LastOriginalCount = originalPath?.Count ?? 0;
            LastSmoothedCount = LastOriginalCount;
            return originalPath;
        }

        LastOriginalCount = originalPath.Count;

        List<Vector3> smoothed = new List<Vector3>(originalPath);

        // Multiple iterations for better results
        for (int iteration = 0; iteration < maxIterations; iteration++)
        {
            smoothed = SmoothIteration(smoothed);

            // Stop if we can't reduce further
            if (smoothed.Count <= 2) break;
        }

        LastSmoothedCount = smoothed.Count;
        return smoothed;
    }

    /// <summary>
    /// Single smoothing iteration using greedy line-of-sight algorithm
    /// </summary>
    private List<Vector3> SmoothIteration(List<Vector3> path)
    {
        if (path.Count <= 2) return path;

        List<Vector3> result = new List<Vector3>();
        result.Add(path[0]); // Always keep start

        int current = 0;

        while (current < path.Count - 1)
        {
            // Find furthest visible point from current
            int furthest = current + 1;

            for (int i = path.Count - 1; i > current + 1; i--)
            {
                if (HasLineOfSight(path[current], path[i]))
                {
                    furthest = i;
                    break;
                }
            }

            result.Add(path[furthest]);
            current = furthest;
        }

        return result;
    }

    /// <summary>
    /// Check if there's a clear line of sight between two world positions
    /// </summary>
    private bool HasLineOfSight(Vector3 from, Vector3 to)
    {
        // Convert to grid coordinates
        Vector2Int fromGrid = WorldToGrid(from);
        Vector2Int toGrid = WorldToGrid(to);

        // Use Bresenham's line algorithm with some margin
        return HasLineOfSightGrid(fromGrid, toGrid);
    }

    /// <summary>
    /// Grid-based line of sight using Bresenham's algorithm
    /// </summary>
    private bool HasLineOfSightGrid(Vector2Int from, Vector2Int to)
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

        int iterations = 0;
        int maxIter = dx + dy + 10; // Safety limit

        while (iterations < maxIter)
        {
            iterations++;

            // Check current cell
            if (!grid.IsWalkable(new Vector2Int(x0, y0)))
            {
                return false;
            }

            // Check adjacent cells for diagonal movement (prevent corner cutting)
            if (x0 != x1 && y0 != y1)
            {
                // Moving diagonally - check both adjacent cells
                if (!grid.IsWalkable(new Vector2Int(x0 + sx, y0)) &&
                    !grid.IsWalkable(new Vector2Int(x0, y0 + sy)))
                {
                    return false; // Would cut through corner
                }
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

    /// <summary>
    /// Alternative smoothing: Catmull-Rom spline interpolation
    /// Creates a smoother curve through waypoints (visual only, not for collision)
    /// </summary>
    public List<Vector3> CreateSplinePath(List<Vector3> waypoints, int segmentsPerPoint = 5)
    {
        if (waypoints == null || waypoints.Count < 2)
        {
            return waypoints;
        }

        List<Vector3> splinePath = new List<Vector3>();

        for (int i = 0; i < waypoints.Count - 1; i++)
        {
            Vector3 p0 = waypoints[Mathf.Max(0, i - 1)];
            Vector3 p1 = waypoints[i];
            Vector3 p2 = waypoints[Mathf.Min(waypoints.Count - 1, i + 1)];
            Vector3 p3 = waypoints[Mathf.Min(waypoints.Count - 1, i + 2)];

            for (int j = 0; j < segmentsPerPoint; j++)
            {
                float t = (float)j / segmentsPerPoint;
                Vector3 point = CatmullRomPoint(p0, p1, p2, p3, t);
                splinePath.Add(point);
            }
        }

        // Add final point
        splinePath.Add(waypoints[waypoints.Count - 1]);

        return splinePath;
    }

    /// <summary>
    /// Catmull-Rom spline interpolation
    /// </summary>
    private Vector3 CatmullRomPoint(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;

        return 0.5f * (
            (2f * p1) +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3
        );
    }

    /// <summary>
    /// Funnel algorithm for string-pulling (advanced smoothing)
    /// More accurate than simple line-of-sight for navigation meshes
    /// </summary>
    public List<Vector3> FunnelSmooth(List<Vector3> path)
    {
        if (path == null || path.Count <= 2) return path;

        List<Vector3> result = new List<Vector3>();
        result.Add(path[0]);

        Vector3 portalApex = path[0];
        Vector3 portalLeft = path[0];
        Vector3 portalRight = path[0];

        int apexIndex = 0;
        int leftIndex = 0;
        int rightIndex = 0;

        for (int i = 1; i < path.Count; i++)
        {
            Vector3 left = path[i];
            Vector3 right = path[i];

            // Update right vertex
            if (TriangleArea2D(portalApex, portalRight, right) <= 0f)
            {
                if (portalApex == portalRight || TriangleArea2D(portalApex, portalLeft, right) > 0f)
                {
                    portalRight = right;
                    rightIndex = i;
                }
                else
                {
                    result.Add(portalLeft);
                    portalApex = portalLeft;
                    apexIndex = leftIndex;

                    portalLeft = portalApex;
                    portalRight = portalApex;
                    leftIndex = apexIndex;
                    rightIndex = apexIndex;

                    i = apexIndex;
                    continue;
                }
            }

            // Update left vertex
            if (TriangleArea2D(portalApex, portalLeft, left) >= 0f)
            {
                if (portalApex == portalLeft || TriangleArea2D(portalApex, portalRight, left) < 0f)
                {
                    portalLeft = left;
                    leftIndex = i;
                }
                else
                {
                    result.Add(portalRight);
                    portalApex = portalRight;
                    apexIndex = rightIndex;

                    portalLeft = portalApex;
                    portalRight = portalApex;
                    leftIndex = apexIndex;
                    rightIndex = apexIndex;

                    i = apexIndex;
                    continue;
                }
            }
        }

        // Add last point
        if (result.Count == 0 || result[result.Count - 1] != path[path.Count - 1])
        {
            result.Add(path[path.Count - 1]);
        }

        return result;
    }

    /// <summary>
    /// Calculate signed area of 2D triangle (for funnel algorithm)
    /// </summary>
    private float TriangleArea2D(Vector3 a, Vector3 b, Vector3 c)
    {
        return (c.x - a.x) * (b.z - a.z) - (b.x - a.x) * (c.z - a.z);
    }

    private Vector2Int WorldToGrid(Vector3 worldPos)
    {
        return new Vector2Int(
            Mathf.RoundToInt(worldPos.x),
            Mathf.RoundToInt(worldPos.z)
        );
    }
}