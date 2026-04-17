// BuildingTests.cs - Phase 3: Building Tests
// Validates: tower shape, block placement, structural support,
// ramp auto-placement, resource management, grid change batching.
// Attach to a GameObject and toggle RunTests in Inspector.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Test suite for tower construction. Validates building logic and grid integration.
    /// </summary>
    [ExecuteInEditMode]
    public class BuildingTests : MonoBehaviour
    {
        [Header("Test Control")]
        [Tooltip("Toggle to run all Building tests")]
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
            Debug.Log("===== Building Tests =====");

            Test_TowerPyramidShape();
            Test_BlockPlacement();
            Test_StructuralSupportRequired();
            Test_BuildAfterSupport();
            Test_MultipleBlockPlacements();
            Test_ResourceRespawn();
            Test_FindNearestResource();
            Test_TowerStatsTracking();
            Test_GridChangeBatchOverflow();

            Debug.Log(string.Concat("===== Building Tests Complete: ",
                _passed.ToString(), " passed, ", _failed.ToString(), " failed ====="));
        }

        // ===== HELPERS =====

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

        private GridConfig CreateGridConfig()
        {
            var config = ScriptableObject.CreateInstance<GridConfig>();
            config.Width = 32;
            config.Height = 32;
            config.LayerCount = 3;
            config.MasterSeed = 42;
            config.ObstacleDensity = 0.05f; // Low obstacles for easier testing
            config.RampDensity = 0.05f;
            config.PathBudgetPerFrame = 10;
            config.MaxNodesPerPath = 2000;
            config.HeuristicWeight = 1.2f;
            config.LayerTransitionPenalty = 10f;
            config.MetricsRingBufferSize = 10;
            return config;
        }

        private BuildingConfig CreateBuildingConfig()
        {
            var config = ScriptableObject.CreateInstance<BuildingConfig>();
            config.TowerBaseWidth = 8;
            config.ShrinkPerLayer = 2;
            config.TowerCenterX = 16;
            config.TowerCenterY = 16;
            config.MinSupportCells = 1;
            config.AutoPlaceRamps = false; // Disable for controlled testing
            config.RampsPerLayerEdge = 2;
            config.ResourceNodeCount = 5;
            config.ResourcesPerNode = 5;
            config.ResourceRespawnTime = 0.01f; // Fast for testing
            config.ResourceMinDistFromTower = 5;
            config.MaxPendingChanges = 32;
            return config;
        }

        // ===== TESTS =====

        private void Test_TowerPyramidShape()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateBuildingConfig();
            buildConfig.TowerBaseWidth = 10;
            buildConfig.ShrinkPerLayer = 2;
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            // Count sites per layer
            int layer0 = 0, layer1 = 0, layer2 = 0;
            for (int i = 0; i < tb.TotalSiteCount; i++)
            {
                BuildSite site = tb.GetSite(i);
                switch (site.TargetCell.Layer)
                {
                    case 0: layer0++; break;
                    case 1: layer1++; break;
                    case 2: layer2++; break;
                }
            }

            // Layer 0: 10x10=100, Layer 1: 6x6=36, Layer 2: 2x2=4
            // Actual counts may differ due to grid boundaries and walkability
            Assert(layer0 > layer1, "Pyramid shape: layer 0 has more sites than layer 1");
            Assert(layer1 > layer2 || layer2 == 0,
                "Pyramid shape: layer 1 has more sites than layer 2");

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_BlockPlacement()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateBuildingConfig();
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            int siteIdx = tb.ClaimBuildSite(0, new GridCoord(16, 16, 0));
            Assert(siteIdx >= 0, "Block placement: got valid site");

            if (siteIdx >= 0)
            {
                bool placed = tb.PlaceBlock(siteIdx);
                Assert(placed, "Block placement: PlaceBlock returned true");
                Assert(tb.TotalBlocksPlaced == 1, "Block placement: total blocks = 1");

                tb.FlushGridChanges();
                BuildSite site = tb.GetSite(siteIdx);
                Assert(!site.IsAvailable, "Block placement: site no longer available");
            }

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_StructuralSupportRequired()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateBuildingConfig();
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            // Layer 1 sites should not be available initially (no support below)
            bool anyLayer1Available = false;
            for (int i = 0; i < tb.TotalSiteCount; i++)
            {
                BuildSite site = tb.GetSite(i);
                if (site.TargetCell.Layer == 1 && site.IsAvailable)
                {
                    anyLayer1Available = true;
                    break;
                }
            }
            Assert(!anyLayer1Available,
                "Structural support: no layer 1 sites available without support");

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_BuildAfterSupport()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateBuildingConfig();
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            // Place blocks on layer 0. Thanks to the structural support priority bonus
            // in GenerateBuildSites, cells under the layer-1 footprint are built first,
            // so even a modest count should provide structural support.
            int maxPlacements = 15;
            int placed = 0;
            for (int i = 0; i < maxPlacements; i++)
            {
                int siteIdx = tb.ClaimBuildSite(0, new GridCoord(16, 16, 0));
                if (siteIdx >= 0)
                {
                    tb.PlaceBlock(siteIdx);
                    tb.FlushGridChanges();
                    placed++;
                }
                else
                {
                    break; // No more available sites
                }
            }

            // Debug: log placed block count and layer 1 site availability
            int layer1Available = 0;
            int layer1Total = 0;
            for (int i = 0; i < tb.TotalSiteCount; i++)
            {
                BuildSite site = tb.GetSite(i);
                if (site.TargetCell.Layer == 1)
                {
                    layer1Total++;
                    if (site.IsAvailable)
                        layer1Available++;
                }
            }
            Debug.Log(string.Concat("BuildAfterSupport debug: placed=", placed.ToString(),
                " layer1_available=", layer1Available.ToString(),
                " layer1_total=", layer1Total.ToString()));

            // Now check if any layer 1 sites became available
            Assert(layer1Available > 0,
                "Build after support: layer 1 sites available after layer 0 foundation");

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_MultipleBlockPlacements()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateBuildingConfig();
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            int placed = 0;
            for (int i = 0; i < 20; i++)
            {
                int siteIdx = tb.ClaimBuildSite(0, new GridCoord(16, 16, 0));
                if (siteIdx >= 0 && tb.PlaceBlock(siteIdx))
                {
                    placed++;
                    tb.FlushGridChanges();
                }
            }

            Assert(placed > 1,
                string.Concat("Multiple placements: ", placed.ToString(), " blocks placed"));
            Assert(tb.TotalBlocksPlaced == placed,
                "Multiple placements: TotalBlocksPlaced matches");

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_ResourceRespawn()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateBuildingConfig();
            buildConfig.ResourcesPerNode = 1;
            buildConfig.ResourceRespawnTime = 0.001f; // Near-instant respawn

            var rm = new ResourceManager(grid, buildConfig);
            rm.SpawnResourceNodes();

            if (rm.TotalNodeCount > 0)
            {
                ResourceNode node = rm.GetNode(0);
                GridCoord pos = node.Position;

                // Deplete
                rm.TryCollect(pos);
                int activeAfterDepletion = rm.ActiveNodeCount;
                Assert(activeAfterDepletion < rm.TotalNodeCount,
                    "Resource respawn: node depleted");

                // Wait and tick
                System.Threading.Thread.Sleep(5);
                rm.Tick(0.01f);

                // Should have respawned
                int activeAfterRespawn = rm.ActiveNodeCount;
                Assert(activeAfterRespawn > activeAfterDepletion,
                    "Resource respawn: node respawned after timer");
            }

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_FindNearestResource()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateBuildingConfig();

            var rm = new ResourceManager(grid, buildConfig);
            rm.SpawnResourceNodes();

            GridCoord result = rm.FindNearestResource(new GridCoord(5, 5, 0));
            Assert(result != GridCoord.Invalid, "Find nearest resource: found a resource node");

            if (result != GridCoord.Invalid)
            {
                Assert(result.Layer == 0, "Find nearest resource: resource is on layer 0");
            }

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_TowerStatsTracking()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateBuildingConfig();
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            Assert(tb.TotalBlocksPlaced == 0, "Stats: 0 blocks initially");
            Assert(tb.HighestBuiltLayer == 0, "Stats: highest layer 0 initially");

            // Place a block
            int siteIdx = tb.ClaimBuildSite(0, new GridCoord(16, 16, 0));
            if (siteIdx >= 0)
            {
                tb.PlaceBlock(siteIdx);
                tb.FlushGridChanges();
            }

            Assert(tb.TotalBlocksPlaced >= 1, "Stats: blocks placed after placement");

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }

        private void Test_GridChangeBatchOverflow()
        {
            DeterministicRNG.Init(42);
            var gridConfig = CreateGridConfig();
            var grid = new SharedGrid(gridConfig);
            grid.Generate(gridConfig);
            var buildConfig = CreateBuildingConfig();
            buildConfig.MaxPendingChanges = 4; // Very small buffer
            var rewardPipeline = new RewardPipeline();

            var tb = new TowerBuilder(grid, buildConfig, rewardPipeline);
            tb.GenerateBuildSites();

            // Place enough blocks to overflow the batch buffer
            int placed = 0;
            for (int i = 0; i < 10; i++)
            {
                int siteIdx = tb.ClaimBuildSite(0, new GridCoord(16, 16, 0));
                if (siteIdx >= 0 && tb.PlaceBlock(siteIdx))
                {
                    placed++;
                }
            }

            // Should have auto-flushed when buffer was full
            Assert(placed >= 1,
                string.Concat("Batch overflow: placed ", placed.ToString(), " blocks with tiny buffer"));

            // Final flush for any remaining
            tb.FlushGridChanges();
            Assert(tb.PendingChangeCount == 0, "Batch overflow: all changes flushed");

            grid.Dispose();
            DestroyImmediate(gridConfig);
            DestroyImmediate(buildConfig);
        }
    }
}
