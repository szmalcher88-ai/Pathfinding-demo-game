// StressTestRunner.cs - Phase 1: Stress Test
// 300 agents, random start/goal, 1000 requests, logs avg/max ms, GC alloc, nodes expanded
// Attach to a GameObject and toggle RunStressTest in Inspector.

using System.Diagnostics;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;

namespace NeuralArchitects
{
    /// <summary>
    /// Stress test for the pathfinding system. Simulates 300 agents submitting 1000 total
    /// path requests through PathfindingManager, logging timing, GC, and node stats.
    /// </summary>
    [ExecuteInEditMode]
    public class StressTestRunner : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Stress Test Configuration")]
        [Tooltip("Toggle to run the stress test")]
        public bool RunStressTest = false;

        [Tooltip("Number of simulated agents")]
        [Range(10, 500)]
        public int AgentCount = 300;

        [Tooltip("Total path requests to process")]
        [Range(100, 5000)]
        public int TotalRequests = 1000;

        [Tooltip("Grid width")]
        public int GridWidth = 64;

        [Tooltip("Grid height")]
        public int GridHeight = 64;

        [Tooltip("Number of layers")]
        [Range(1, 8)]
        public int LayerCount = 3;

        [Tooltip("Obstacle density")]
        [Range(0f, 0.5f)]
        public float ObstacleDensity = 0.25f;

        [Tooltip("Budget per simulated frame")]
        [Range(1, 50)]
        public int BudgetPerFrame = 20;

        [Tooltip("RNG seed for reproducibility")]
        public uint Seed = 42;

        // ===== RESULTS =====

        [Header("Results")]
        [Tooltip("Average time per path in ms")]
        public float AvgTimeMs;

        [Tooltip("Maximum time per path in ms")]
        public float MaxTimeMs;

        [Tooltip("Average nodes expanded per path")]
        public float AvgNodesExpanded;

        [Tooltip("Maximum nodes expanded per path")]
        public int MaxNodesExpanded;

        [Tooltip("Paths found successfully")]
        public int PathsFound;

        [Tooltip("Paths failed")]
        public int PathsFailed;

        [Tooltip("Total GC allocations during test (bytes)")]
        public long GCAllocBytes;

        [Tooltip("Total elapsed time for all frames (ms)")]
        public float TotalElapsedMs;

        [Tooltip("Simulated frames processed")]
        public int FramesProcessed;

        [Tooltip("Average path length (nodes)")]
        public float AvgPathLength;

        // ===== INTERNAL =====

        private void Update()
        {
            if (RunStressTest)
            {
                RunStressTest = false;
                ExecuteStressTest();
            }
        }

        // ===== STRESS TEST =====

        private void ExecuteStressTest()
        {
            Debug.Log("===== NeuralArchitects Stress Test =====");
            Debug.Log(string.Concat("Agents: ", AgentCount.ToString(),
                " | Requests: ", TotalRequests.ToString(),
                " | Grid: ", GridWidth.ToString(), "x", GridHeight.ToString(),
                "x", LayerCount.ToString(),
                " | Obstacles: ", ObstacleDensity.ToString("F2"),
                " | Budget: ", BudgetPerFrame.ToString()));

            // Reset results
            AvgTimeMs = 0f;
            MaxTimeMs = 0f;
            AvgNodesExpanded = 0f;
            MaxNodesExpanded = 0;
            PathsFound = 0;
            PathsFailed = 0;
            GCAllocBytes = 0;
            TotalElapsedMs = 0f;
            FramesProcessed = 0;
            AvgPathLength = 0f;

            // Create config
            var config = ScriptableObject.CreateInstance<GridConfig>();
            config.Width = GridWidth;
            config.Height = GridHeight;
            config.LayerCount = LayerCount;
            config.MasterSeed = Seed;
            config.ObstacleDensity = ObstacleDensity;
            config.RampDensity = 0.03f;
            config.PathBudgetPerFrame = BudgetPerFrame;
            config.MaxNodesPerPath = 5000;
            config.HeuristicWeight = 1.2f;
            config.LayerTransitionPenalty = 10f;
            config.MetricsRingBufferSize = 300;

            // Create grid
            var grid = new SharedGrid(config);
            grid.Generate(config);

            // Create manager and metrics
            var manager = new PathfindingManager(grid, config);
            var metrics = new MetricsCollector(config);

            // Accumulation vars
            float totalTimeMs = 0f;
            float maxTimeMs = 0f;
            int totalNodesExpanded = 0;
            int maxNodesExpanded = 0;
            int pathsFound = 0;
            int pathsFailed = 0;
            float totalPathLength = 0f;

            // Subscribe to results
            manager.OnPathComplete += (PathResult result) =>
            {
                metrics.RecordPath(result);

                if (result.Status == PathStatus.Success)
                {
                    pathsFound++;
                    totalTimeMs += result.TimeMs;
                    totalNodesExpanded += result.NodesExpanded;
                    totalPathLength += result.PathLength;

                    if (result.TimeMs > maxTimeMs) maxTimeMs = result.TimeMs;
                    if (result.NodesExpanded > maxNodesExpanded) maxNodesExpanded = result.NodesExpanded;

                    // Return path array to pool
                    manager.ReturnPathArray(result.Path);
                }
                else if (result.Status != PathStatus.Stale)
                {
                    pathsFailed++;
                    totalTimeMs += result.TimeMs;
                    totalNodesExpanded += result.NodesExpanded;

                    if (result.TimeMs > maxTimeMs) maxTimeMs = result.TimeMs;
                    if (result.NodesExpanded > maxNodesExpanded) maxNodesExpanded = result.NodesExpanded;
                }
            };

            // Collect walkable positions for random start/goal generation
            var walkablePositions = new NativeList<GridCoord>(1024, Allocator.Temp);
            for (int layer = 0; layer < LayerCount; layer++)
            {
                for (int y = 0; y < GridHeight; y++)
                {
                    for (int x = 0; x < GridWidth; x++)
                    {
                        GridCoord coord = new GridCoord(x, y, layer);
                        if (grid.IsWalkable(coord))
                        {
                            walkablePositions.Add(coord);
                        }
                    }
                }
            }

            int walkableCount = walkablePositions.Length;
            Debug.Log(string.Concat("Walkable cells: ", walkableCount.ToString(),
                " / ", grid.TotalCells.ToString(),
                " (", (100f * walkableCount / grid.TotalCells).ToString("F1"), "%)"));

            if (walkableCount < 2)
            {
                Debug.LogError("Not enough walkable cells for stress test!");
                walkablePositions.Dispose();
                manager.Dispose();
                grid.Dispose();
                DestroyImmediate(config);
                return;
            }

            // Generate all requests using deterministic RNG
            DeterministicRNG.Init(Seed + 1000);

            int requestsSubmitted = 0;
            int frame = 0;

            // Measure GC before test
            long gcBefore = Profiler.GetTotalAllocatedMemoryLong();

            var totalStopwatch = new Stopwatch();
            totalStopwatch.Start();

            // Submit all requests up front (simulating 300 agents each requesting paths)
            int requestsPerAgent = TotalRequests / AgentCount;
            int remainderRequests = TotalRequests - requestsPerAgent * AgentCount;

            for (int agent = 0; agent < AgentCount; agent++)
            {
                int requestsForThisAgent = requestsPerAgent + (agent < remainderRequests ? 1 : 0);

                for (int r = 0; r < requestsForThisAgent; r++)
                {
                    int startIdx = DeterministicRNG.NextInt(0, walkableCount);
                    int goalIdx = DeterministicRNG.NextInt(0, walkableCount);

                    // Ensure start != goal
                    while (goalIdx == startIdx && walkableCount > 1)
                    {
                        goalIdx = DeterministicRNG.NextInt(0, walkableCount);
                    }

                    GridCoord start = walkablePositions[startIdx];
                    GridCoord goal = walkablePositions[goalIdx];

                    manager.RequestPath(agent, start, goal, PathPriority.Normal, 1000);
                    requestsSubmitted++;
                }
            }

            Debug.Log(string.Concat("Requests submitted: ", requestsSubmitted.ToString(),
                " | Pending: ", manager.PendingRequests.ToString()));

            // Process in simulated frames
            while (manager.PendingRequests > 0 && frame < 10000)
            {
                metrics.BeginFrame(frame);
                manager.ProcessRequests(frame);
                metrics.EndFrame(manager.PendingRequests);
                frame++;
            }

            totalStopwatch.Stop();

            // Measure GC after test
            long gcAfter = Profiler.GetTotalAllocatedMemoryLong();

            // Store results
            FramesProcessed = frame;
            PathsFound = pathsFound;
            PathsFailed = pathsFailed;
            MaxTimeMs = maxTimeMs;
            MaxNodesExpanded = maxNodesExpanded;
            TotalElapsedMs = (float)totalStopwatch.Elapsed.TotalMilliseconds;
            GCAllocBytes = gcAfter - gcBefore;

            int totalProcessed = pathsFound + pathsFailed;
            if (totalProcessed > 0)
            {
                AvgTimeMs = totalTimeMs / totalProcessed;
                AvgNodesExpanded = (float)totalNodesExpanded / totalProcessed;
            }
            if (pathsFound > 0)
            {
                AvgPathLength = totalPathLength / pathsFound;
            }

            // Log results
            Debug.Log("===== Stress Test Results =====");
            Debug.Log(string.Concat("Frames: ", FramesProcessed.ToString(),
                " | Total wall time: ", TotalElapsedMs.ToString("F2"), " ms"));
            Debug.Log(string.Concat("Paths found: ", PathsFound.ToString(),
                " | Failed: ", PathsFailed.ToString(),
                " | Success rate: ",
                (totalProcessed > 0 ? (100f * pathsFound / totalProcessed).ToString("F1") : "0"), "%"));
            Debug.Log(string.Concat("Avg time/path: ", AvgTimeMs.ToString("F4"), " ms",
                " | Max time/path: ", MaxTimeMs.ToString("F4"), " ms"));
            Debug.Log(string.Concat("Avg nodes/path: ", AvgNodesExpanded.ToString("F1"),
                " | Max nodes/path: ", MaxNodesExpanded.ToString()));
            Debug.Log(string.Concat("Avg path length: ", AvgPathLength.ToString("F1"), " nodes"));
            Debug.Log(string.Concat("GC alloc delta: ", GCAllocBytes.ToString(), " bytes",
                " (", (GCAllocBytes / 1024).ToString(), " KB)"));

            // Metrics summary
            Debug.Log(string.Concat("Metrics — Avg paths/frame: ",
                metrics.AvgPathsPerFrame.ToString("F1"),
                " | Peak paths/frame: ", metrics.PeakPathsPerFrame.ToString(),
                " | Peak frame time: ", metrics.PeakFrameTimeMs.ToString("F4"), " ms"));

            // Per-algorithm breakdown (from manager)
            Debug.Log(string.Concat("Manager totals — Computed: ",
                manager.TotalPathsComputed.ToString(),
                " | Failed: ", manager.TotalPathsFailed.ToString()));

            Debug.Log("===== Stress Test Complete =====");

            // Cleanup
            walkablePositions.Dispose();
            manager.Dispose();
            grid.Dispose();
            DestroyImmediate(config);
        }
    }
}
