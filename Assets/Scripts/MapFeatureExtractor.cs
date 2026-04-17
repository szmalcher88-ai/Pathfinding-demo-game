// MapFeatureExtractor.cs - v10 OPTIMIZED
// Zero-allocation feature extraction

using UnityEngine;

/// <summary>
/// Extracts map features for adaptive pathfinding algorithm selection.
/// v10: Added ExtractInto() for zero-allocation extraction.
/// </summary>
public static class MapFeatureExtractor
{
    /// <summary>
    /// v10: Extract features into existing array (zero allocation)
    /// </summary>
    public static void ExtractInto(float[] output, bool[,] grid, Vector2Int start, Vector2Int end, ExperienceMap experienceMap = null)
    {
        if (output == null || output.Length < 4)
        {
            throw new System.ArgumentException("Output array must have at least 4 elements");
        }

        int width = grid.GetLength(0);
        int height = grid.GetLength(1);

        // Feature 1: Local obstacle density around start
        output[0] = CalculateLocalDensity(grid, start, 5);

        // Feature 2: Normalized distance to goal
        float maxDistance = Mathf.Sqrt(width * width + height * height);
        float distance = Vector2Int.Distance(start, end);
        output[1] = distance / maxDistance;

        // Feature 3: Open space along straight-line path
        output[2] = CalculateOpenSpaceRatio(grid, start, end);

        // Feature 4: Experience-based cost
        output[3] = experienceMap != null
            ? experienceMap.GetNormalizedAverageCost(start, end)
            : 0.5f;
    }

    /// <summary>
    /// Original method for backward compatibility (allocates new array)
    /// </summary>
    public static float[] Extract(bool[,] grid, Vector2Int start, Vector2Int end, ExperienceMap experienceMap = null)
    {
        float[] result = new float[4];
        ExtractInto(result, grid, start, end, experienceMap);
        return result;
    }

    /// <summary>
    /// Original 3-feature extraction (backward compatibility)
    /// </summary>
    public static float[] Extract(bool[,] grid, Vector2Int start, Vector2Int end)
    {
        return Extract(grid, start, end, null);
    }

    private static float CalculateLocalDensity(bool[,] grid, Vector2Int center, int radius)
    {
        int width = grid.GetLength(0);
        int height = grid.GetLength(1);
        int obstacles = 0;
        int total = 0;

        int minX = Mathf.Max(0, center.x - radius);
        int maxX = Mathf.Min(width - 1, center.x + radius);
        int minY = Mathf.Max(0, center.y - radius);
        int maxY = Mathf.Min(height - 1, center.y + radius);

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                total++;
                if (!grid[x, y]) obstacles++;
            }
        }

        return total > 0 ? (float)obstacles / total : 0f;
    }

    private static float CalculateOpenSpaceRatio(bool[,] grid, Vector2Int start, Vector2Int end)
    {
        int width = grid.GetLength(0);
        int height = grid.GetLength(1);
        int samples = 10;
        int openCount = 0;

        for (int i = 0; i <= samples; i++)
        {
            float t = (float)i / samples;
            int x = Mathf.RoundToInt(Mathf.Lerp(start.x, end.x, t));
            int y = Mathf.RoundToInt(Mathf.Lerp(start.y, end.y, t));

            if (x >= 0 && x < width && y >= 0 && y < height)
            {
                int localOpen = 0;
                int localTotal = 0;

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int nx = x + dx;
                        int ny = y + dy;

                        if (nx >= 0 && nx < width && ny >= 0 && ny < height)
                        {
                            localTotal++;
                            if (grid[nx, ny]) localOpen++;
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
}