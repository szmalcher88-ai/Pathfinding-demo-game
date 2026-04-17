// SpatialHashGrid.cs - OPTIMIZATION
// O(1) spatial queries for local avoidance

using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Spatial hash grid for efficient neighbor queries.
/// Reduces GetNearbyAgents from O(n²) to O(k) where k = nearby agents.
/// </summary>
public class SpatialHashGrid
{
    private float cellSize;
    private Dictionary<long, List<PathfindingDemo>> cells;
    private Dictionary<PathfindingDemo, long> agentCells;

    // Object pool for cell lists
    private Stack<List<PathfindingDemo>> listPool;

    // Cached results to avoid allocations
    private List<PathfindingDemo> queryResults;

    public int TotalCells => cells.Count;
    public int TotalAgents => agentCells.Count;

    public SpatialHashGrid(float cellSize = 3f)
    {
        this.cellSize = cellSize;
        cells = new Dictionary<long, List<PathfindingDemo>>();
        agentCells = new Dictionary<PathfindingDemo, long>();
        listPool = new Stack<List<PathfindingDemo>>();
        queryResults = new List<PathfindingDemo>(32);
    }

    /// <summary>
    /// Register an agent in the grid
    /// </summary>
    public void AddAgent(PathfindingDemo agent)
    {
        if (agent == null) return;
        if (agentCells.ContainsKey(agent)) return;

        long cellKey = GetCellKey(agent.Position);
        AddToCell(cellKey, agent);
        agentCells[agent] = cellKey;
    }

    /// <summary>
    /// Remove an agent from the grid
    /// </summary>
    public void RemoveAgent(PathfindingDemo agent)
    {
        if (agent == null) return;
        if (!agentCells.TryGetValue(agent, out long cellKey)) return;

        RemoveFromCell(cellKey, agent);
        agentCells.Remove(agent);
    }

    /// <summary>
    /// Update agent position (call when agent moves)
    /// </summary>
    public void UpdateAgent(PathfindingDemo agent)
    {
        if (agent == null) return;

        long newCellKey = GetCellKey(agent.Position);

        if (agentCells.TryGetValue(agent, out long oldCellKey))
        {
            if (oldCellKey == newCellKey) return; // Same cell, no update needed

            RemoveFromCell(oldCellKey, agent);
        }

        AddToCell(newCellKey, agent);
        agentCells[agent] = newCellKey;
    }

    /// <summary>
    /// Get all agents within radius of position (returns cached list - do not store!)
    /// </summary>
    public List<PathfindingDemo> GetNearby(Vector3 position, float radius)
    {
        queryResults.Clear();

        int minX = Mathf.FloorToInt((position.x - radius) / cellSize);
        int maxX = Mathf.CeilToInt((position.x + radius) / cellSize);
        int minZ = Mathf.FloorToInt((position.z - radius) / cellSize);
        int maxZ = Mathf.CeilToInt((position.z + radius) / cellSize);

        float radiusSqr = radius * radius;

        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                long key = GetCellKey(x, z);

                if (cells.TryGetValue(key, out var cellAgents))
                {
                    for (int i = 0; i < cellAgents.Count; i++)
                    {
                        var agent = cellAgents[i];
                        if (agent == null) continue;

                        float distSqr = (position - agent.Position).sqrMagnitude;
                        if (distSqr <= radiusSqr)
                        {
                            queryResults.Add(agent);
                        }
                    }
                }
            }
        }

        return queryResults;
    }

    /// <summary>
    /// Get nearby agents excluding self (most common use case)
    /// </summary>
    public List<PathfindingDemo> GetNearbyExcluding(Vector3 position, float radius, PathfindingDemo exclude)
    {
        var nearby = GetNearby(position, radius);
        nearby.Remove(exclude);
        return nearby;
    }

    /// <summary>
    /// Clear all agents from grid
    /// </summary>
    public void Clear()
    {
        foreach (var cell in cells.Values)
        {
            cell.Clear();
            listPool.Push(cell);
        }
        cells.Clear();
        agentCells.Clear();
    }

    // ===== PRIVATE HELPERS =====

    private void AddToCell(long cellKey, PathfindingDemo agent)
    {
        if (!cells.TryGetValue(cellKey, out var cellList))
        {
            cellList = listPool.Count > 0 ? listPool.Pop() : new List<PathfindingDemo>(8);
            cells[cellKey] = cellList;
        }

        cellList.Add(agent);
    }

    private void RemoveFromCell(long cellKey, PathfindingDemo agent)
    {
        if (cells.TryGetValue(cellKey, out var cellList))
        {
            cellList.Remove(agent);

            // Return empty list to pool
            if (cellList.Count == 0)
            {
                cells.Remove(cellKey);
                listPool.Push(cellList);
            }
        }
    }

    private long GetCellKey(Vector3 pos)
    {
        int x = Mathf.FloorToInt(pos.x / cellSize);
        int z = Mathf.FloorToInt(pos.z / cellSize);
        return GetCellKey(x, z);
    }

    private long GetCellKey(int x, int z)
    {
        // Combine x and z into single long key
        return ((long)x << 32) | (uint)z;
    }
}