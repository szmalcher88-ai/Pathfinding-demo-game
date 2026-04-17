// LinUCBConfig.cs - Phase 2: LinUCB Meta-Controller
// ScriptableObject holding all LinUCB hyperparameters and tuning knobs

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Configuration for the LinUCB contextual bandit meta-controller.
    /// All hyperparameters are exposed in the Inspector for runtime tuning.
    /// </summary>
    [CreateAssetMenu(fileName = "LinUCBConfig", menuName = "NeuralArchitects/LinUCB Config")]
    public class LinUCBConfig : ScriptableObject
    {
        // ===== BANDIT PARAMETERS =====

        [Header("Bandit Parameters")]
        [Tooltip("Context feature dimension (6D: obstacleDensity, normalizedDistance, openSpaceRatio, verticalDistance, experienceCost, congestionIndex)")]
        public int ContextDimension = 6;

        [Tooltip("Number of arms (algorithm configurations)")]
        public int ArmCount = 5;

        [Tooltip("Exploration parameter alpha — higher values favor exploration")]
        [Range(0.01f, 5.0f)]
        public float Alpha = 1.5f;

        [Tooltip("Ridge regression regularization lambda — prevents singular A matrix")]
        [Range(1e-6f, 1.0f)]
        public float RidgeLambda = 0.001f;

        // ===== DECISION TIMING =====

        [Header("Decision Timing")]
        [Tooltip("Minimum seconds between arm selections (decision interval)")]
        [Range(0.1f, 10.0f)]
        public float DecisionIntervalSeconds = 2.0f;

        // ===== REWARD CLIPPING =====

        [Header("Reward Clipping")]
        [Tooltip("Minimum allowed reward value (clips below this)")]
        public float RewardClipMin = -1.0f;

        [Tooltip("Maximum allowed reward value (clips above this)")]
        public float RewardClipMax = 1.0f;

        // ===== CREDIT ASSIGNMENT =====

        [Header("Credit Assignment")]
        [Tooltip("Temporal decay factor for credit assignment across meso window")]
        [Range(0.1f, 1.0f)]
        public float CreditAssignmentDecay = 0.8f;

        [Tooltip("Maximum number of decision records to keep for credit assignment")]
        [Range(4, 64)]
        public int DecisionHistorySize = 16;

        // ===== SIGMOID PARAMETER MAPPING =====

        [Header("Sigmoid Parameter Mapping")]
        [Tooltip("Center value for heuristic weight sigmoid mapping")]
        [Range(0.5f, 3.0f)]
        public float HeuristicWeightCenter = 1.5f;

        [Tooltip("Scale for heuristic weight sigmoid mapping")]
        [Range(0.1f, 2.0f)]
        public float HeuristicWeightScale = 1.0f;

        [Tooltip("Min heuristic weight (sigmoid lower bound)")]
        public float HeuristicWeightMin = 1.0f;

        [Tooltip("Max heuristic weight (sigmoid upper bound)")]
        public float HeuristicWeightMax = 3.0f;

        [Tooltip("Center value for max search depth sigmoid mapping")]
        [Range(500, 10000)]
        public int MaxSearchDepthCenter = 3000;

        [Tooltip("Scale for max search depth sigmoid mapping")]
        [Range(100, 5000)]
        public int MaxSearchDepthScale = 2000;

        [Tooltip("Min max search depth (sigmoid lower bound)")]
        public int MaxSearchDepthMin = 500;

        [Tooltip("Max max search depth (sigmoid upper bound)")]
        public int MaxSearchDepthMax = 5000;

        // ===== ARM DEFINITIONS =====

        [Header("Arm Definitions")]
        [Tooltip("Names for each arm (for debug display)")]
        public string[] ArmNames = new string[]
        {
            "A*-Balanced",
            "A*-Greedy",
            "A*-Conservative",
            "BFS-Standard",
            "BFS-Limited"
        };

        [Tooltip("Base algorithm for each arm (0=AStar, 1=BFS)")]
        public PathfindingAlgorithm[] ArmAlgorithms = new PathfindingAlgorithm[]
        {
            PathfindingAlgorithm.AStar,
            PathfindingAlgorithm.AStar,
            PathfindingAlgorithm.AStar,
            PathfindingAlgorithm.BFS,
            PathfindingAlgorithm.BFS
        };

        [Tooltip("Base heuristic weight per arm")]
        public float[] ArmBaseHeuristicWeights = new float[]
        {
            1.2f,   // Balanced
            2.0f,   // Greedy
            1.0f,   // Conservative
            1.0f,   // BFS (unused)
            1.0f    // BFS (unused)
        };

        [Tooltip("Base max search depth per arm")]
        public int[] ArmBaseMaxNodes = new int[]
        {
            5000,   // Balanced
            3000,   // Greedy — lower budget, relies on heuristic
            5000,   // Conservative — full budget, careful search
            3000,   // BFS standard
            1500    // BFS limited
        };
    }
}
