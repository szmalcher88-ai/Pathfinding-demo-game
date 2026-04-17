// IPathfinder.cs - FAZA 1: FUNDAMENT
// Clean interface for all pathfinding algorithms

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Interface for pathfinding algorithms.
/// Enables clean architecture, easy testing, and algorithm swapping.
/// </summary>
public interface IPathfinder
{
    /// <summary>
    /// Find path from start to goal on the given grid.
    /// </summary>
    /// <param name="start">Starting position in grid coordinates</param>
    /// <param name="goal">Goal position in grid coordinates</param>
    /// <param name="grid">The pathfinding grid</param>
    /// <returns>List of grid positions forming the path, or null if no path found</returns>
    List<Vector2Int> FindPath(Vector2Int start, Vector2Int goal, IPathfindingGrid grid);

    /// <summary>
    /// Algorithm name for debugging and UI
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Resets internal state (for reuse)
    /// </summary>
    void Reset();
}

/// <summary>
/// Interface for the pathfinding grid.
/// Abstracts grid access for testability.
/// </summary>
public interface IPathfindingGrid
{
    int Width { get; }
    int Height { get; }

    bool IsWalkable(Vector2Int position);
    bool IsValidPosition(Vector2Int position);

    List<Vector2Int> GetNeighbors(Vector2Int position);
    List<Vector2Int> GetAllDirectionNeighbors(Vector2Int position); // Including diagonals

    Vector2Int FindNearestWalkable(Vector2Int position);

    float GetMovementCost(Vector2Int from, Vector2Int to);
}

/// <summary>
/// Interface for local avoidance agents
/// </summary>
public interface IAvoidanceAgent
{
    Vector3 Position { get; }
    Vector3 Velocity { get; }
    float Radius { get; }
}