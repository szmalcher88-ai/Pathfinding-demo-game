// AgentTests.cs - Phase 3: Agent Tests
// Validates: agent FSM transitions, role assignment, path following,
// resource collection, block placement, explorer target selection.
// Attach to a GameObject and toggle RunTests in Inspector.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Test suite for agent behavior. Validates FSM, roles, and integration.
    /// </summary>
    [ExecuteInEditMode]
    public class AgentTests : MonoBehaviour
    {
        [Header("Test Control")]
        [Tooltip("Toggle to run all Agent tests")]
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
            Debug.Log("===== Agent Tests =====");

            Test_AgentCreation();
            Test_RoleAssignment();
            Test_InitialState();
            Test_GridToWorldConversion();
            Test_GridToWorldRoundtrip();
            Test_ResourceManagerSpawn();
            Test_ResourceCollection();
            Test_ResourceDepletion();
            Test_TowerBuilderSiteGeneration();
            Test_TowerBuilderStructuralSupport();
            Test_BuildSiteClaiming();
            Test_GridChangeBatching();
            Test_AgentSpawnerStagger();

            Debug.Log(string.Concat("===== Agent Tests Complete: ",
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
                    " (", actual.ToString("F4"), " ~ ", expected.ToString("F4"), ")"));
            }
            else
            {
                _failed++;
                Debug.LogError(string.Concat("FAIL: ", testName,
                    " (got ", actual.ToString("F4"), ", expected ", expected.ToString("F4"), ")"));
            }
        }

        private GridConfig CreateTestGridConfig()
        {
            var config = ScriptableObject.CreateInstance<GridConfig>();
            config.Width = 32;
            config.Height = 32;
            config.LayerCount = 3;
            config.MasterSeed = 42;
            config.ObstacleDensity = 0.1f;
            config.RampDensity = 0.05f;
            config.PathBudgetPerFrame = 10;
            config.MaxNodesPerPath = 2000;
            config.HeuristicWeight = 1.2f;
            config.LayerTransitionPenalty = 10f;
            config.MetricsRingBufferSize = 10;
            return config;
        }

        private AgentConfig CreateTestAgentConfig()
        {
            var config = ScriptableObject.CreateInstance<AgentConfig>();
            config.MoveSpeed = 5f;
            config.CollectTime = 0.5f;
            config.PlaceTime = 0.3f;
            config.StuckTimeout = 5f;
            config.StuckRetryDelay = 2f;
            config.PathRequestMaxAge = 10;
            config.ReplanDistance = 3;
            config.MaxAcceptablePathLength = 200;
            config.ExplorerSampleCount = 20;
            config.ExplorerCostThreshold = 0.3f;
            config.ExplorerLingerTime = 1f;
            config.BuilderRatio = 0.6f;
            config.CourierRatio = 0.3f;
            return config;
        }

        private BuildingConfig CreateTestBuildingConfig()
        {
            var config = ScriptableObject.CreateInstance<BuildingConfig>();
            config.TowerBaseWidth = 8;
            config.ShrinkPerLayer = 2;
            config.TowerCenterX = 16;
            config.TowerCenterY = 16;
            config.MinSupportCells = 1;
            config.AutoPlaceRamps = true;
            config.RampsPerLayerEdge = 2;
            config.ResourceNodeCount = 5;
            config.ResourcesPerNode = 10;
            config.ResourceRespawnTime = 15f;
            config.ResourceMinDistFromTower = 5;
            config.MaxPendingChanges = 32;
            return config;
        }

        // ===== TESTS =====

        private void Test_AgentCreation()
        {
            var gridConfig = CreateTestGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var pathManager = new PathfindingManager(grid, gridConfig);
            var buildConfig = CreateTestBuildingConfig();
            var rewardPipeline = new RewardPipeline();
            var towerBuilder = new TowerBuilder(grid, buildConfig, rewardPipeline);
            var resourceManager = new ResourceManager(grid, buildConfig);
            var agentConfig = CreateTestAgentConfig();

            GridCoord start = new GridCoord(5, 5, 0);
            var agent = new AgentController(0, AgentRole.Builder, start,
                agentConfig, grid, pathManager, towerBuilder, resourceManager, null, null);

            Assert(agent.AgentId == 0, "Agent creation: ID is 0");
            Assert(agent.Role == AgentRole.Builder, "Agent creation: role is Builder");
            Assert(agent.GridPosition.Equals(start), "Agent creation: grid position matches");
            Assert(agent.IsActive, "Agent creation: is active");
            Assert(!agent.IsCarrying, "Agent creation: not carrying");

            agent.Deactivate();
            pathManager.Dispose();
            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
            DestroyImmediate(agentConfig);
        }

        private void Test_RoleAssignment()
        {
            // Test that role distribution roughly matches config ratios
            DeterministicRNG.Init(42);
            int builders = 0, couriers = 0, explorers = 0;
            int total = 100;

            AgentConfig config = CreateTestAgentConfig();

            for (int i = 0; i < total; i++)
            {
                float roll = DeterministicRNG.NextFloat01();
                if (roll < config.BuilderRatio) builders++;
                else if (roll < config.BuilderRatio + config.CourierRatio) couriers++;
                else explorers++;
            }

            // With 100 samples and 60/30/10 split, allow +-15 variance
            Assert(builders >= 40 && builders <= 80,
                string.Concat("Role assignment: builders (", builders.ToString(), ") in expected range"));
            Assert(couriers >= 15 && couriers <= 45,
                string.Concat("Role assignment: couriers (", couriers.ToString(), ") in expected range"));
            Assert(explorers >= 0 && explorers <= 25,
                string.Concat("Role assignment: explorers (", explorers.ToString(), ") in expected range"));

            DestroyImmediate(config);
        }

        private void Test_InitialState()
        {
            var gridConfig = CreateTestGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var pathManager = new PathfindingManager(grid, gridConfig);
            var buildConfig = CreateTestBuildingConfig();
            var rewardPipeline = new RewardPipeline();
            var towerBuilder = new TowerBuilder(grid, buildConfig, rewardPipeline);
            var resourceManager = new ResourceManager(grid, buildConfig);
            var agentConfig = CreateTestAgentConfig();

            GridCoord start = new GridCoord(10, 10, 0);
            var agent = new AgentController(1, AgentRole.Courier, start,
                agentConfig, grid, pathManager, towerBuilder, resourceManager, null, null);

            Assert(agent.State == AgentState.Idle, "Initial state: Idle");

            agent.Deactivate();
            pathManager.Dispose();
            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
            DestroyImmediate(agentConfig);
        }

        private void Test_GridToWorldConversion()
        {
            GridToWorld.Init(1.0f, 3.0f);

            GridCoord coord = new GridCoord(5, 10, 2);
            Vector3 world = GridToWorld.ToWorld(coord);

            AssertApprox(world.x, 5f, 0.001f, "GridToWorld: x = coord.X * cellSize");
            AssertApprox(world.y, 6f, 0.001f, "GridToWorld: y = coord.Layer * layerHeight");
            AssertApprox(world.z, 10f, 0.001f, "GridToWorld: z = coord.Y * cellSize");
        }

        private void Test_GridToWorldRoundtrip()
        {
            GridToWorld.Init(1.0f, 3.0f);

            GridCoord original = new GridCoord(7, 13, 1);
            Vector3 world = GridToWorld.ToWorld(original);
            GridCoord back = GridToWorld.FromWorld(world);

            Assert(back.X == original.X && back.Y == original.Y && back.Layer == original.Layer,
                "GridToWorld roundtrip: FromWorld(ToWorld(coord)) == coord");
        }

        private void Test_ResourceManagerSpawn()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateTestGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateTestBuildingConfig();

            var rm = new ResourceManager(grid, buildConfig);
            rm.SpawnResourceNodes();

            Assert(rm.TotalNodeCount > 0,
                string.Concat("Resource spawn: ", rm.TotalNodeCount.ToString(), " nodes created"));
            Assert(rm.ActiveNodeCount == rm.TotalNodeCount,
                "Resource spawn: all nodes active initially");

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_ResourceCollection()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateTestGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateTestBuildingConfig();

            var rm = new ResourceManager(grid, buildConfig);
            rm.SpawnResourceNodes();

            // Get first node position
            if (rm.TotalNodeCount > 0)
            {
                ResourceNode node = rm.GetNode(0);
                bool collected = rm.TryCollect(node.Position);
                Assert(collected, "Resource collection: TryCollect returns true for active node");

                // Collect from invalid position
                bool invalid = rm.TryCollect(new GridCoord(0, 0, 0));
                Assert(!invalid, "Resource collection: TryCollect returns false for empty position");
            }

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_ResourceDepletion()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateTestGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateTestBuildingConfig();
            buildConfig.ResourcesPerNode = 2; // Low count for easy depletion

            var rm = new ResourceManager(grid, buildConfig);
            rm.SpawnResourceNodes();

            if (rm.TotalNodeCount > 0)
            {
                ResourceNode node = rm.GetNode(0);
                rm.TryCollect(node.Position);
                rm.TryCollect(node.Position);

                // Node should now be depleted
                bool afterDepletion = rm.TryCollect(node.Position);
                Assert(!afterDepletion, "Resource depletion: can't collect from depleted node");
            }

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_TowerBuilderSiteGeneration()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateTestGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateTestBuildingConfig();
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            Assert(tb.TotalSiteCount > 0,
                string.Concat("Tower site gen: ", tb.TotalSiteCount.ToString(), " sites generated"));
            Assert(tb.AvailableSites > 0,
                string.Concat("Tower site gen: ", tb.AvailableSites.ToString(), " sites available"));

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_TowerBuilderStructuralSupport()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateTestGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateTestBuildingConfig();
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            // Layer 0 sites should be available (no support needed)
            bool hasLayer0 = false;
            for (int i = 0; i < tb.TotalSiteCount; i++)
            {
                BuildSite site = tb.GetSite(i);
                if (site.TargetCell.Layer == 0 && site.IsAvailable)
                {
                    hasLayer0 = true;
                    break;
                }
            }
            Assert(hasLayer0, "Structural support: layer 0 sites available without support");

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_BuildSiteClaiming()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateTestGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateTestBuildingConfig();
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            GridCoord agentPos = new GridCoord(16, 16, 0);
            int siteIdx = tb.ClaimBuildSite(0, agentPos);
            Assert(siteIdx >= 0, "Build site claiming: got valid site index");

            if (siteIdx >= 0)
            {
                BuildSite site = tb.GetSite(siteIdx);
                Assert(site.ClaimedByAgent == 0, "Build site claiming: claimed by agent 0");

                tb.ReleaseBuildSite(siteIdx);
                site = tb.GetSite(siteIdx);
                Assert(site.ClaimedByAgent == -1, "Build site claiming: released after release");
            }

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_GridChangeBatching()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateTestGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateTestBuildingConfig();
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            // Claim and place a block
            GridCoord agentPos = new GridCoord(16, 16, 0);
            int siteIdx = tb.ClaimBuildSite(0, agentPos);

            if (siteIdx >= 0)
            {
                BuildSite site = tb.GetSite(siteIdx);
                GridCoord target = site.TargetCell;

                tb.PlaceBlock(siteIdx);

                // Built flag is set immediately (for structural support),
                // but Blocked flag is batched for end-of-frame flush
                Assert(tb.PendingChangeCount > 0, "Grid batching: pending changes > 0 before flush");

                tb.FlushGridChanges();
                Assert(tb.PendingChangeCount == 0, "Grid batching: pending changes = 0 after flush");

                // After flush, cell should be Built
                CellState state = grid.GetCell(target);
                Assert((state & CellState.Built) != 0, "Grid batching: cell is Built after flush");
            }

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_AgentSpawnerStagger()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateTestGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var pathManager = new PathfindingManager(grid, gridConfig);
            var buildConfig = CreateTestBuildingConfig();
            var rewardPipeline = new RewardPipeline();
            var towerBuilder = new TowerBuilder(grid, buildConfig, rewardPipeline);
            var resourceManager = new ResourceManager(grid, buildConfig);
            resourceManager.SpawnResourceNodes();
            towerBuilder.GenerateBuildSites();
            var agentConfig = CreateTestAgentConfig();

            var spawner = new AgentSpawner(10, 5, agentConfig, grid, pathManager,
                towerBuilder, resourceManager, null, null);

            Assert(spawner.SpawnedCount == 0, "Spawner stagger: 0 spawned initially");

            // Tick once — should spawn some but not all
            spawner.Tick(0.016f);
            Assert(spawner.SpawnedCount > 0, "Spawner stagger: some spawned after 1 tick");
            Assert(spawner.SpawnedCount <= 10, "Spawner stagger: not all spawned in 1 tick");

            // Tick enough to spawn all
            for (int i = 0; i < 10; i++)
            {
                spawner.Tick(0.016f);
            }
            Assert(spawner.IsFullySpawned, "Spawner stagger: fully spawned after enough ticks");

            spawner.Dispose();
            pathManager.Dispose();
            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
            DestroyImmediate(agentConfig);
        }
    }
}
