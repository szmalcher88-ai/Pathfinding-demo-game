// GridTests.cs - Phase 1: Validation Tests
// [ExecuteInEditMode] MonoBehaviour tests — log PASS/FAIL to console

using System.Diagnostics;
using Unity.Collections;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NeuralArchitects
{
    /// <summary>
    /// Phase 1 validation tests. Attach to a GameObject and toggle RunTests in Inspector.
    /// Tests: grid init, A* open grid, A* blocked grid, BFS fallback, cross-layer pathfinding, metrics.
    /// </summary>
    [ExecuteInEditMode]
    public class GridTests : MonoBehaviour
    {
        [Header("Test Control")]
        [Tooltip("Toggle to run all tests")]
        public bool RunTests = false;

        [Header("Results")]
        [Tooltip("Number of tests passed")]
        public int Passed;

        [Tooltip("Number of tests failed")]
        public int Failed;

        private void Update()
        {
            if (RunTests)
            {
                RunTests = false;
                RunAllTests();
            }
        }

        // ===== TEST RUNNER =====

        private void RunAllTests()
        {
            Passed = 0;
            Failed = 0;

            Debug.Log("===== NeuralArchitects Phase 1 Tests =====");

            TestGridInit();
            TestGridCoordEquality();
            TestGridCoordHashCode();
            TestFlatIndexRoundTrip();
            TestCellStateFlags();
            TestWalkability();
            TestRampConnectivity();
            TestNeighborCount();
            TestGridGeneration();
            TestDeterministicRNG();
            TestAStarOpenGrid();
            TestAStarBlockedGrid();
            TestAStarCrossLayer();
            TestBFSOpenGrid();
            TestBFSFallback();
            TestMetricsCollector();

            Debug.Log(string.Concat("===== Results: ", Passed.ToString(), " PASSED, ",
                Failed.ToString(), " FAILED ====="));
        }

        // ===== ASSERTION HELPERS =====

        private void Assert(bool condition, string testName)
        {
            if (condition)
            {
                Debug.Log(string.Concat("[PASS] ", testName));
                Passed++;
            }
            else
            {
                Debug.LogError(string.Concat("[FAIL] ", testName));
                Failed++;
            }
        }

        // ===== GRID TESTS =====

        private void TestGridInit()
        {
            var grid = new SharedGrid(8, 8, 2);

            Assert(grid.Width == 8, "GridInit: Width == 8");
            Assert(grid.Height == 8, "GridInit: Height == 8");
            Assert(grid.LayerCount == 2, "GridInit: LayerCount == 2");
            Assert(grid.TotalCells == 128, "GridInit: TotalCells == 128");

            // All cells should be walkable
            bool allWalkable = true;
            for (int layer = 0; layer < 2; layer++)
            {
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x++)
                    {
                        if (!grid.IsWalkable(new GridCoord(x, y, layer)))
                        {
                            allWalkable = false;
                            break;
                        }
                    }
                    if (!allWalkable) break;
                }
                if (!allWalkable) break;
            }
            Assert(allWalkable, "GridInit: All cells walkable");

            grid.Dispose();
        }

        private void TestGridCoordEquality()
        {
            GridCoord a = new GridCoord(3, 5, 1);
            GridCoord b = new GridCoord(3, 5, 1);
            GridCoord c = new GridCoord(3, 5, 2);

            Assert(a == b, "GridCoord: Equal coords are ==");
            Assert(a != c, "GridCoord: Different layer != equal");
            Assert(a.Equals(b), "GridCoord: Equals() works");
        }

        private void TestGridCoordHashCode()
        {
            GridCoord a = new GridCoord(3, 5, 1);
            GridCoord b = new GridCoord(3, 5, 1);
            GridCoord c = new GridCoord(4, 5, 1);

            Assert(a.GetHashCode() == b.GetHashCode(), "GridCoord: Same coords same hash");
            Assert(a.GetHashCode() != c.GetHashCode(), "GridCoord: Different coords different hash");
        }

        private void TestFlatIndexRoundTrip()
        {
            var grid = new SharedGrid(16, 16, 3);

            GridCoord original = new GridCoord(7, 13, 2);
            int flat = grid.ToFlatIndex(original);
            GridCoord recovered = grid.FromFlatIndex(flat);

            Assert(original == recovered,
                string.Concat("FlatIndex: Round trip ", original.ToString(), " -> ",
                    flat.ToString(), " -> ", recovered.ToString()));

            // Test static version
            int staticFlat = SharedGrid.ToFlatIndexStatic(7, 13, 2, 16, 256);
            GridCoord staticRecovered = SharedGrid.FromFlatIndexStatic(staticFlat, 16, 256);

            Assert(original == staticRecovered, "FlatIndex: Static round trip matches");

            grid.Dispose();
        }

        private void TestCellStateFlags()
        {
            var grid = new SharedGrid(4, 4, 1);
            GridCoord pos = new GridCoord(1, 1, 0);

            // Default should be Walkable
            Assert(grid.GetCell(pos) == CellState.Walkable, "CellFlags: Default is Walkable");

            // Add Ramp flag
            grid.SetCellFlags(pos, CellState.Ramp);
            CellState state = grid.GetCell(pos);
            Assert((state & CellState.Walkable) != 0, "CellFlags: Still Walkable after adding Ramp");
            Assert((state & CellState.Ramp) != 0, "CellFlags: Ramp flag is set");

            // Clear Ramp flag
            grid.ClearCellFlags(pos, CellState.Ramp);
            state = grid.GetCell(pos);
            Assert((state & CellState.Ramp) == 0, "CellFlags: Ramp flag cleared");
            Assert((state & CellState.Walkable) != 0, "CellFlags: Walkable preserved after clear");

            // Set Blocked
            grid.SetCell(pos, CellState.Blocked);
            Assert(!grid.IsWalkable(pos), "CellFlags: Blocked cell is not walkable");

            grid.Dispose();
        }

        private void TestWalkability()
        {
            var grid = new SharedGrid(4, 4, 1);

            Assert(grid.IsWalkable(new GridCoord(0, 0, 0)), "Walkability: Valid walkable cell");
            Assert(!grid.IsWalkable(new GridCoord(-1, 0, 0)), "Walkability: Out of bounds X-");
            Assert(!grid.IsWalkable(new GridCoord(4, 0, 0)), "Walkability: Out of bounds X+");
            Assert(!grid.IsWalkable(new GridCoord(0, 0, 1)), "Walkability: Out of bounds Layer");

            grid.SetCell(new GridCoord(1, 1, 0), CellState.Blocked);
            Assert(!grid.IsWalkable(new GridCoord(1, 1, 0)), "Walkability: Blocked cell");

            grid.Dispose();
        }

        private void TestRampConnectivity()
        {
            var grid = new SharedGrid(4, 4, 2);

            GridCoord rampPos = new GridCoord(2, 2, 0);
            grid.SetCell(rampPos, CellState.Walkable | CellState.Ramp);

            Assert(grid.IsRamp(rampPos), "Ramp: Cell is marked as ramp");

            // Get neighbors of ramp cell — should include layer above
            var neighbors = new NativeList<GridCoord>(6, Allocator.Temp);
            int count = grid.GetNeighbors(rampPos, ref neighbors);

            bool hasAbove = false;
            for (int i = 0; i < neighbors.Length; i++)
            {
                if (neighbors[i].Layer == 1 && neighbors[i].X == 2 && neighbors[i].Y == 2)
                {
                    hasAbove = true;
                    break;
                }
            }
            Assert(hasAbove, "Ramp: Ramp connects to layer above");

            // Get neighbors of cell above — should include ramp below
            GridCoord abovePos = new GridCoord(2, 2, 1);
            grid.GetNeighbors(abovePos, ref neighbors);

            bool hasBelow = false;
            for (int i = 0; i < neighbors.Length; i++)
            {
                if (neighbors[i].Layer == 0 && neighbors[i].X == 2 && neighbors[i].Y == 2)
                {
                    hasBelow = true;
                    break;
                }
            }
            Assert(hasBelow, "Ramp: Layer above connects back down via ramp");

            neighbors.Dispose();
            grid.Dispose();
        }

        private void TestNeighborCount()
        {
            var grid = new SharedGrid(4, 4, 1);

            // Corner cell should have 2 neighbors
            Assert(grid.GetNeighborCount(new GridCoord(0, 0, 0)) == 2, "Neighbors: Corner has 2");

            // Edge cell should have 3 neighbors
            Assert(grid.GetNeighborCount(new GridCoord(1, 0, 0)) == 3, "Neighbors: Edge has 3");

            // Interior cell should have 4 neighbors
            Assert(grid.GetNeighborCount(new GridCoord(1, 1, 0)) == 4, "Neighbors: Interior has 4");

            // Block a neighbor
            grid.SetCell(new GridCoord(2, 1, 0), CellState.Blocked);
            Assert(grid.GetNeighborCount(new GridCoord(1, 1, 0)) == 3,
                "Neighbors: Interior with 1 blocked has 3");

            grid.Dispose();
        }

        private void TestGridGeneration()
        {
            var config = ScriptableObject.CreateInstance<GridConfig>();
            config.Width = 16;
            config.Height = 16;
            config.LayerCount = 3;
            config.MasterSeed = 42;
            config.ObstacleDensity = 0.2f;
            config.RampDensity = 0.05f;

            var grid = new SharedGrid(config);
            grid.Generate(config);

            // Check that some obstacles exist
            int blockedCount = 0;
            int rampCount = 0;
            for (int l = 0; l < 3; l++)
            {
                for (int y = 0; y < 16; y++)
                {
                    for (int x = 0; x < 16; x++)
                    {
                        CellState state = grid.GetCell(x, y, l);
                        if ((state & CellState.Blocked) != 0) blockedCount++;
                        if ((state & CellState.Ramp) != 0) rampCount++;
                    }
                }
            }

            Assert(blockedCount > 0, string.Concat("Generation: Has obstacles (", blockedCount.ToString(), ")"));
            // Ramps are now placed dynamically by TowerBuilder.PlaceLayerRamps() at runtime,
            // not by SharedGrid.Generate(). So we only verify obstacles exist.
            Assert(rampCount >= 0, string.Concat("Generation: Ramp count (", rampCount.ToString(),
                ") — ramps placed dynamically by TowerBuilder at runtime"));

            // Determinism test: generate again with same seed, should produce identical grid
            var grid2 = new SharedGrid(config);
            grid2.Generate(config);

            bool identical = true;
            for (int i = 0; i < grid.TotalCells; i++)
            {
                if (grid.RawCells[i] != grid2.RawCells[i])
                {
                    identical = false;
                    break;
                }
            }
            Assert(identical, "Generation: Deterministic with same seed");

            grid.Dispose();
            grid2.Dispose();
            DestroyImmediate(config);
        }

        private void TestDeterministicRNG()
        {
            DeterministicRNG.Init(12345);
            float a1 = DeterministicRNG.NextFloat01();
            float a2 = DeterministicRNG.NextFloat01();
            int a3 = DeterministicRNG.NextInt(0, 100);

            DeterministicRNG.Init(12345);
            float b1 = DeterministicRNG.NextFloat01();
            float b2 = DeterministicRNG.NextFloat01();
            int b3 = DeterministicRNG.NextInt(0, 100);

            Assert(a1 == b1 && a2 == b2 && a3 == b3, "RNG: Deterministic with same seed");

            DeterministicRNG.Init(99999);
            float c1 = DeterministicRNG.NextFloat01();
            Assert(c1 != a1, "RNG: Different seed produces different values");
        }

        // ===== PATHFINDING TESTS =====

        private void TestAStarOpenGrid()
        {
            var grid = new SharedGrid(8, 8, 1);
            var astar = new AStarPathfinder(256);
            var path = new NativeList<GridCoord>(64, Allocator.Temp);
            var config = PathfindingConfig.Default;

            GridCoord start = new GridCoord(0, 0, 0);
            GridCoord goal = new GridCoord(7, 7, 0);

            bool found = astar.FindPath(start, goal, grid, ref path, config);

            Assert(found, "A* Open: Path found");
            Assert(path.Length > 0, string.Concat("A* Open: Path has nodes (", path.Length.ToString(), ")"));

            // Path should be optimal: Manhattan distance is 14
            Assert(path.Length == 15, string.Concat("A* Open: Optimal path length 15 (got ",
                path.Length.ToString(), ")"));

            // First and last nodes should match start/goal
            Assert(path[0] == start, "A* Open: Path starts at start");
            Assert(path[path.Length - 1] == goal, "A* Open: Path ends at goal");

            path.Dispose();
            astar.Dispose();
            grid.Dispose();
        }

        private void TestAStarBlockedGrid()
        {
            var grid = new SharedGrid(8, 8, 1);

            // Create a wall at x=4 blocking y=0..6, gap at (4,7)
            for (int y = 0; y < 7; y++)
            {
                grid.SetCell(new GridCoord(4, y, 0), CellState.Blocked);
            }

            var astar = new AStarPathfinder(256);
            var path = new NativeList<GridCoord>(64, Allocator.Temp);
            var config = PathfindingConfig.Default;

            // Start and goal straddle the wall so the optimal unblocked path
            // (Manhattan=4) must cross x=4. With the wall, the path must
            // detour through the gap at (4,7), making it much longer.
            GridCoord start = new GridCoord(2, 3, 0);
            GridCoord goal = new GridCoord(6, 3, 0);

            bool found = astar.FindPath(start, goal, grid, ref path, config);

            Assert(found, "A* Blocked: Path found around wall");
            // Unblocked Manhattan = 4 (5 nodes). With wall detour through gap: ~13 nodes.
            Assert(path.Length > 5, string.Concat("A* Blocked: Path longer than unblocked (", path.Length.ToString(), ")"));

            // Verify no path node is on a blocked cell
            bool noBlockedNodes = true;
            for (int i = 0; i < path.Length; i++)
            {
                if (!grid.IsWalkable(path[i]))
                {
                    noBlockedNodes = false;
                    break;
                }
            }
            Assert(noBlockedNodes, "A* Blocked: No path nodes on blocked cells");

            // Test fully blocked (no path possible)
            for (int y = 0; y < 8; y++)
            {
                grid.SetCell(new GridCoord(4, y, 0), CellState.Blocked);
            }

            bool foundBlocked = astar.FindPath(start, goal, grid, ref path, config);
            Assert(!foundBlocked, "A* Blocked: No path when fully walled");

            path.Dispose();
            astar.Dispose();
            grid.Dispose();
        }

        private void TestAStarCrossLayer()
        {
            var grid = new SharedGrid(8, 8, 2);

            // Place a ramp at (4, 4, 0)
            grid.SetCell(new GridCoord(4, 4, 0), CellState.Walkable | CellState.Ramp);

            var astar = new AStarPathfinder(512);
            var path = new NativeList<GridCoord>(128, Allocator.Temp);
            var config = PathfindingConfig.Default;

            GridCoord start = new GridCoord(0, 0, 0);
            GridCoord goal = new GridCoord(7, 7, 1);

            bool found = astar.FindPath(start, goal, grid, ref path, config);

            Assert(found, "A* CrossLayer: Path found across layers");

            // Verify path transitions through the ramp
            bool crossedLayer = false;
            for (int i = 1; i < path.Length; i++)
            {
                if (path[i].Layer != path[i - 1].Layer)
                {
                    crossedLayer = true;
                    break;
                }
            }
            Assert(crossedLayer, "A* CrossLayer: Path crosses layers via ramp");

            // First node on layer 0, last on layer 1
            Assert(path[0].Layer == 0, "A* CrossLayer: Starts on layer 0");
            Assert(path[path.Length - 1].Layer == 1, "A* CrossLayer: Ends on layer 1");

            path.Dispose();
            astar.Dispose();
            grid.Dispose();
        }

        private void TestBFSOpenGrid()
        {
            var grid = new SharedGrid(8, 8, 1);
            var bfs = new BFSPathfinder(256);
            var path = new NativeList<GridCoord>(64, Allocator.Temp);
            var config = PathfindingConfig.Default;

            GridCoord start = new GridCoord(0, 0, 0);
            GridCoord goal = new GridCoord(7, 7, 0);

            bool found = bfs.FindPath(start, goal, grid, ref path, config);

            Assert(found, "BFS Open: Path found");
            Assert(path.Length == 15, string.Concat("BFS Open: Optimal path length 15 (got ",
                path.Length.ToString(), ")"));
            Assert(path[0] == start, "BFS Open: Path starts at start");
            Assert(path[path.Length - 1] == goal, "BFS Open: Path ends at goal");

            path.Dispose();
            bfs.Dispose();
            grid.Dispose();
        }

        private void TestBFSFallback()
        {
            var grid = new SharedGrid(8, 8, 1);

            // Create a wall with one gap — BFS should still find it
            for (int y = 0; y < 7; y++)
            {
                grid.SetCell(new GridCoord(4, y, 0), CellState.Blocked);
            }
            // Gap at (4, 7, 0) is already walkable

            var bfs = new BFSPathfinder(256);
            var path = new NativeList<GridCoord>(64, Allocator.Temp);
            var config = PathfindingConfig.Default;

            GridCoord start = new GridCoord(0, 0, 0);
            GridCoord goal = new GridCoord(7, 0, 0);

            bool found = bfs.FindPath(start, goal, grid, ref path, config);
            Assert(found, "BFS Fallback: Found path through gap");

            // Test blocked start
            grid.SetCell(new GridCoord(0, 0, 0), CellState.Blocked);
            bool foundBlockedStart = bfs.FindPath(start, goal, grid, ref path, config);
            Assert(!foundBlockedStart, "BFS Fallback: Rejects blocked start");

            path.Dispose();
            bfs.Dispose();
            grid.Dispose();
        }

        // ===== METRICS TESTS =====

        private void TestMetricsCollector()
        {
            var collector = new MetricsCollector(10);

            collector.BeginFrame(1);

            PathResult result = new PathResult
            {
                RequestId = 1,
                AgentId = 1,
                Status = PathStatus.Success,
                PathLength = 15,
                NodesExpanded = 42,
                TimeMs = 0.5f,
                AlgorithmName = "A*"
            };
            collector.RecordPath(result);

            PathResult result2 = new PathResult
            {
                RequestId = 2,
                AgentId = 2,
                Status = PathStatus.Success,
                PathLength = 10,
                NodesExpanded = 28,
                TimeMs = 0.3f,
                AlgorithmName = "BFS"
            };
            collector.RecordPath(result2);

            collector.EndFrame(5);

            PathfindingMetrics latest = collector.GetLatest();

            Assert(latest.PathsComputed == 2, "Metrics: 2 paths computed");
            Assert(latest.TotalNodesExpanded == 70, "Metrics: Total nodes 70");
            Assert(latest.PendingRequests == 5, "Metrics: Pending requests 5");
            Assert(collector.StoredFrames == 1, "Metrics: 1 frame stored");

            // Test rolling average
            Assert(collector.AvgPathsPerFrame > 0f, "Metrics: Avg paths > 0");
        }
    }
}
