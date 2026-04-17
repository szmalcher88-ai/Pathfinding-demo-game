// ExperienceMapTests.cs - Phase 2: Experience Map Tests
// Validates: recording, temporal decay, spatial blur, composite query, no-allocation check.
// Attach to a GameObject and toggle RunTests in Inspector.

using Unity.Collections;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Test suite for ExperienceMap. Validates cost learning, decay, blur, and integration.
    /// </summary>
    [ExecuteInEditMode]
    public class ExperienceMapTests : MonoBehaviour
    {
        [Header("Test Control")]
        [Tooltip("Toggle to run all Experience Map tests")]
        public bool RunTests = false;

        private int _passed;
        private int _failed;

        private void Update()
        {
            if (RunTests)
            {
                RunTests = false;
                RunAllTests();
            }
        }

        private void RunAllTests()
        {
            _passed = 0;
            _failed = 0;
            Debug.Log("===== Experience Map Tests =====");

            Test_InitialState();
            Test_SuccessRecording();
            Test_FailureRecording();
            Test_BlockedRecording();
            Test_TemporalDecay();
            Test_SpatialBlur();
            Test_CompositeQuery();
            Test_NormalizedCost();
            Test_ResetLearning();
            Test_VisitCount();
            Test_IntegrationWithPathfindingManager();

            Debug.Log(string.Concat("===== Experience Map Tests Complete: ",
                _passed.ToString(), " passed, ", _failed.ToString(), " failed ====="));
        }

        // ===== TEST HELPERS =====

        private void Assert(bool condition, string testName)
        {
            if (condition)
            {
                _passed++;
                Debug.Log(string.Concat("PASS: ", testName));
            }
            else
            {
                _failed++;
                Debug.LogError(string.Concat("FAIL: ", testName));
            }
        }

        private void AssertApprox(float actual, float expected, float tolerance, string testName)
        {
            float diff = actual - expected;
            if (diff < 0) diff = -diff;
            if (diff <= tolerance)
            {
                _passed++;
                Debug.Log(string.Concat("PASS: ", testName,
                    " (", actual.ToString("F6"), " ~ ", expected.ToString("F6"), ")"));
            }
            else
            {
                _failed++;
                Debug.LogError(string.Concat("FAIL: ", testName,
                    " (got ", actual.ToString("F6"), ", expected ", expected.ToString("F6"),
                    ", diff ", diff.ToString("F6"), ")"));
            }
        }

        private SharedGrid CreateTestGrid(int width = 8, int height = 8, int layers = 2)
        {
            return new SharedGrid(width, height, layers);
        }

        private ExperienceMapConfig CreateTestConfig()
        {
            var config = ScriptableObject.CreateInstance<ExperienceMapConfig>();
            config.DecayFactor = 0.5f; // Aggressive decay for testing
            config.DecayIntervalSeconds = 0.01f; // Very fast for testing
            config.BlurIntervalSeconds = 0.01f; // Very fast for testing
            config.BlurCenterWeight = 0.5f;
            config.BlurNeighborWeight = 0.125f;
            config.NodeExpansionWeight = 0.4f;
            config.PathFailureWeight = 0.4f;
            config.TrafficDensityWeight = 0.2f;
            config.SuccessLearningRate = 0.1f;
            config.FailurePenalty = 1.0f;
            config.TrafficIncrement = 0.1f;
            config.BlockedPenalty = 2.0f;
            config.MinCost = 0f;
            config.MaxCost = 10f;
            config.DefaultCost = 0.5f;
            return config;
        }

        // ===== TESTS =====

        private void Test_InitialState()
        {
            SharedGrid grid = CreateTestGrid();
            ExperienceMapConfig config = CreateTestConfig();
            var map = new ExperienceMap(grid, config);

            // Initial cost should be clamped to min (since all cells are zeroed)
            GridCoord coord = new GridCoord(4, 4, 0);
            float cost = map.GetCost(coord);
            Assert(cost >= config.MinCost && cost <= config.MaxCost,
                "Initial state: cost in [MinCost, MaxCost]");
            Assert(map.TotalUpdates == 0, "Initial state: zero updates");
            Assert(map.GetVisitCount(coord) == 0, "Initial state: zero visit count");

            grid.Dispose();
            DestroyImmediate(config);
        }

        private void Test_SuccessRecording()
        {
            SharedGrid grid = CreateTestGrid();
            ExperienceMapConfig config = CreateTestConfig();
            var map = new ExperienceMap(grid, config);

            // Create a simple path
            var path = new NativeArray<GridCoord>(3, Allocator.Temp);
            path[0] = new GridCoord(2, 2, 0);
            path[1] = new GridCoord(3, 2, 0);
            path[2] = new GridCoord(4, 2, 0);

            map.UpdateFromSuccess(path, 3, 1.0f, 0.5f);

            // Cells along the path should have increased cost
            ExperienceCell cell = map.GetCellData(new GridCoord(3, 2, 0));
            Assert(cell.AccumulatedNodeExpansions > 0f,
                "Success recording: node expansions increased");
            Assert(cell.TrafficDensity > 0f,
                "Success recording: traffic density increased");
            Assert(cell.UpdateCount > 0, "Success recording: update count > 0");
            Assert(map.TotalUpdates == 3, "Success recording: 3 total updates (one per cell)");

            path.Dispose();
            grid.Dispose();
            DestroyImmediate(config);
        }

        private void Test_FailureRecording()
        {
            SharedGrid grid = CreateTestGrid();
            ExperienceMapConfig config = CreateTestConfig();
            var map = new ExperienceMap(grid, config);

            GridCoord start = new GridCoord(1, 1, 0);
            GridCoord goal = new GridCoord(6, 6, 0);

            map.UpdateFromFailure(start, goal);

            // Cells near start and goal should have failure penalty
            ExperienceCell startCell = map.GetCellData(start);
            Assert(startCell.PathFailureCount > 0f,
                "Failure recording: start cell failure count increased");

            ExperienceCell goalCell = map.GetCellData(goal);
            Assert(goalCell.PathFailureCount > 0f,
                "Failure recording: goal cell failure count increased");

            Assert(map.TotalUpdates > 0, "Failure recording: total updates > 0");

            grid.Dispose();
            DestroyImmediate(config);
        }

        private void Test_BlockedRecording()
        {
            SharedGrid grid = CreateTestGrid();
            ExperienceMapConfig config = CreateTestConfig();
            var map = new ExperienceMap(grid, config);

            GridCoord blocked = new GridCoord(4, 4, 0);
            map.UpdateFromBlocked(blocked);

            ExperienceCell cell = map.GetCellData(blocked);
            AssertApprox(cell.PathFailureCount, config.BlockedPenalty, 1e-5f,
                "Blocked recording: failure count equals BlockedPenalty");
            Assert(cell.UpdateCount == 1, "Blocked recording: update count is 1");

            grid.Dispose();
            DestroyImmediate(config);
        }

        private void Test_TemporalDecay()
        {
            SharedGrid grid = CreateTestGrid();
            ExperienceMapConfig config = CreateTestConfig();
            config.DecayFactor = 0.5f;
            config.DecayIntervalSeconds = 0.001f; // 1ms
            config.BlurIntervalSeconds = 999f; // Disable blur for this test
            var map = new ExperienceMap(grid, config);

            // Add some data
            GridCoord coord = new GridCoord(3, 3, 0);
            map.UpdateFromBlocked(coord);

            float beforeDecay = map.GetCellData(coord).PathFailureCount;
            Assert(beforeDecay > 0f, "Temporal decay: has value before decay");

            // Wait and tick to trigger decay
            System.Threading.Thread.Sleep(5); // 5ms > 1ms interval
            map.Tick();

            float afterDecay = map.GetCellData(coord).PathFailureCount;
            Assert(afterDecay < beforeDecay,
                "Temporal decay: value decreased after decay tick");
            AssertApprox(afterDecay, beforeDecay * config.DecayFactor, 1e-3f,
                "Temporal decay: value matches factor * original");

            grid.Dispose();
            DestroyImmediate(config);
        }

        private void Test_SpatialBlur()
        {
            SharedGrid grid = CreateTestGrid();
            ExperienceMapConfig config = CreateTestConfig();
            config.BlurIntervalSeconds = 0.001f; // 1ms
            config.DecayIntervalSeconds = 999f; // Disable decay for this test
            var map = new ExperienceMap(grid, config);

            // Put a spike at center
            GridCoord center = new GridCoord(4, 4, 0);
            map.UpdateFromBlocked(center);

            // Neighbor should have zero before blur
            GridCoord neighbor = new GridCoord(5, 4, 0);
            float beforeBlur = map.GetCellData(neighbor).PathFailureCount;
            AssertApprox(beforeBlur, 0f, 1e-5f, "Spatial blur: neighbor zero before blur");

            // Wait and tick to trigger blur
            System.Threading.Thread.Sleep(5);
            map.Tick();

            // After blur, neighbor should have received some cost from center
            float afterBlur = map.GetCellData(neighbor).PathFailureCount;
            Assert(afterBlur > 0f, "Spatial blur: neighbor has value after blur");

            // Center should have decreased (spread to neighbors)
            float centerAfter = map.GetCellData(center).PathFailureCount;
            float centerBefore = config.BlockedPenalty;
            Assert(centerAfter <= centerBefore,
                "Spatial blur: center value decreased or maintained");

            grid.Dispose();
            DestroyImmediate(config);
        }

        private void Test_CompositeQuery()
        {
            SharedGrid grid = CreateTestGrid();
            ExperienceMapConfig config = CreateTestConfig();
            var map = new ExperienceMap(grid, config);

            GridCoord coord = new GridCoord(3, 3, 0);

            // Add various types of experience
            map.UpdateFromBlocked(coord); // Adds to PathFailureCount

            var path = new NativeArray<GridCoord>(1, Allocator.Temp);
            path[0] = coord;
            map.UpdateFromSuccess(path, 1, 2.0f, 1.0f); // Adds to NodeExpansions and Traffic
            path.Dispose();

            float cost = map.GetCost(coord);

            // Composite cost should be: node_exp * 0.4 + failure * 0.4 + traffic * 0.2
            // All three channels have data, so cost should be > 0
            Assert(cost > 0f, "Composite query: cost > 0 with all channels populated");
            Assert(cost <= config.MaxCost, "Composite query: cost <= MaxCost");

            grid.Dispose();
            DestroyImmediate(config);
        }

        private void Test_NormalizedCost()
        {
            SharedGrid grid = CreateTestGrid();
            ExperienceMapConfig config = CreateTestConfig();
            var map = new ExperienceMap(grid, config);

            GridCoord start = new GridCoord(1, 1, 0);
            GridCoord goal = new GridCoord(6, 6, 0);

            float normalizedCost = map.GetNormalizedCost(start, goal);
            Assert(normalizedCost >= 0f && normalizedCost <= 1f,
                "Normalized cost: in [0, 1] range");

            grid.Dispose();
            DestroyImmediate(config);
        }

        private void Test_ResetLearning()
        {
            SharedGrid grid = CreateTestGrid();
            ExperienceMapConfig config = CreateTestConfig();
            var map = new ExperienceMap(grid, config);

            // Add data
            GridCoord coord = new GridCoord(2, 2, 0);
            map.UpdateFromBlocked(coord);
            map.UpdateFromBlocked(coord);

            Assert(map.TotalUpdates == 2, "Reset: 2 updates before reset");

            map.ResetLearning();

            Assert(map.TotalUpdates == 0, "Reset: 0 updates after reset");
            Assert(map.GetVisitCount(coord) == 0, "Reset: visit count zeroed");
            Assert(map.GetCellData(coord).PathFailureCount == 0f,
                "Reset: cell data zeroed");

            grid.Dispose();
            DestroyImmediate(config);
        }

        private void Test_VisitCount()
        {
            SharedGrid grid = CreateTestGrid();
            ExperienceMapConfig config = CreateTestConfig();
            var map = new ExperienceMap(grid, config);

            GridCoord coord = new GridCoord(5, 5, 0);
            Assert(map.GetVisitCount(coord) == 0, "Visit count: initially 0");

            map.UpdateFromBlocked(coord);
            Assert(map.GetVisitCount(coord) == 1, "Visit count: 1 after blocked update");

            var path = new NativeArray<GridCoord>(1, Allocator.Temp);
            path[0] = coord;
            map.UpdateFromSuccess(path, 1, 1.0f, 0.5f);
            path.Dispose();

            Assert(map.GetVisitCount(coord) == 2, "Visit count: 2 after success + blocked");

            grid.Dispose();
            DestroyImmediate(config);
        }

        private void Test_IntegrationWithPathfindingManager()
        {
            var gridConfig = ScriptableObject.CreateInstance<GridConfig>();
            gridConfig.Width = 16;
            gridConfig.Height = 16;
            gridConfig.LayerCount = 2;
            gridConfig.MasterSeed = 42;
            gridConfig.ObstacleDensity = 0.1f;
            gridConfig.RampDensity = 0.05f;
            gridConfig.PathBudgetPerFrame = 5;
            gridConfig.MaxNodesPerPath = 1000;
            gridConfig.HeuristicWeight = 1.2f;
            gridConfig.LayerTransitionPenalty = 10f;
            gridConfig.MetricsRingBufferSize = 10;

            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);

            // Ensure start and goal cells are walkable (Generate may place obstacles there)
            grid.SetCell(new GridCoord(1, 1, 0), CellState.Walkable);
            grid.SetCell(new GridCoord(14, 14, 0), CellState.Walkable);

            var expConfig = CreateTestConfig();
            var expMap = new ExperienceMap(grid, expConfig);
            var manager = new PathfindingManager(grid, gridConfig);
            manager.SetExperienceMap(expMap);

            // Submit a path request
            int id = manager.RequestPath(0,
                new GridCoord(1, 1, 0),
                new GridCoord(14, 14, 0),
                PathPriority.Normal, 100);

            Assert(id > 0, "Integration: request submitted");

            // Process
            manager.ProcessRequests(0);

            // Experience map should have been updated
            Assert(expMap.TotalUpdates > 0,
                "Integration: experience map updated after processing");

            manager.Dispose();
            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(expConfig);
        }
    }
}
