// ExperienceMap.cs - v10 OPTIMIZED
// Dynamic cost map with lazy decay (no per-frame iteration)

using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Experience Map - learns traversal costs from pathfinding results.
/// v10: Lazy decay eliminates O(n²) per-frame cost.
/// </summary>
public class ExperienceMap
{
    // Cost data
    private float[,] experienceCost;
    private int[,] visitCount;
    private float[,] lastUpdateTime;

    // Dimensions
    private int width;
    private int height;

    // Configuration
    private float learningRate = 0.15f;
    private float decayRate = 0.02f;  // Per second
    private float minCost = 0.5f;
    private float maxCost = 5.0f;
    private float defaultCost = 1.0f;

    // Statistics
    public int TotalUpdates { get; private set; }
    public int PositiveUpdates { get; private set; }
    public int NegativeUpdates { get; private set; }
    public float AverageCost { get; private set; }

    // Events
    public System.Action<Vector2Int, float, float> OnCostChanged;

    // v10: Track dirty cells for efficient average calculation
    private bool averageDirty = true;
    private float cachedAverageCost = 1.0f;

    public ExperienceMap(int width, int height)
    {
        this.width = width;
        this.height = height;
        Initialize();
    }

    public void Initialize()
    {
        experienceCost = new float[width, height];
        visitCount = new int[width, height];
        lastUpdateTime = new float[width, height];

        float currentTime = Time.time;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                experienceCost[x, y] = defaultCost;
                visitCount[x, y] = 0;
                lastUpdateTime[x, y] = currentTime;
            }
        }

        TotalUpdates = 0;
        PositiveUpdates = 0;
        NegativeUpdates = 0;
        cachedAverageCost = defaultCost;
        averageDirty = false;
    }

    public void Resize(int newWidth, int newHeight)
    {
        width = newWidth;
        height = newHeight;
        Initialize();
    }

    /// <summary>
    /// v10: Get cost with LAZY DECAY (computed on read, not per-frame)
    /// </summary>
    public float GetCost(Vector2Int position)
    {
        if (!IsValidPosition(position)) return maxCost;
        return GetCost(position.x, position.y);
    }

    /// <summary>
    /// v10: Get cost with LAZY DECAY
    /// </summary>
    public float GetCost(int x, int y)
    {
        if (x < 0 || x >= width || y < 0 || y >= height) return maxCost;

        float rawCost = experienceCost[x, y];
        float lastUpdate = lastUpdateTime[x, y];
        float timeSinceUpdate = Time.time - lastUpdate;

        // Apply decay lazily
        if (timeSinceUpdate > 0.1f) // Only decay if significant time passed
        {
            float decayFactor = Mathf.Exp(-decayRate * timeSinceUpdate);
            float decayedCost = Mathf.Lerp(defaultCost, rawCost, decayFactor);
            return Mathf.Clamp(decayedCost, minCost, maxCost);
        }

        return rawCost;
    }

    /// <summary>
    /// Update experience after successful path traversal
    /// </summary>
    public void UpdateFromSuccess(List<Vector2Int> path, float actualTime, float expectedTime)
    {
        if (path == null || path.Count == 0) return;

        float performanceRatio = expectedTime / Mathf.Max(actualTime, 0.001f);
        performanceRatio = Mathf.Clamp(performanceRatio, 0.5f, 2.0f);

        bool isPositive = performanceRatio >= 1.0f;
        float currentTime = Time.time;

        foreach (var pos in path)
        {
            if (!IsValidPosition(pos)) continue;

            float oldCost = experienceCost[pos.x, pos.y];
            float costChange;

            if (isPositive)
            {
                costChange = -learningRate * (performanceRatio - 1.0f);
                PositiveUpdates++;
            }
            else
            {
                costChange = learningRate * (1.0f - performanceRatio);
                NegativeUpdates++;
            }

            float newCost = Mathf.Clamp(oldCost + costChange, minCost, maxCost);
            experienceCost[pos.x, pos.y] = newCost;
            visitCount[pos.x, pos.y]++;
            lastUpdateTime[pos.x, pos.y] = currentTime;

            TotalUpdates++;
            averageDirty = true;

            if (Mathf.Abs(newCost - oldCost) > 0.01f)
            {
                OnCostChanged?.Invoke(pos, oldCost, newCost);
            }
        }
    }

    /// <summary>
    /// Update experience after failed pathfinding
    /// </summary>
    public void UpdateFromFailure(List<Vector2Int> failedPositions)
    {
        if (failedPositions == null) return;

        float currentTime = Time.time;

        foreach (var pos in failedPositions)
        {
            if (!IsValidPosition(pos)) continue;

            float oldCost = experienceCost[pos.x, pos.y];
            float newCost = Mathf.Min(oldCost * 1.5f, maxCost);

            experienceCost[pos.x, pos.y] = newCost;
            visitCount[pos.x, pos.y]++;
            lastUpdateTime[pos.x, pos.y] = currentTime;

            TotalUpdates++;
            NegativeUpdates++;
            averageDirty = true;

            OnCostChanged?.Invoke(pos, oldCost, newCost);
        }
    }

    /// <summary>
    /// Update when path is blocked
    /// </summary>
    public void UpdateFromBlocked(Vector2Int blockedPosition)
    {
        if (!IsValidPosition(blockedPosition)) return;

        float oldCost = experienceCost[blockedPosition.x, blockedPosition.y];
        float newCost = Mathf.Min(oldCost + 0.5f, maxCost);

        experienceCost[blockedPosition.x, blockedPosition.y] = newCost;
        lastUpdateTime[blockedPosition.x, blockedPosition.y] = Time.time;

        TotalUpdates++;
        NegativeUpdates++;
        averageDirty = true;

        OnCostChanged?.Invoke(blockedPosition, oldCost, newCost);
    }

    /// <summary>
    /// v10: REMOVED ApplyDecay() - now uses lazy decay in GetCost()
    /// This method is kept for compatibility but does nothing
    /// </summary>
    [System.Obsolete("Decay is now computed lazily in GetCost(). This method does nothing.")]
    public void ApplyDecay(float deltaTime)
    {
        // No-op - decay is now lazy
    }

    /// <summary>
    /// Get average cost along a line
    /// </summary>
    public float GetAverageCostAlongLine(Vector2Int start, Vector2Int end, int samples = 10)
    {
        if (samples <= 0) samples = 1;

        float totalCost = 0f;
        int validSamples = 0;

        for (int i = 0; i <= samples; i++)
        {
            float t = (float)i / samples;
            int x = Mathf.RoundToInt(Mathf.Lerp(start.x, end.x, t));
            int y = Mathf.RoundToInt(Mathf.Lerp(start.y, end.y, t));

            if (x >= 0 && x < width && y >= 0 && y < height)
            {
                totalCost += GetCost(x, y); // Uses lazy decay
                validSamples++;
            }
        }

        return validSamples > 0 ? totalCost / validSamples : defaultCost;
    }

    /// <summary>
    /// Get normalized average cost (0-1 range)
    /// </summary>
    public float GetNormalizedAverageCost(Vector2Int start, Vector2Int end)
    {
        float avgCost = GetAverageCostAlongLine(start, end);
        return Mathf.InverseLerp(minCost, maxCost, avgCost);
    }

    public int GetVisitCount(Vector2Int position)
    {
        if (!IsValidPosition(position)) return 0;
        return visitCount[position.x, position.y];
    }

    public float GetTimeSinceUpdate(Vector2Int position)
    {
        if (!IsValidPosition(position)) return float.MaxValue;
        return Time.time - lastUpdateTime[position.x, position.y];
    }

    public string GetStatistics()
    {
        return $"Updates: {TotalUpdates} (+{PositiveUpdates}/-{NegativeUpdates}) | Avg Cost: {GetAverageCostCached():F2}";
    }

    /// <summary>
    /// Get cached average (only recalculates when dirty)
    /// </summary>
    private float GetAverageCostCached()
    {
        if (!averageDirty) return cachedAverageCost;

        float total = 0f;
        int count = width * height;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                total += GetCost(x, y);
            }
        }

        cachedAverageCost = total / count;
        averageDirty = false;
        AverageCost = cachedAverageCost;

        return cachedAverageCost;
    }

    public float[,] GetCostData()
    {
        return experienceCost;
    }

    public (float min, float max) GetCostRange()
    {
        float min = float.MaxValue;
        float max = float.MinValue;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                float cost = GetCost(x, y);
                if (cost < min) min = cost;
                if (cost > max) max = cost;
            }
        }

        return (min, max);
    }

    private bool IsValidPosition(Vector2Int pos)
    {
        return pos.x >= 0 && pos.x < width && pos.y >= 0 && pos.y < height;
    }
}