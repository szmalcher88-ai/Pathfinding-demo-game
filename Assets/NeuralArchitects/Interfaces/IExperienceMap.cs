// IExperienceMap.cs - Phase 1: Interface stub for Phase 2
// Interface for the multi-layer experience map that learns traversal costs

using Unity.Collections;

namespace NeuralArchitects
{
    /// <summary>
    /// Interface for the multi-layer experience map (Phase 2).
    /// Learns dynamic traversal costs from pathfinding results with lazy decay.
    /// </summary>
    public interface IExperienceMap
    {
        /// <summary>
        /// Get the learned cost at a coordinate (with lazy decay applied).
        /// Returns value in [MinCost, MaxCost] range. Default is 1.0.
        /// </summary>
        float GetCost(GridCoord coord);

        /// <summary>
        /// Get normalized average cost along a path (0-1 range).
        /// </summary>
        float GetNormalizedCost(GridCoord start, GridCoord goal);

        /// <summary>
        /// Update costs after a successful path traversal.
        /// </summary>
        void UpdateFromSuccess(NativeArray<GridCoord> path, int pathLength,
            float actualTimeMs, float expectedTimeMs);

        /// <summary>
        /// Update costs after a failed pathfinding attempt.
        /// </summary>
        void UpdateFromFailure(GridCoord start, GridCoord goal);

        /// <summary>
        /// Update a single cell's cost when it becomes blocked.
        /// </summary>
        void UpdateFromBlocked(GridCoord coord);

        /// <summary>
        /// Get visit count for a coordinate.
        /// </summary>
        int GetVisitCount(GridCoord coord);

        /// <summary>
        /// Total updates performed.
        /// </summary>
        int TotalUpdates { get; }

        /// <summary>
        /// Reset all learned data.
        /// </summary>
        void ResetLearning();
    }
}
