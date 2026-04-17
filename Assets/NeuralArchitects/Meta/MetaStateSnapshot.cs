// MetaStateSnapshot.cs - Phase 4a: MetaArchitect
// Immutable snapshot of simulation state for MetaArchitect decision-making.

namespace NeuralArchitects
{
    /// <summary>
    /// Snapshot of simulation state collected every decision interval.
    /// Read-only struct — collected once, used by ChooseAction, then discarded.
    /// </summary>
    public struct MetaStateSnapshot
    {
        /// <summary>
        /// Normalized tower height: HighestBuiltLayer / maxLayers. Range [0, 1].
        /// </summary>
        public float TowerHeightNormalized;

        /// <summary>
        /// Number of successful deliveries in the last ~30 seconds.
        /// Derived from RewardPipeline.TotalDeliveries delta between snapshots.
        /// </summary>
        public float DeliveryRateLast30s;

        /// <summary>
        /// Congestion index from MetricsCollector. Range [0, 1].
        /// High values indicate pathfinding queue saturation.
        /// </summary>
        public float CongestionIndex;

        /// <summary>
        /// Average path length (in cells) from the last 100 successful paths.
        /// Tracked by PathfindingManager rolling buffer.
        /// </summary>
        public float AvgPathLength;

        /// <summary>
        /// Ratio of active resource nodes to total nodes. Range [0, 1].
        /// Low values indicate resource starvation.
        /// </summary>
        public float ActiveResourceRatio;

        /// <summary>
        /// Ratio of failed paths to total paths processed. Range [0, 1].
        /// High values indicate navigation problems.
        /// </summary>
        public float FailedPathRatio;

        /// <summary>
        /// Fill ratio of layer 0 (foundation). Range [0, 1].
        /// </summary>
        public float Layer0FillRatio;

        /// <summary>
        /// Fill ratio of layer 1. Range [0, 1].
        /// </summary>
        public float Layer1FillRatio;
    }
}
