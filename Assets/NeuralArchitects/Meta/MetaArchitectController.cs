// MetaArchitectController.cs - Phase 4b: MetaArchitect with LinUCB meta-learning
// Global control layer that uses a 3-armed contextual bandit to select
// configuration profiles based on simulation state.
// Arms: Conservative / Balanced / Aggressive — each maps to fixed parameter set.
// Reward: DeliveryRate - 5*Congestion - 2*FailRate

using System.Runtime.CompilerServices;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// MetaArchitect: global control layer that uses LinUCB contextual bandit
    /// to select optimal configuration profiles for tower building.
    /// 3 arms (Conservative/Balanced/Aggressive) with 8D context from MetaStateSnapshot.
    /// Adjusts TowerBuilder and ResourceManager via setters only.
    /// </summary>
    public class MetaArchitectController
    {
        // ===== CONSTANTS =====

        /// <summary>
        /// Context dimension: 8 features from MetaStateSnapshot.
        /// </summary>
        private const int META_D = 8;

        /// <summary>
        /// Number of arms (configuration profiles).
        /// </summary>
        private const int NUM_ARMS = 3;

        private const int ARM_CONSERVATIVE = 0;
        private const int ARM_BALANCED = 1;
        private const int ARM_AGGRESSIVE = 2;

        /// <summary>
        /// Reward normalization scale. Raw reward is divided by this before
        /// feeding to LinUCB arms. Keeps rewards in [-1, 1] range.
        /// </summary>
        private const float REWARD_SCALE = 10000f;

        // ===== CONFIGURATION =====

        private readonly MetaArchitectConfig _config;

        // ===== SYSTEM REFERENCES =====

        private readonly TowerBuilder _towerBuilder;
        private readonly ResourceManager _resourceManager;
        private readonly PathfindingManager _pathManager;
        private readonly MetricsCollector _metrics;
        private readonly RewardPipeline _rewardPipeline;
        private readonly int _maxLayers;

        // ===== LINUCB ARMS =====

        private readonly MetaLinUCBArm[] _arms;

        /// <summary>
        /// Fixed parameter profiles per arm.
        /// </summary>
        private readonly MetaAction[] _armProfiles;

        /// <summary>
        /// Arm names for logging.
        /// </summary>
        private static readonly string[] ArmNames = { "Conservative", "Balanced", "Aggressive" };

        // ===== STATE =====

        private float _timeSinceLastDecision;
        private int _decisionCount;
        private int _lastSelectedArm;
        private float[] _lastFeatures;
        private float _cumulativeReward;
        private float _lastReward;

        // ===== CURRENT ACTION =====

        private MetaAction _currentAction;

        // ===== DELIVERY RATE TRACKING =====

        private int[] _deliverySnapshots;
        private int _deliverySnapshotIndex;
        private int _deliverySnapshotCount;
        private const int DELIVERY_WINDOW_SLOTS = 3;

        // ===== CACHED ARRAYS (zero alloc after construction) =====

        private readonly float[] _cachedFeatures;
        private readonly float[] _armScores;
        private readonly float[] _exploitScores;
        private readonly float[] _exploreScores;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a MetaArchitect controller with LinUCB meta-learning.
        /// </summary>
        public MetaArchitectController(
            MetaArchitectConfig config,
            TowerBuilder towerBuilder,
            ResourceManager resourceManager,
            PathfindingManager pathManager,
            MetricsCollector metrics,
            RewardPipeline rewardPipeline,
            int maxLayers)
        {
            _config = config;
            _towerBuilder = towerBuilder;
            _resourceManager = resourceManager;
            _pathManager = pathManager;
            _metrics = metrics;
            _rewardPipeline = rewardPipeline;
            _maxLayers = maxLayers;

            _timeSinceLastDecision = 0f;
            _decisionCount = 0;
            _lastSelectedArm = ARM_BALANCED;
            _cumulativeReward = 0f;

            // Cached arrays
            _cachedFeatures = new float[META_D];
            _lastFeatures = new float[META_D];
            _armScores = new float[NUM_ARMS];
            _exploitScores = new float[NUM_ARMS];
            _exploreScores = new float[NUM_ARMS];

            // Create 3 LinUCB arms with ridge lambda=0.001
            _arms = new MetaLinUCBArm[NUM_ARMS];
            _arms[ARM_CONSERVATIVE] = new MetaLinUCBArm("Conservative", 0.001f);
            _arms[ARM_BALANCED] = new MetaLinUCBArm("Balanced", 0.001f);
            _arms[ARM_AGGRESSIVE] = new MetaLinUCBArm("Aggressive", 0.001f);

            // Fixed parameter profiles
            _armProfiles = new MetaAction[NUM_ARMS];
            _armProfiles[ARM_CONSERVATIVE].PromotionThreshold = 0.55f;
            _armProfiles[ARM_CONSERVATIVE].RampFillThreshold = 0.50f;
            _armProfiles[ARM_CONSERVATIVE].ResourceRespawnTime = 8.0f;

            _armProfiles[ARM_BALANCED].PromotionThreshold = 0.40f;
            _armProfiles[ARM_BALANCED].RampFillThreshold = 0.40f;
            _armProfiles[ARM_BALANCED].ResourceRespawnTime = 10.0f;

            _armProfiles[ARM_AGGRESSIVE].PromotionThreshold = 0.30f;
            _armProfiles[ARM_AGGRESSIVE].RampFillThreshold = 0.30f;
            _armProfiles[ARM_AGGRESSIVE].ResourceRespawnTime = 6.0f;

            // Initialize action to Balanced defaults
            _currentAction = _armProfiles[ARM_BALANCED];

            // Delivery rate ring buffer
            _deliverySnapshots = new int[DELIVERY_WINDOW_SLOTS];
            _deliverySnapshotIndex = 0;
            _deliverySnapshotCount = 0;

            Debug.Log(string.Concat("[MetaArchitect] Config loaded: enabled=",
                config.Enabled.ToString(), " interval=", config.DecisionInterval.ToString("F0"),
                " alpha=", config.MetaAlpha.ToString("F1"),
                " | arms=", NUM_ARMS.ToString(), " context=", META_D.ToString(), "D",
                " maxLayers=", maxLayers.ToString()));
        }

        // ===== PUBLIC API =====

        /// <summary>
        /// Current action parameters (last applied).
        /// </summary>
        public MetaAction CurrentAction { get { return _currentAction; } }

        /// <summary>
        /// Number of decisions made since creation.
        /// </summary>
        public int DecisionCount { get { return _decisionCount; } }

        /// <summary>
        /// Index of the last selected arm.
        /// </summary>
        public int LastSelectedArm { get { return _lastSelectedArm; } }

        /// <summary>
        /// Cumulative reward across all decisions.
        /// </summary>
        public float CumulativeReward { get { return _cumulativeReward; } }

        // ===== READ-ONLY GETTERS (for visualization — never mutate state) =====

        /// <summary>
        /// Get the exploitation score component for a specific arm.
        /// Returns 0 if arm index is out of range or not enough decisions made.
        /// </summary>
        public float GetExploitScore(int armIndex)
        {
            if (armIndex < 0 || armIndex >= NUM_ARMS) return 0f;
            return _exploitScores[armIndex];
        }

        /// <summary>
        /// Get the exploration score component for a specific arm.
        /// Returns 0 if arm index is out of range or not enough decisions made.
        /// </summary>
        public float GetExploreScore(int armIndex)
        {
            if (armIndex < 0 || armIndex >= NUM_ARMS) return 0f;
            return _exploreScores[armIndex];
        }

        /// <summary>
        /// Get the most recent reward value (from last decision).
        /// </summary>
        public float GetLastReward()
        {
            return _lastReward;
        }

        /// <summary>
        /// Get how many times a specific arm has been selected.
        /// </summary>
        public int GetArmPulls(int armIndex)
        {
            if (armIndex < 0 || armIndex >= NUM_ARMS) return 0;
            return _arms[armIndex].PullCount;
        }

        // ===== TICK =====

        /// <summary>
        /// Tick the MetaArchitect. Every DecisionInterval seconds:
        /// 1. Compute reward for previous arm selection
        /// 2. Update previous arm with reward
        /// 3. Collect new snapshot
        /// 4. Select new arm via LinUCB
        /// 5. Apply action
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!_config.Enabled) return;

            _timeSinceLastDecision += deltaTime;

            if (_timeSinceLastDecision < _config.DecisionInterval) return;
            _timeSinceLastDecision = 0f;

            // Collect snapshot
            MetaStateSnapshot snapshot = CollectSnapshot();

            // Build feature vector from snapshot
            BuildFeatureVector(snapshot, _cachedFeatures);

            // Step 1: Compute reward and update PREVIOUS arm (skip first decision)
            float normalizedReward = 0f;
            if (_decisionCount > 0)
            {
                // Hybrid reward already in [-1, 1] range
                normalizedReward = ComputeReward(snapshot);

                _arms[_lastSelectedArm].Update(_lastFeatures, normalizedReward);
                _cumulativeReward += normalizedReward;
                _lastReward = normalizedReward;
            }

            // Step 2: Select arm — forced exploration for first NUM_ARMS decisions
            int bestArm;

            if (_decisionCount < NUM_ARMS)
            {
                // Force each arm to be tried once before LinUCB scoring kicks in
                bestArm = _decisionCount;
            }
            else
            {
                // LinUCB UCB scores with exploit/explore decomposition
                float alpha = _config.MetaAlpha;
                bestArm = ARM_BALANCED;
                float bestScore = float.MinValue;

                for (int a = 0; a < NUM_ARMS; a++)
                {
                    _arms[a].ComputeScoreComponents(_cachedFeatures, alpha,
                        out _exploitScores[a], out _exploreScores[a]);
                    _armScores[a] = _exploitScores[a] + _exploreScores[a];
                    if (_armScores[a] > bestScore)
                    {
                        bestScore = _armScores[a];
                        bestArm = a;
                    }
                }
            }

            // Step 3: Apply the selected arm's profile
            MetaAction action = _armProfiles[bestArm];
            ApplyAction(action);
            _currentAction = action;

            // Save state for next reward update
            _lastSelectedArm = bestArm;
            for (int i = 0; i < META_D; i++)
                _lastFeatures[i] = _cachedFeatures[i];

            _decisionCount++;

            // Log decision with exploit/explore decomposition
            if (_decisionCount <= NUM_ARMS)
            {
                // Forced exploration phase
                Debug.Log(string.Concat(
                    "[MetaArchitect] FORCED arm=", bestArm.ToString(),
                    "(", ArmNames[bestArm], ")",
                    " decision=", _decisionCount.ToString(), "/", NUM_ARMS.ToString(),
                    " | height=", snapshot.TowerHeightNormalized.ToString("F2"),
                    " L0=", snapshot.Layer0FillRatio.ToString("F2"),
                    " L1=", snapshot.Layer1FillRatio.ToString("F2")));
            }
            else
            {
                Debug.Log(string.Concat(
                    "[MetaArchitect] arm=", bestArm.ToString(),
                    "(", ArmNames[bestArm], ")",
                    " exploit=[", _exploitScores[0].ToString("F3"),
                    "/", _exploitScores[1].ToString("F3"),
                    "/", _exploitScores[2].ToString("F3"), "]",
                    " explore=[", _exploreScores[0].ToString("F3"),
                    "/", _exploreScores[1].ToString("F3"),
                    "/", _exploreScores[2].ToString("F3"), "]",
                    " reward=", normalizedReward.ToString("F3"),
                    " pulls=[", _arms[0].PullCount.ToString(),
                    "/", _arms[1].PullCount.ToString(),
                    "/", _arms[2].PullCount.ToString(), "]",
                    " | height=", snapshot.TowerHeightNormalized.ToString("F2"),
                    " L0=", snapshot.Layer0FillRatio.ToString("F2"),
                    " L1=", snapshot.Layer1FillRatio.ToString("F2")));
            }
        }

        // ===== SNAPSHOT COLLECTION =====

        /// <summary>
        /// Collect current simulation state from all subsystems.
        /// </summary>
        private MetaStateSnapshot CollectSnapshot()
        {
            MetaStateSnapshot snapshot;

            // Tower height
            snapshot.TowerHeightNormalized = _maxLayers > 0
                ? (float)_towerBuilder.HighestBuiltLayer / _maxLayers
                : 0f;

            // Delivery rate: track via ring buffer of TotalDeliveries snapshots
            int currentDeliveries = _rewardPipeline != null ? _rewardPipeline.TotalDeliveries : 0;
            _deliverySnapshots[_deliverySnapshotIndex] = currentDeliveries;
            _deliverySnapshotIndex = (_deliverySnapshotIndex + 1) % DELIVERY_WINDOW_SLOTS;
            if (_deliverySnapshotCount < DELIVERY_WINDOW_SLOTS) _deliverySnapshotCount++;

            // Compute rate: delta between current and oldest snapshot
            if (_deliverySnapshotCount >= 2)
            {
                int oldestIdx = (_deliverySnapshotIndex - _deliverySnapshotCount + DELIVERY_WINDOW_SLOTS) % DELIVERY_WINDOW_SLOTS;
                int oldestDeliveries = _deliverySnapshots[oldestIdx];
                snapshot.DeliveryRateLast30s = (float)(currentDeliveries - oldestDeliveries);
            }
            else
            {
                snapshot.DeliveryRateLast30s = 0f;
            }

            // Congestion
            snapshot.CongestionIndex = _metrics.CongestionIndex;

            // Average path length
            snapshot.AvgPathLength = _pathManager.GetAvgPathLength();

            // Active resource ratio
            int totalNodes = _resourceManager.TotalNodeCount;
            snapshot.ActiveResourceRatio = totalNodes > 0
                ? (float)_resourceManager.ActiveNodeCount / totalNodes
                : 1f;

            // Failed path ratio
            snapshot.FailedPathRatio = _pathManager.GetFailedPathRatio();

            // Layer fill ratios
            snapshot.Layer0FillRatio = _towerBuilder.GetLayerFillRatio(0);
            snapshot.Layer1FillRatio = _towerBuilder.GetLayerFillRatio(1);

            return snapshot;
        }

        // ===== FEATURE VECTOR =====

        /// <summary>
        /// Build normalized 8D feature vector from snapshot.
        /// All values already in [0,1] range except DeliveryRateLast30s and AvgPathLength.
        /// </summary>
        private static void BuildFeatureVector(MetaStateSnapshot snapshot, float[] features)
        {
            features[0] = snapshot.TowerHeightNormalized;           // [0, 1]
            features[1] = snapshot.DeliveryRateLast30s * 0.01f;     // normalize: 100 deliveries/30s → 1.0
            features[2] = snapshot.CongestionIndex;                  // [0, 1]
            features[3] = snapshot.AvgPathLength * 0.01f;           // normalize: 100 cells → 1.0
            features[4] = snapshot.ActiveResourceRatio;              // [0, 1]
            features[5] = snapshot.FailedPathRatio;                  // [0, 1]
            features[6] = snapshot.Layer0FillRatio;                  // [0, 1]
            features[7] = snapshot.Layer1FillRatio;                  // [0, 1]

            // Clamp all to [0, 2] to prevent numerical issues from extreme values
            for (int i = 0; i < META_D; i++)
            {
                if (features[i] < 0f) features[i] = 0f;
                if (features[i] > 2f) features[i] = 2f;
            }
        }

        // ===== REWARD COMPUTATION =====

        /// <summary>
        /// Hybrid reward: 60% delivery efficiency + 40% tower progress.
        /// Delivery: normalized delivery rate with congestion/failure penalties.
        /// Tower progress: continuous metric (highestLayer + fillOnHighest) / maxLayers.
        /// Returns value in [-1, 1] — no REWARD_SCALE division needed.
        /// </summary>
        private float ComputeReward(MetaStateSnapshot snapshot)
        {
            // Delivery component: normalize raw rate to ~[0,1], penalize congestion/failures
            float deliveryNorm = snapshot.DeliveryRateLast30s / REWARD_SCALE;
            if (deliveryNorm > 1f) deliveryNorm = 1f;
            if (deliveryNorm < 0f) deliveryNorm = 0f;
            float deliveryReward = deliveryNorm
                                   - 0.3f * snapshot.CongestionIndex
                                   - 0.2f * snapshot.FailedPathRatio;

            // Tower progress: continuous [0, 1] — changes smoothly as blocks are placed
            int highestLayer = _towerBuilder.HighestBuiltLayer;
            float fillOnHighest = _towerBuilder.GetLayerFillRatio(highestLayer);
            float towerProgress = _maxLayers > 0
                ? (highestLayer + fillOnHighest) / _maxLayers
                : 0f;

            // Hybrid: 60% delivery + 40% tower progress
            float hybrid = 0.6f * deliveryReward + 0.4f * towerProgress;

            // Clamp to [-1, 1]
            if (hybrid > 1f) hybrid = 1f;
            if (hybrid < -1f) hybrid = -1f;
            return hybrid;
        }

        // ===== ACTION APPLICATION =====

        /// <summary>
        /// Apply the chosen action by calling setters on existing systems.
        /// </summary>
        private void ApplyAction(MetaAction action)
        {
            _towerBuilder.SetPromotionThreshold(action.PromotionThreshold);
            _towerBuilder.SetRampFillThreshold(action.RampFillThreshold);
            _resourceManager.SetRespawnTime(action.ResourceRespawnTime);
        }

        // =========================================================================
        // ===== MetaLinUCBArm: self-contained 8D LinUCB arm for meta-learning =====
        // =========================================================================

        /// <summary>
        /// Single arm of the meta-level LinUCB contextual bandit.
        /// 8D context (MetaStateSnapshot features). Same math as LinUCBArm but
        /// parameterized for META_D=8 instead of the pathfinding-level D=6.
        /// Maintains A_inv (8x8), b (8), theta (8). Sherman-Morrison O(d^2) update.
        /// </summary>
        private class MetaLinUCBArm
        {
            // ===== STATE =====

            private readonly float[] _aInv;      // META_D * META_D = 64
            private readonly float[] _b;          // META_D = 8
            private readonly float[] _theta;      // META_D = 8
            private readonly float[] _tempVec;    // META_D = 8

            /// <summary>
            /// Number of times this arm has been pulled.
            /// </summary>
            public int PullCount { get; private set; }

            /// <summary>
            /// Total reward accumulated by this arm.
            /// </summary>
            public float TotalReward { get; private set; }

            /// <summary>
            /// Name/label for debug display.
            /// </summary>
            public string Name { get; private set; }

            // ===== CONSTRUCTOR =====

            /// <summary>
            /// Create a new MetaLinUCB arm. A_inv initialized to (1/lambda)*I.
            /// </summary>
            public MetaLinUCBArm(string name, float ridgeLambda)
            {
                Name = name;

                _aInv = new float[META_D * META_D];
                _b = new float[META_D];
                _theta = new float[META_D];
                _tempVec = new float[META_D];

                PullCount = 0;
                TotalReward = 0f;

                float invLambda = 1.0f / ridgeLambda;
                for (int i = 0; i < META_D; i++)
                {
                    _aInv[i * META_D + i] = invLambda;
                }
            }

            // ===== SCORE =====

            /// <summary>
            /// Compute UCB score: theta^T * x + alpha * sqrt(x^T * A_inv * x).
            /// </summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public float ComputeScore(float[] context, float alpha)
            {
                float exploit, explore;
                ComputeScoreComponents(context, alpha, out exploit, out explore);
                return exploit + explore;
            }

            /// <summary>
            /// Compute UCB score with exploit/explore decomposition for diagnostics.
            /// </summary>
            public void ComputeScoreComponents(float[] context, float alpha,
                out float exploitation, out float exploration)
            {
                // theta = A_inv * b
                MatVec(_aInv, _b, _theta);

                // exploitation = theta^T * x
                exploitation = VecDot(_theta, context);

                // exploration = alpha * sqrt(x^T * A_inv * x)
                MatVec(_aInv, context, _tempVec);
                float xAx = VecDot(context, _tempVec);
                if (xAx < 0f) xAx = 0f;

                exploration = alpha * (float)System.Math.Sqrt(xAx);
            }

            // ===== UPDATE =====

            /// <summary>
            /// Update arm after observing reward. Sherman-Morrison for A_inv in O(d^2).
            /// </summary>
            public void Update(float[] context, float reward)
            {
                PullCount++;
                TotalReward += reward;

                // b += reward * x
                for (int i = 0; i < META_D; i++)
                {
                    _b[i] += reward * context[i];
                }

                // Sherman-Morrison: A_inv_new = A_inv - (A_inv*x * x^T*A_inv) / (1 + x^T*A_inv*x)
                MatVec(_aInv, context, _tempVec);
                float denom = 1.0f + VecDot(context, _tempVec);
                if (denom < 1e-10f) denom = 1e-10f;
                float invDenom = 1.0f / denom;

                for (int i = 0; i < META_D; i++)
                {
                    float ti = _tempVec[i] * invDenom;
                    int row = i * META_D;
                    for (int j = 0; j < META_D; j++)
                    {
                        _aInv[row + j] -= ti * _tempVec[j];
                    }
                }
            }

            // ===== INLINE LINEAR ALGEBRA =====

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static void MatVec(float[] mat, float[] vec, float[] result)
            {
                for (int i = 0; i < META_D; i++)
                {
                    float sum = 0f;
                    int row = i * META_D;
                    for (int j = 0; j < META_D; j++)
                    {
                        sum += mat[row + j] * vec[j];
                    }
                    result[i] = sum;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static float VecDot(float[] a, float[] b)
            {
                float sum = 0f;
                for (int i = 0; i < META_D; i++)
                {
                    sum += a[i] * b[i];
                }
                return sum;
            }
        }
    }
}
