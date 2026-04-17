// IMetaController.cs - Phase 1: Interface stub for Phase 2
// Interface for the LinUCB meta-controller that selects pathfinding algorithms

namespace NeuralArchitects
{
    /// <summary>
    /// Algorithm identifiers for the meta-controller.
    /// </summary>
    public enum PathfindingAlgorithm : byte
    {
        AStar = 0,
        BFS = 1
    }

    /// <summary>
    /// Operating mode for the meta-controller.
    /// </summary>
    public enum MetaControllerMode : byte
    {
        Manual,
        RuleBased,
        LinUCB
    }

    /// <summary>
    /// Interface for the adaptive algorithm selector (Phase 2).
    /// Selects which pathfinding algorithm to use based on context features.
    /// </summary>
    public interface IMetaController
    {
        /// <summary>
        /// Current operating mode.
        /// </summary>
        MetaControllerMode Mode { get; set; }

        /// <summary>
        /// Select the best algorithm for the given context.
        /// Features: [obstacleDensity, normalizedDistance, openSpaceRatio, verticalDistance, experienceCost].
        /// </summary>
        PathfindingAlgorithm Select(float[] features);

        /// <summary>
        /// Update the model with a reward signal after observing algorithm performance.
        /// Reward is typically -timeMs (negative execution time).
        /// </summary>
        void Update(PathfindingAlgorithm algorithm, float[] features, float reward);

        /// <summary>
        /// Reset all learned parameters.
        /// </summary>
        void ResetLearning();

        /// <summary>
        /// Total reward accumulated.
        /// </summary>
        float TotalReward { get; }
    }
}
