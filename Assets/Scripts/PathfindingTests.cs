// PathfindingTests.cs - Real Pathfinding Test

using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using Debug = UnityEngine.Debug;

public class PathfindingTests : MonoBehaviour
{
    void Start()
    {
        TestLinUCBWithRealPathfinding();
    }

    void TestLinUCBWithRealPathfinding()
    {
        Debug.Log("========================================");
        Debug.Log("   LinUCB REAL PATHFINDING TEST");
        Debug.Log("========================================");

        // Create test grid
        bool[,] grid = CreateMixedGrid(50, 50);
        var pathGrid = new PathfindingGrid(() => grid, 50, 50);

        // Create pathfinders
        var pathfinders = new Dictionary<PathfindingAlgorithm, IPathfinder>
        {
            { PathfindingAlgorithm.AStar, new AStarPathfinder() },
            { PathfindingAlgorithm.BFS, new BFSPathfinder() },
            { PathfindingAlgorithm.JPS, new JPSPathfinder() }
        };

        // Create selector
        var selector = new AlgorithmSelector();
        selector.CurrentMode = AlgorithmSelector.Mode.LinUCB;

        // Generate test cases
        var testCases = GenerateTestCases(grid, 100);

        Debug.Log($"Generated {testCases.Count} valid test cases");
        Debug.Log("--- TRAINING PHASE ---");

        // Training: Run each test case, measure actual time, update LinUCB
        float totalLinUCBTime = 0f;
        float totalBestPossibleTime = 0f;
        int trainingPaths = 0;

        foreach (var (start, end) in testCases)
        {
            // Extract features
            float[] features = MapFeatureExtractor.Extract(grid, start, end, null);

            // LinUCB selects
            var selected = selector.Select(features);

            // Measure actual time for selected algorithm
            var sw = Stopwatch.StartNew();
            var path = pathfinders[selected].FindPath(start, end, pathGrid);
            sw.Stop();
            float selectedTime = (float)sw.Elapsed.TotalMilliseconds;

            // Measure time for all algorithms to find best possible
            float bestTime = float.MaxValue;
            foreach (var pf in pathfinders)
            {
                sw.Restart();
                pf.Value.FindPath(start, end, pathGrid);
                sw.Stop();
                float time = (float)sw.Elapsed.TotalMilliseconds;
                if (time < bestTime) bestTime = time;
            }

            // Update LinUCB with actual reward
            float reward = -selectedTime;
            selector.Update(selected, features, reward);

            totalLinUCBTime += selectedTime;
            totalBestPossibleTime += bestTime;
            trainingPaths++;
        }

        float trainingRegret = totalLinUCBTime - totalBestPossibleTime;
        Debug.Log($"Training complete: {trainingPaths} paths");
        Debug.Log($"Training regret: {trainingRegret:F2}ms total");

        Debug.Log("--- TESTING PHASE (fresh test cases) ---");

        // Generate new test cases for testing
        var freshTestCases = GenerateTestCases(grid, 50);

        float testLinUCBTime = 0f;
        float testBestTime = 0f;
        float testWorstTime = 0f;
        int[] selectionCounts = new int[4];

        foreach (var (start, end) in freshTestCases)
        {
            float[] features = MapFeatureExtractor.Extract(grid, start, end, null);
            var selected = selector.Select(features);
            selectionCounts[(int)selected]++;

            // Measure times
            var sw = Stopwatch.StartNew();
            pathfinders[selected].FindPath(start, end, pathGrid);
            sw.Stop();
            float selectedTime = (float)sw.Elapsed.TotalMilliseconds;

            float bestTime = float.MaxValue;
            float worstTime = 0f;
            foreach (var pf in pathfinders)
            {
                sw.Restart();
                pf.Value.FindPath(start, end, pathGrid);
                sw.Stop();
                float time = (float)sw.Elapsed.TotalMilliseconds;
                if (time < bestTime) bestTime = time;
                if (time > worstTime) worstTime = time;
            }

            testLinUCBTime += selectedTime;
            testBestTime += bestTime;
            testWorstTime += worstTime;
        }

        Debug.Log("--- RESULTS ---");
        Debug.Log($"Selection distribution: A*={selectionCounts[0]}, BFS={selectionCounts[1]}, JPS={selectionCounts[2]}");
        Debug.Log($"LinUCB total time: {testLinUCBTime:F2}ms");
        Debug.Log($"Best possible time: {testBestTime:F2}ms");
        Debug.Log($"Worst possible time: {testWorstTime:F2}ms");

        float regret = testLinUCBTime - testBestTime;
        float regretPercent = (regret / testBestTime) * 100;
        float improvement = ((testWorstTime - testLinUCBTime) / (testWorstTime - testBestTime)) * 100;

        Debug.Log($"Test regret: {regret:F2}ms ({regretPercent:F1}% over optimal)");
        Debug.Log($"Improvement over worst: {improvement:F1}%");

        if (regretPercent < 10)
            Debug.Log("<color=green>EXCELLENT: LinUCB within 10% of optimal</color>");
        else if (regretPercent < 25)
            Debug.Log("<color=yellow>GOOD: LinUCB within 25% of optimal</color>");
        else
            Debug.Log("<color=red>POOR: LinUCB more than 25% from optimal</color>");

        Debug.Log("========================================");
    }

    bool[,] CreateMixedGrid(int width, int height)
    {
        bool[,] grid = new bool[width, height];

        // Fill with walkable
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                grid[x, y] = true;

        // Add some obstacle clusters
        System.Random rng = new System.Random(42); // Fixed seed for reproducibility

        // Dense region (top-left quadrant)
        for (int x = 0; x < width / 2; x++)
        {
            for (int y = height / 2; y < height; y++)
            {
                if (rng.NextDouble() < 0.35)
                    grid[x, y] = false;
            }
        }

        // Sparse region (bottom-right quadrant)
        for (int x = width / 2; x < width; x++)
        {
            for (int y = 0; y < height / 2; y++)
            {
                if (rng.NextDouble() < 0.1)
                    grid[x, y] = false;
            }
        }

        // Medium region (other quadrants)
        for (int x = width / 2; x < width; x++)
        {
            for (int y = height / 2; y < height; y++)
            {
                if (rng.NextDouble() < 0.2)
                    grid[x, y] = false;
            }
        }

        return grid;
    }

    List<(Vector2Int start, Vector2Int end)> GenerateTestCases(bool[,] grid, int count)
    {
        var cases = new List<(Vector2Int, Vector2Int)>();
        System.Random rng = new System.Random();
        int width = grid.GetLength(0);
        int height = grid.GetLength(1);

        int attempts = 0;
        while (cases.Count < count && attempts < count * 10)
        {
            attempts++;

            int sx = rng.Next(width);
            int sy = rng.Next(height);
            int ex = rng.Next(width);
            int ey = rng.Next(height);

            if (!grid[sx, sy] || !grid[ex, ey])
                continue;

            if (Mathf.Abs(sx - ex) + Mathf.Abs(sy - ey) < 10)
                continue;

            cases.Add((new Vector2Int(sx, sy), new Vector2Int(ex, ey)));
        }

        return cases;
    }
}