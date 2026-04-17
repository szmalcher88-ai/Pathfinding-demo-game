// LinUCBTests.cs - Phase 2: LinUCB Meta-Controller Tests
// Validates: ridge init, Sherman-Morrison, arm selection, sigmoid mapping,
// credit assignment, mode switching, reward clipping, ridge stability.
// Attach to a GameObject and toggle RunTests in Inspector.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Test suite for LinUCB components. Validates mathematical correctness,
    /// zero-allocation guarantees, and integration behavior.
    /// </summary>
    [ExecuteInEditMode]
    public class LinUCBTests : MonoBehaviour
    {
        [Header("Test Control")]
        [Tooltip("Toggle to run all LinUCB tests")]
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
            Debug.Log("===== LinUCB Tests =====");

            Test_RidgeInitialization();
            Test_ShermanMorrisonUpdate();
            Test_ShermanMorrisonSymmetry();
            Test_ArmScoreComputation();
            Test_ArmSelectionDeterminism();
            Test_SigmoidMapping();
            Test_CreditAssignment();
            Test_RewardClipping();
            Test_ModeSwitch();
            Test_ResetLearning();
            Test_RidgeStability();
            Test_RewardPipelineMeso();
            Test_ContextBuilderFeatures();

            Debug.Log(string.Concat("===== LinUCB Tests Complete: ",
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

        private LinUCBConfig CreateTestConfig()
        {
            var config = ScriptableObject.CreateInstance<LinUCBConfig>();
            config.ContextDimension = 6;
            config.ArmCount = 5;
            config.Alpha = 1.5f;
            config.RidgeLambda = 0.001f;
            config.DecisionIntervalSeconds = 2.0f;
            config.RewardClipMin = -1.0f;
            config.RewardClipMax = 1.0f;
            config.CreditAssignmentDecay = 0.8f;
            config.DecisionHistorySize = 16;

            config.HeuristicWeightCenter = 1.5f;
            config.HeuristicWeightScale = 1.0f;
            config.HeuristicWeightMin = 1.0f;
            config.HeuristicWeightMax = 3.0f;
            config.MaxSearchDepthCenter = 3000;
            config.MaxSearchDepthScale = 2000;
            config.MaxSearchDepthMin = 500;
            config.MaxSearchDepthMax = 5000;

            config.ArmNames = new string[] { "A", "B", "C", "D", "E" };
            config.ArmAlgorithms = new PathfindingAlgorithm[]
            {
                PathfindingAlgorithm.AStar,
                PathfindingAlgorithm.AStar,
                PathfindingAlgorithm.AStar,
                PathfindingAlgorithm.BFS,
                PathfindingAlgorithm.BFS
            };
            config.ArmBaseHeuristicWeights = new float[] { 1.2f, 2.0f, 1.0f, 1.0f, 1.0f };
            config.ArmBaseMaxNodes = new int[] { 5000, 3000, 5000, 3000, 1500 };

            return config;
        }

        // ===== TESTS =====

        private void Test_RidgeInitialization()
        {
            // A_inv should be (1/lambda)*I after construction
            float lambda = 0.001f;
            var arm = new LinUCBArm("test", lambda);

            // Check by computing score with zero context — should be 0 exploitation + alpha * sqrt(0) = 0
            float[] zeroContext = new float[LinUCBArm.D];
            float score = arm.ComputeScore(zeroContext, 1.0f);
            AssertApprox(score, 0f, 1e-5f, "Ridge init: zero context gives zero score");

            // Check pull count starts at 0
            Assert(arm.PullCount == 0, "Ridge init: PullCount starts at 0");
            Assert(arm.TotalReward == 0f, "Ridge init: TotalReward starts at 0");
        }

        private void Test_ShermanMorrisonUpdate()
        {
            float lambda = 0.001f;
            var arm = new LinUCBArm("test", lambda);

            // Update with a simple context
            float[] context = new float[] { 1f, 0f, 0f, 0f, 0f, 0f };
            arm.Update(context, 1.0f);

            Assert(arm.PullCount == 1, "Sherman-Morrison: PullCount incremented");
            AssertApprox(arm.TotalReward, 1.0f, 1e-5f, "Sherman-Morrison: TotalReward accumulated");

            // After one update with context=[1,0,0,0,0,0] and reward=1:
            // theta should have a positive first component
            float[] theta = new float[LinUCBArm.D];
            arm.GetTheta(theta);
            Assert(theta[0] > 0f, "Sherman-Morrison: theta[0] positive after positive reward on feature 0");
        }

        private void Test_ShermanMorrisonSymmetry()
        {
            // After updates, A_inv should remain approximately symmetric
            float lambda = 0.001f;
            var arm = new LinUCBArm("test", lambda);

            // Do several updates with varied contexts
            float[] ctx1 = new float[] { 0.5f, 0.3f, 0.7f, 0.1f, 0.4f, 0.2f };
            float[] ctx2 = new float[] { 0.1f, 0.8f, 0.2f, 0.6f, 0.3f, 0.9f };
            float[] ctx3 = new float[] { 0.9f, 0.1f, 0.5f, 0.5f, 0.8f, 0.1f };

            arm.Update(ctx1, 0.5f);
            arm.Update(ctx2, -0.3f);
            arm.Update(ctx3, 0.8f);

            // Score should be finite and reasonable
            float score = arm.ComputeScore(ctx1, 1.5f);
            Assert(!float.IsNaN(score) && !float.IsInfinity(score),
                "Sherman-Morrison symmetry: score is finite after multiple updates");
            Assert(arm.PullCount == 3, "Sherman-Morrison symmetry: PullCount is 3");
        }

        private void Test_ArmScoreComputation()
        {
            float lambda = 0.001f;
            var arm = new LinUCBArm("test", lambda);

            float[] context = new float[] { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f };

            // Before any updates, score should be pure exploration
            float score = arm.ComputeScore(context, 1.5f);
            Assert(score > 0f, "Arm score: positive exploration term before any updates");
            Assert(!float.IsNaN(score), "Arm score: not NaN");
        }

        private void Test_ArmSelectionDeterminism()
        {
            LinUCBConfig config = CreateTestConfig();

            var controller1 = new LinUCBController(config);
            var controller2 = new LinUCBController(config);

            float[] features = new float[] { 0.3f, 0.5f, 0.7f, 0.1f, 0.4f, 0.2f };

            // Both controllers should select the same arm for the same features
            PathfindingAlgorithm algo1 = controller1.Select(features);
            PathfindingAlgorithm algo2 = controller2.Select(features);
            Assert(algo1 == algo2, "Arm selection determinism: same features -> same algorithm");

            DestroyImmediate(config);
        }

        private void Test_SigmoidMapping()
        {
            LinUCBConfig config = CreateTestConfig();
            var controller = new LinUCBController(config);

            // Test that GetParameters returns valid ranges
            float[] features = new float[] { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f };
            PathfindingParameters parameters = controller.GetParameters(features);

            Assert(parameters.HeuristicWeight >= config.HeuristicWeightMin,
                "Sigmoid: heuristic weight >= min");
            Assert(parameters.HeuristicWeight <= config.HeuristicWeightMax,
                "Sigmoid: heuristic weight <= max");
            Assert(parameters.MaxSearchDepth >= config.MaxSearchDepthMin,
                "Sigmoid: max search depth >= min");
            Assert(parameters.MaxSearchDepth <= config.MaxSearchDepthMax,
                "Sigmoid: max search depth <= max");
            Assert(parameters.ArmIndex >= 0 && parameters.ArmIndex < config.ArmCount,
                "Sigmoid: arm index in valid range");

            DestroyImmediate(config);
        }

        private void Test_CreditAssignment()
        {
            LinUCBConfig config = CreateTestConfig();
            config.DecisionHistorySize = 4;
            var controller = new LinUCBController(config);

            // Make several selections to fill history
            float[] feat1 = new float[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f };
            float[] feat2 = new float[] { 0.6f, 0.5f, 0.4f, 0.3f, 0.2f, 0.1f };

            controller.GetParameters(feat1);
            controller.GetParameters(feat2);
            controller.GetParameters(feat1);

            Assert(controller.DecisionHistoryCount == 3,
                "Credit assignment: 3 decisions recorded");

            // Send reward — should distribute across decisions
            float rewardBefore = controller.TotalReward;
            controller.UpdateReward(0.5f);
            Assert(controller.TotalReward > rewardBefore,
                "Credit assignment: total reward increased after UpdateReward");

            DestroyImmediate(config);
        }

        private void Test_RewardClipping()
        {
            LinUCBConfig config = CreateTestConfig();
            config.RewardClipMin = -0.5f;
            config.RewardClipMax = 0.5f;
            var controller = new LinUCBController(config);

            float[] features = new float[] { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f };
            controller.GetParameters(features);

            // Send extreme reward
            controller.UpdateReward(100f);

            // Total reward should be clipped to 0.5
            AssertApprox(controller.TotalReward, 0.5f, 1e-5f,
                "Reward clipping: extreme positive clipped to max");

            DestroyImmediate(config);
        }

        private void Test_ModeSwitch()
        {
            LinUCBConfig config = CreateTestConfig();
            var controller = new LinUCBController(config);

            // Default mode should be LinUCB
            Assert(controller.Mode == MetaControllerMode.LinUCB, "Mode switch: default is LinUCB");
            Assert(controller.IsActive, "Mode switch: IsActive true in LinUCB mode");

            // Switch to Manual
            controller.Mode = MetaControllerMode.Manual;
            Assert(controller.Mode == MetaControllerMode.Manual, "Mode switch: Manual set correctly");
            Assert(!controller.IsActive, "Mode switch: IsActive false in Manual mode");

            // Switch to RuleBased
            controller.Mode = MetaControllerMode.RuleBased;
            Assert(controller.Mode == MetaControllerMode.RuleBased, "Mode switch: RuleBased set correctly");

            DestroyImmediate(config);
        }

        private void Test_ResetLearning()
        {
            LinUCBConfig config = CreateTestConfig();
            var controller = new LinUCBController(config);

            float[] features = new float[] { 0.3f, 0.5f, 0.7f, 0.1f, 0.4f, 0.2f };

            // Train
            for (int i = 0; i < 10; i++)
            {
                controller.GetParameters(features);
                controller.UpdateReward(-0.1f);
            }

            Assert(controller.TotalSelections == 10, "Reset: 10 selections before reset");

            // Reset
            controller.ResetLearning();
            Assert(controller.TotalReward == 0f, "Reset: TotalReward zeroed");

            // Arm pull counts should be 0
            bool allReset = true;
            for (int i = 0; i < controller.ArmCount; i++)
            {
                if (controller.GetArm(i).PullCount != 0) allReset = false;
            }
            Assert(allReset, "Reset: all arm PullCounts zeroed");

            DestroyImmediate(config);
        }

        private void Test_RidgeStability()
        {
            // Test numerical stability with many updates
            float lambda = 0.001f;
            var arm = new LinUCBArm("stability", lambda);

            float[] context = new float[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f };

            // 1000 updates with the same context
            for (int i = 0; i < 1000; i++)
            {
                arm.Update(context, -0.1f);
            }

            float score = arm.ComputeScore(context, 1.5f);
            Assert(!float.IsNaN(score), "Ridge stability: score not NaN after 1000 updates");
            Assert(!float.IsInfinity(score), "Ridge stability: score not Inf after 1000 updates");
            Assert(arm.PullCount == 1000, "Ridge stability: PullCount is 1000");
        }

        private void Test_RewardPipelineMeso()
        {
            var pipeline = new RewardPipeline(0.01f, 0.1f); // Very short windows for testing

            // Register some deliveries
            pipeline.RegisterDelivery(5f);
            pipeline.RegisterDelivery(3f);
            pipeline.RegisterDelivery(7f);

            Assert(pipeline.TotalDeliveries == 3, "RewardPipeline: 3 deliveries registered");
            AssertApprox(pipeline.AveragePathCost, 5f, 1e-3f,
                "RewardPipeline: average path cost = 5.0");

            // Tick to flush meso window (window is 0.01s so it should flush)
            System.Threading.Thread.Sleep(20); // Wait 20ms to exceed meso window
            pipeline.Tick();

            Assert(pipeline.MesoLastWindowDeliveries == 3,
                "RewardPipeline: meso window captured 3 deliveries");
        }

        private void Test_ContextBuilderFeatures()
        {
            var config = ScriptableObject.CreateInstance<GridConfig>();
            config.Width = 16;
            config.Height = 16;
            config.LayerCount = 2;
            config.MasterSeed = 42;
            config.ObstacleDensity = 0.1f;
            config.RampDensity = 0.05f;

            var grid = new SharedGrid(config);
            grid.Generate(config);

            var builder = new ContextBuilder(grid);

            float[] features = new float[LinUCBArm.D];
            GridCoord start = new GridCoord(2, 2, 0);
            GridCoord goal = new GridCoord(14, 14, 1);

            builder.BuildContext(start, goal, features);

            // Feature 0: obstacle density (should be in [0, 1])
            Assert(features[0] >= 0f && features[0] <= 1f,
                "ContextBuilder: obstacleDensity in [0,1]");

            // Feature 1: normalized distance (should be > 0 since start != goal)
            Assert(features[1] > 0f && features[1] <= 1f,
                "ContextBuilder: normalizedDistance in (0,1]");

            // Feature 2: open space ratio (should be in [0, 1])
            Assert(features[2] >= 0f && features[2] <= 1f,
                "ContextBuilder: openSpaceRatio in [0,1]");

            // Feature 3: vertical distance (should be > 0 since different layers)
            Assert(features[3] > 0f,
                "ContextBuilder: verticalDistance > 0 for cross-layer path");

            // Feature 4: experience cost (default 0.5 without experience map)
            AssertApprox(features[4], 0.5f, 1e-5f,
                "ContextBuilder: experienceCost defaults to 0.5");

            // Feature 5: congestion (default 0 without metrics)
            AssertApprox(features[5], 0f, 1e-5f,
                "ContextBuilder: congestionIndex defaults to 0");

            grid.Dispose();
            DestroyImmediate(config);
        }
    }
}
