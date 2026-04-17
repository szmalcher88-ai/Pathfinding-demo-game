// LinUCBController.cs - Phase 2: LinUCB Meta-Controller
// Implements IMetaController using LinUCB contextual bandit with K=5 arms.
// Features: sigmoid parameter mapping, temporal credit assignment, decision history ring buffer.

using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NeuralArchitects
{
    /// <summary>
    /// Decision record for credit assignment. Stores context and arm index
    /// with timestamp for temporal decay weighting.
    /// </summary>
    public struct DecisionRecord
    {
        /// <summary>
        /// Which arm was selected.
        /// </summary>
        public int ArmIndex;

        /// <summary>
        /// Context at time of decision (copy, not reference).
        /// </summary>
        public float[] Context;

        /// <summary>
        /// Monotonic timestamp in seconds when this decision was made.
        /// </summary>
        public float TimestampSeconds;

        /// <summary>
        /// Whether this record has been used (valid).
        /// </summary>
        public bool IsValid;
    }

    /// <summary>
    /// Pathfinding parameters produced by the meta-controller.
    /// Maps arm selection to concrete algorithm configuration.
    /// </summary>
    public struct PathfindingParameters
    {
        /// <summary>
        /// Which algorithm to use.
        /// </summary>
        public PathfindingAlgorithm Algorithm;

        /// <summary>
        /// A* heuristic weight (only relevant for A*).
        /// </summary>
        public float HeuristicWeight;

        /// <summary>
        /// Maximum nodes to expand before giving up.
        /// </summary>
        public int MaxSearchDepth;

        /// <summary>
        /// Index of the arm that produced these parameters.
        /// </summary>
        public int ArmIndex;
    }

    /// <summary>
    /// LinUCB contextual bandit meta-controller for adaptive algorithm selection.
    /// Maintains K=5 arms, each representing a different algorithm configuration.
    /// Uses sigmoid parameter mapping instead of hard clamp.
    /// Implements temporal credit assignment with ring buffer decision history.
    /// </summary>
    public class LinUCBController : IMetaController
    {
        // ===== CONFIGURATION =====

        private readonly LinUCBConfig _config;

        // ===== ARMS =====

        private readonly LinUCBArm[] _arms;
        private readonly int _armCount;

        // ===== STATE =====

        private MetaControllerMode _mode;
        private int _lastSelectedArm;
        private float _totalReward;
        private int _totalSelections;

        // ===== DECISION HISTORY (ring buffer for credit assignment) =====

        private readonly DecisionRecord[] _decisionHistory;
        private int _decisionWriteIndex;
        private int _decisionCount;

        // ===== TIMING =====

        private readonly Stopwatch _elapsedTimer;

        // ===== DIAGNOSTIC WINDOW (30s periodic logging) =====

        private readonly int[] _windowSelectCounts;
        private readonly float[] _windowRewardSums;
        private readonly int[] _windowRewardCounts;
        private float _diagTimer;
        private bool _startupLogged;
        private const float DIAG_INTERVAL = 30f;

        // ===== CACHED ARRAYS (zero allocation) =====

        private readonly float[] _cachedContext;
        private readonly float[] _armScores;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create LinUCB controller with the given configuration.
        /// </summary>
        public LinUCBController(LinUCBConfig config)
        {
            _config = config;
            _armCount = config.ArmCount;
            _mode = MetaControllerMode.LinUCB;

            // Create arms
            _arms = new LinUCBArm[_armCount];
            for (int i = 0; i < _armCount; i++)
            {
                string armName = i < config.ArmNames.Length ? config.ArmNames[i] : "Arm" + i.ToString();
                _arms[i] = new LinUCBArm(armName, config.RidgeLambda);
            }

            // Decision history ring buffer
            int historySize = config.DecisionHistorySize;
            _decisionHistory = new DecisionRecord[historySize];
            for (int i = 0; i < historySize; i++)
            {
                _decisionHistory[i].Context = new float[LinUCBArm.D];
            }
            _decisionWriteIndex = 0;
            _decisionCount = 0;

            // Cached arrays
            _cachedContext = new float[LinUCBArm.D];
            _armScores = new float[_armCount];

            // Diagnostic window
            _windowSelectCounts = new int[_armCount];
            _windowRewardSums = new float[_armCount];
            _windowRewardCounts = new int[_armCount];
            _diagTimer = 0f;
            _startupLogged = false;

            // Timing
            _elapsedTimer = new Stopwatch();
            _elapsedTimer.Start();

            _lastSelectedArm = 0;
            _totalReward = 0f;
            _totalSelections = 0;
        }

        // ===== IMetaController IMPLEMENTATION =====

        /// <summary>
        /// Current operating mode.
        /// </summary>
        public MetaControllerMode Mode
        {
            get { return _mode; }
            set { _mode = value; }
        }

        /// <summary>
        /// Total accumulated reward.
        /// </summary>
        public float TotalReward
        {
            get { return _totalReward; }
        }

        /// <summary>
        /// Select the best algorithm for the given context features.
        /// Returns PathfindingAlgorithm (AStar or BFS).
        /// </summary>
        public PathfindingAlgorithm Select(float[] features)
        {
            PathfindingParameters parameters = GetParameters(features);
            return parameters.Algorithm;
        }

        /// <summary>
        /// Update the model with a reward signal for the selected algorithm.
        /// </summary>
        public void Update(PathfindingAlgorithm algorithm, float[] features, float reward)
        {
            // Route to UpdateReward with the last selected arm
            UpdateReward(reward);
        }

        /// <summary>
        /// Reset all learned parameters across all arms.
        /// </summary>
        public void ResetLearning()
        {
            for (int i = 0; i < _armCount; i++)
            {
                _arms[i].Reset(_config.RidgeLambda);
            }
            _totalReward = 0f;
            _totalSelections = 0;
            _decisionCount = 0;
            _decisionWriteIndex = 0;
        }

        // ===== EXTENDED API =====

        /// <summary>
        /// Select arm and return full pathfinding parameters (algorithm + tuned hyperparameters).
        /// This is the primary API for Phase 2 integration with PathfindingManager.
        /// </summary>
        public PathfindingParameters GetParameters(float[] features)
        {
            int selectedArm;

            if (_mode == MetaControllerMode.Manual)
            {
                selectedArm = _lastSelectedArm;
            }
            else if (_mode == MetaControllerMode.RuleBased)
            {
                selectedArm = RuleBasedSelect(features);
            }
            else // LinUCB
            {
                selectedArm = LinUCBSelect(features);
            }

            _lastSelectedArm = selectedArm;
            _totalSelections++;
            _windowSelectCounts[selectedArm]++;

            // Record decision for credit assignment
            RecordDecision(selectedArm, features);

            // Map arm index to pathfinding parameters via sigmoid mapping
            return MapArmToParameters(selectedArm, features);
        }

        /// <summary>
        /// Feed reward to the controller. Distributes credit across recent decisions
        /// using temporal decay weighting.
        /// </summary>
        public void UpdateReward(float reward)
        {
            // Clip reward
            if (reward < _config.RewardClipMin) reward = _config.RewardClipMin;
            if (reward > _config.RewardClipMax) reward = _config.RewardClipMax;

            _totalReward += reward;

            float currentTime = GetElapsedSeconds();

            // Credit assignment: distribute reward across recent decisions with temporal decay
            float totalWeight = 0f;
            int historySize = _decisionHistory.Length;
            int count = _decisionCount < historySize ? _decisionCount : historySize;

            // First pass: compute weights
            for (int i = 0; i < count; i++)
            {
                int idx = (_decisionWriteIndex - 1 - i + historySize * 2) % historySize;
                if (!_decisionHistory[idx].IsValid) continue;

                float age = currentTime - _decisionHistory[idx].TimestampSeconds;
                if (age < 0f) age = 0f;

                // Exponential temporal decay: weight = decay^(age / interval)
                float decayExponent = age / _config.DecisionIntervalSeconds;
                float weight = Pow(_config.CreditAssignmentDecay, decayExponent);
                totalWeight += weight;
            }

            if (totalWeight < 1e-10f) return;

            // Second pass: distribute weighted reward to each arm
            for (int i = 0; i < count; i++)
            {
                int idx = (_decisionWriteIndex - 1 - i + historySize * 2) % historySize;
                if (!_decisionHistory[idx].IsValid) continue;

                float age = currentTime - _decisionHistory[idx].TimestampSeconds;
                if (age < 0f) age = 0f;

                float decayExponent = age / _config.DecisionIntervalSeconds;
                float weight = Pow(_config.CreditAssignmentDecay, decayExponent);

                float weightedReward = reward * (weight / totalWeight);
                int armIdx = _decisionHistory[idx].ArmIndex;

                _arms[armIdx].Update(_decisionHistory[idx].Context, weightedReward);
                _windowRewardSums[armIdx] += weightedReward;
                _windowRewardCounts[armIdx]++;
            }
        }

        // ===== ARM SELECTION =====

        private int LinUCBSelect(float[] features)
        {
            float bestScore = float.NegativeInfinity;
            int bestArm = 0;

            for (int i = 0; i < _armCount; i++)
            {
                float score = _arms[i].ComputeScore(features, _config.Alpha);
                _armScores[i] = score;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestArm = i;
                }
            }

            return bestArm;
        }

        private int RuleBasedSelect(float[] features)
        {
            // Simple rule-based heuristic for comparison
            // features[0] = obstacleDensity, features[1] = normalizedDistance
            float obstacleDensity = features[0];
            float distance = features[1];

            // High obstacle density + short distance -> BFS
            if (obstacleDensity > 0.3f && distance < 0.3f)
                return 3; // BFS-Standard

            // High obstacle density + long distance -> A*-Conservative
            if (obstacleDensity > 0.3f)
                return 2; // A*-Conservative

            // Low obstacle density + long distance -> A*-Greedy
            if (distance > 0.5f)
                return 1; // A*-Greedy

            // Default -> A*-Balanced
            return 0;
        }

        // ===== DECISION RECORDING =====

        private void RecordDecision(int armIndex, float[] features)
        {
            int historySize = _decisionHistory.Length;
            int idx = _decisionWriteIndex % historySize;

            _decisionHistory[idx].ArmIndex = armIndex;
            _decisionHistory[idx].TimestampSeconds = GetElapsedSeconds();
            _decisionHistory[idx].IsValid = true;

            // Copy features (avoid reference sharing)
            for (int i = 0; i < LinUCBArm.D; i++)
            {
                if (i < features.Length)
                    _decisionHistory[idx].Context[i] = features[i];
                else
                    _decisionHistory[idx].Context[i] = 0f;
            }

            _decisionWriteIndex = (_decisionWriteIndex + 1) % historySize;
            _decisionCount++;
        }

        // ===== SIGMOID PARAMETER MAPPING =====

        private PathfindingParameters MapArmToParameters(int armIndex, float[] features)
        {
            PathfindingParameters parameters;

            // Get base values from config
            PathfindingAlgorithm algo = armIndex < _config.ArmAlgorithms.Length
                ? _config.ArmAlgorithms[armIndex]
                : PathfindingAlgorithm.AStar;

            float baseHeuristic = armIndex < _config.ArmBaseHeuristicWeights.Length
                ? _config.ArmBaseHeuristicWeights[armIndex]
                : 1.2f;

            int baseMaxNodes = armIndex < _config.ArmBaseMaxNodes.Length
                ? _config.ArmBaseMaxNodes[armIndex]
                : 5000;

            // Apply sigmoid modulation based on context
            // features[0] = obstacleDensity, features[1] = normalizedDistance
            float contextModulation = features[0] * 0.3f + features[1] * 0.7f;

            // Sigmoid maps contextModulation to [0, 1], then we lerp between min and max
            float sigmoidHeuristic = Sigmoid(
                (baseHeuristic - _config.HeuristicWeightCenter) / _config.HeuristicWeightScale
                + contextModulation - 0.5f);
            float heuristicWeight = _config.HeuristicWeightMin +
                sigmoidHeuristic * (_config.HeuristicWeightMax - _config.HeuristicWeightMin);

            float depthRatio = (float)(baseMaxNodes - _config.MaxSearchDepthCenter) /
                _config.MaxSearchDepthScale + contextModulation - 0.5f;
            float sigmoidDepth = Sigmoid(depthRatio);
            int maxSearchDepth = _config.MaxSearchDepthMin +
                (int)(sigmoidDepth * (_config.MaxSearchDepthMax - _config.MaxSearchDepthMin));

            parameters.Algorithm = algo;
            parameters.HeuristicWeight = heuristicWeight;
            parameters.MaxSearchDepth = maxSearchDepth;
            parameters.ArmIndex = armIndex;

            return parameters;
        }

        // ===== PERIODIC DIAGNOSTICS =====

        /// <summary>
        /// Tick the diagnostic timer. Call once per frame from SimulationManager.
        /// Logs arm selection stats and startup config at appropriate intervals.
        /// </summary>
        public void Tick(float dt)
        {
            // One-time startup log showing arm configurations
            if (!_startupLogged && _totalSelections > 0)
            {
                _startupLogged = true;
                LogArmConfigs();
            }

            _diagTimer += dt;
            if (_diagTimer >= DIAG_INTERVAL)
            {
                _diagTimer = 0f;
                LogWindowStats();
            }
        }

        private void LogArmConfigs()
        {
            // [LinUCB] Arm configs: arm0=Name(algo=X, heuristic=X, maxNodes=X) arm1=...
            string msg = "[LinUCB] Arm configs:";
            for (int i = 0; i < _armCount; i++)
            {
                PathfindingAlgorithm algo = i < _config.ArmAlgorithms.Length
                    ? _config.ArmAlgorithms[i] : PathfindingAlgorithm.AStar;
                float heuristic = i < _config.ArmBaseHeuristicWeights.Length
                    ? _config.ArmBaseHeuristicWeights[i] : 1.2f;
                int maxNodes = i < _config.ArmBaseMaxNodes.Length
                    ? _config.ArmBaseMaxNodes[i] : 5000;

                msg = string.Concat(msg, " arm", i.ToString(), "=", _arms[i].Name,
                    "(", algo.ToString(), ",h=", heuristic.ToString("F1"),
                    ",n=", maxNodes.ToString(), ")");
            }
            Debug.Log(msg);
        }

        private void LogWindowStats()
        {
            int totalInWindow = 0;
            for (int i = 0; i < _armCount; i++)
                totalInWindow += _windowSelectCounts[i];

            if (totalInWindow == 0) return;

            // Build: armN=X.X%
            string pcts = "";
            for (int i = 0; i < _armCount; i++)
            {
                float pct = 100f * _windowSelectCounts[i] / totalInWindow;
                if (i > 0) pcts = string.Concat(pcts, " ");
                pcts = string.Concat(pcts, _arms[i].Name, "=", pct.ToString("F1"), "%");
            }

            // Build: avgReward per arm
            string rewards = "";
            for (int i = 0; i < _armCount; i++)
            {
                float avg = _windowRewardCounts[i] > 0
                    ? _windowRewardSums[i] / _windowRewardCounts[i] : 0f;
                if (i > 0) rewards = string.Concat(rewards, ",");
                rewards = string.Concat(rewards, avg.ToString("F3"));
            }

            Debug.Log(string.Concat("[LinUCB] Arms: [", pcts,
                "] selected=", _arms[_lastSelectedArm].Name,
                " | avgReward=[", rewards, "]",
                " | total=", totalInWindow.ToString()));

            // Reset window counters
            for (int i = 0; i < _armCount; i++)
            {
                _windowSelectCounts[i] = 0;
                _windowRewardSums[i] = 0f;
                _windowRewardCounts[i] = 0;
            }
        }

        // ===== DIAGNOSTICS =====

        /// <summary>
        /// Get the number of arms.
        /// </summary>
        public int ArmCount { get { return _armCount; } }

        /// <summary>
        /// Get arm at index.
        /// </summary>
        public LinUCBArm GetArm(int index) { return _arms[index]; }

        /// <summary>
        /// Get the last selected arm index.
        /// </summary>
        public int LastSelectedArm { get { return _lastSelectedArm; } }

        /// <summary>
        /// Get total selection count.
        /// </summary>
        public int TotalSelections { get { return _totalSelections; } }

        /// <summary>
        /// Get the last computed arm scores.
        /// </summary>
        public float[] LastArmScores { get { return _armScores; } }

        /// <summary>
        /// Get number of valid decisions in history.
        /// </summary>
        public int DecisionHistoryCount
        {
            get
            {
                int historySize = _decisionHistory.Length;
                return _decisionCount < historySize ? _decisionCount : historySize;
            }
        }

        /// <summary>
        /// Whether the controller is actively learning (LinUCB mode).
        /// </summary>
        public bool IsActive
        {
            get { return _mode == MetaControllerMode.LinUCB; }
        }

        // ===== MANUAL MODE CONTROL =====

        /// <summary>
        /// Set the manually selected arm (only used in Manual mode).
        /// </summary>
        public void SetManualArm(int armIndex)
        {
            if (armIndex >= 0 && armIndex < _armCount)
                _lastSelectedArm = armIndex;
        }

        // ===== HELPERS =====

        private float GetElapsedSeconds()
        {
            return (float)_elapsedTimer.Elapsed.TotalSeconds;
        }

        /// <summary>
        /// Sigmoid function: 1 / (1 + exp(-x)). No allocation.
        /// </summary>
        private static float Sigmoid(float x)
        {
            // Clamp to avoid overflow
            if (x > 10f) return 1f;
            if (x < -10f) return 0f;
            return 1.0f / (1.0f + (float)System.Math.Exp(-x));
        }

        /// <summary>
        /// Fast power function for temporal decay.
        /// </summary>
        private static float Pow(float baseVal, float exponent)
        {
            return (float)System.Math.Pow(baseVal, exponent);
        }
    }
}
