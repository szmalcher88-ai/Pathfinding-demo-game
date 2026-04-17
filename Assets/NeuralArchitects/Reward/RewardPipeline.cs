// RewardPipeline.cs - Phase 2: Reward Pipeline
// Hierarchical micro/meso/macro reward system.
// Micro = per-delivery, Meso = 10s window (feeds LinUCB), Macro = 60s window (display only).

using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NeuralArchitects
{
    /// <summary>
    /// Hierarchical reward pipeline with three tiers:
    /// - Micro: per-delivery instant reward (stored, not directly used for learning)
    /// - Meso: 10-second aggregation window — this feeds LinUCBController.UpdateReward()
    /// - Macro: 60-second aggregation window — display/analytics only
    /// </summary>
    public class RewardPipeline
    {
        // ===== CONFIGURATION =====

        /// <summary>
        /// Meso window duration in seconds (aggregation period for LinUCB reward).
        /// </summary>
        public float MesoWindowSeconds { get; private set; }

        /// <summary>
        /// Macro window duration in seconds (display/analytics period).
        /// </summary>
        public float MacroWindowSeconds { get; private set; }

        // ===== MICRO TIER =====

        private float _microTotalReward;
        private int _microDeliveryCount;
        private float _microTotalPathCost;

        // ===== MESO TIER =====

        private float _mesoAccumulatedReward;
        private int _mesoDeliveryCount;
        private float _mesoTotalPathCost;
        private float _mesoLastFlushTime;

        /// <summary>
        /// Average meso reward per delivery in the last window.
        /// </summary>
        public float MesoAvgRewardPerDelivery { get; private set; }

        /// <summary>
        /// Total deliveries in the last meso window.
        /// </summary>
        public int MesoLastWindowDeliveries { get; private set; }

        /// <summary>
        /// Total meso reward in the last window.
        /// </summary>
        public float MesoLastWindowReward { get; private set; }

        // ===== MACRO TIER =====

        private float _macroAccumulatedReward;
        private int _macroDeliveryCount;
        private float _macroTotalPathCost;
        private float _macroLastFlushTime;

        /// <summary>
        /// Average macro reward per delivery in the last window.
        /// </summary>
        public float MacroAvgRewardPerDelivery { get; private set; }

        /// <summary>
        /// Total deliveries in the last macro window.
        /// </summary>
        public int MacroLastWindowDeliveries { get; private set; }

        /// <summary>
        /// Total macro reward in the last window.
        /// </summary>
        public float MacroLastWindowReward { get; private set; }

        // ===== LINUCB REFERENCE =====

        private LinUCBController _controller;

        // ===== TIMING =====

        private readonly Stopwatch _timer;

        // ===== LIFETIME STATS =====

        /// <summary>
        /// Total deliveries recorded since creation.
        /// </summary>
        public int TotalDeliveries { get { return _microDeliveryCount; } }

        /// <summary>
        /// Total reward accumulated since creation.
        /// </summary>
        public float TotalReward { get { return _microTotalReward; } }

        /// <summary>
        /// Average path cost across all deliveries.
        /// </summary>
        public float AveragePathCost
        {
            get { return _microDeliveryCount > 0 ? _microTotalPathCost / _microDeliveryCount : 0f; }
        }

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a reward pipeline with specified window durations.
        /// </summary>
        public RewardPipeline(float mesoWindowSeconds = 10f, float macroWindowSeconds = 60f)
        {
            MesoWindowSeconds = mesoWindowSeconds;
            MacroWindowSeconds = macroWindowSeconds;

            _timer = new Stopwatch();
            _timer.Start();

            float now = GetElapsedSeconds();
            _mesoLastFlushTime = now;
            _macroLastFlushTime = now;
        }

        /// <summary>
        /// Set the LinUCB controller that receives meso reward updates.
        /// </summary>
        public void SetController(LinUCBController controller)
        {
            _controller = controller;
        }

        // ===== DELIVERY REGISTRATION =====

        /// <summary>
        /// Register a completed delivery with its associated path cost.
        /// The reward is computed as negative path cost (lower cost = higher reward).
        /// This feeds into all three reward tiers.
        /// </summary>
        public void RegisterDelivery(float pathCost)
        {
            // Micro: instant reward = negative path cost (lower is better)
            float microReward = -pathCost;

            _microTotalReward += microReward;
            _microDeliveryCount++;
            _microTotalPathCost += pathCost;

            // Meso: accumulate
            _mesoAccumulatedReward += microReward;
            _mesoDeliveryCount++;
            _mesoTotalPathCost += pathCost;

            // Macro: accumulate
            _macroAccumulatedReward += microReward;
            _macroDeliveryCount++;
            _macroTotalPathCost += pathCost;
        }

        /// <summary>
        /// Register a path result directly (for integration with PathfindingManager).
        /// Uses TimeMs as the path cost signal.
        /// </summary>
        public void RegisterPathResult(PathResult result)
        {
            if (result.Status == PathStatus.Success)
            {
                RegisterDelivery(result.TimeMs);
            }
            else if (result.Status != PathStatus.Stale)
            {
                // Failed paths get a penalty reward
                float penaltyReward = -result.TimeMs * 2f;
                _microTotalReward += penaltyReward;
                _microDeliveryCount++;

                _mesoAccumulatedReward += penaltyReward;
                _mesoDeliveryCount++;

                _macroAccumulatedReward += penaltyReward;
                _macroDeliveryCount++;
            }
        }

        // ===== TICK =====

        /// <summary>
        /// Tick the reward pipeline. Flushes meso/macro windows at their intervals.
        /// Call this once per frame.
        /// </summary>
        public void Tick()
        {
            float now = GetElapsedSeconds();

            // Meso flush
            if (now - _mesoLastFlushTime >= MesoWindowSeconds)
            {
                FlushMeso();
                _mesoLastFlushTime = now;
            }

            // Macro flush
            if (now - _macroLastFlushTime >= MacroWindowSeconds)
            {
                FlushMacro();
                _macroLastFlushTime = now;
            }
        }

        // ===== FLUSH =====

        private void FlushMeso()
        {
            MesoLastWindowDeliveries = _mesoDeliveryCount;
            MesoLastWindowReward = _mesoAccumulatedReward;
            MesoAvgRewardPerDelivery = _mesoDeliveryCount > 0
                ? _mesoAccumulatedReward / _mesoDeliveryCount
                : 0f;

            // Feed aggregated reward to LinUCB controller
            if (_controller != null && _mesoDeliveryCount > 0)
            {
                // Normalize reward: average per-delivery reward in this window
                _controller.UpdateReward(MesoAvgRewardPerDelivery);
            }

            // Reset meso accumulators
            _mesoAccumulatedReward = 0f;
            _mesoDeliveryCount = 0;
            _mesoTotalPathCost = 0f;
        }

        private void FlushMacro()
        {
            MacroLastWindowDeliveries = _macroDeliveryCount;
            MacroLastWindowReward = _macroAccumulatedReward;
            MacroAvgRewardPerDelivery = _macroDeliveryCount > 0
                ? _macroAccumulatedReward / _macroDeliveryCount
                : 0f;

            // Reset macro accumulators
            _macroAccumulatedReward = 0f;
            _macroDeliveryCount = 0;
            _macroTotalPathCost = 0f;
        }

        // ===== HELPERS =====

        private float GetElapsedSeconds()
        {
            return (float)_timer.Elapsed.TotalSeconds;
        }

        /// <summary>
        /// Reset all accumulators and stats.
        /// </summary>
        public void Reset()
        {
            _microTotalReward = 0f;
            _microDeliveryCount = 0;
            _microTotalPathCost = 0f;

            _mesoAccumulatedReward = 0f;
            _mesoDeliveryCount = 0;
            _mesoTotalPathCost = 0f;

            _macroAccumulatedReward = 0f;
            _macroDeliveryCount = 0;
            _macroTotalPathCost = 0f;

            MesoAvgRewardPerDelivery = 0f;
            MesoLastWindowDeliveries = 0;
            MesoLastWindowReward = 0f;

            MacroAvgRewardPerDelivery = 0f;
            MacroLastWindowDeliveries = 0;
            MacroLastWindowReward = 0f;

            float now = GetElapsedSeconds();
            _mesoLastFlushTime = now;
            _macroLastFlushTime = now;
        }
    }
}
