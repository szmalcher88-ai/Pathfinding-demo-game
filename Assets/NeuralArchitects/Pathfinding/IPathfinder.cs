// IPathfinder.cs - Phase 1: Pathfinding Foundation
// Strategy pattern interface for multi-layer pathfinding algorithms

using Unity.Collections;

namespace NeuralArchitects
{
    /// <summary>
    /// Strategy interface for pathfinding algorithms operating on multi-layer grids.
    /// </summary>
    public interface IPathfinder
    {
        /// <summary>
        /// Algorithm name for debugging and UI.
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Find path from start to goal on the shared grid.
        /// Fills the provided NativeList with path coordinates. Returns true if path found.
        /// </summary>
        bool FindPath(GridCoord start, GridCoord goal, SharedGrid grid,
            ref NativeList<GridCoord> path, PathfindingConfig config);

        /// <summary>
        /// Reset internal state for reuse.
        /// </summary>
        void Reset();

        /// <summary>
        /// Number of nodes expanded during last FindPath call.
        /// </summary>
        int LastNodesExpanded { get; }
    }

    /// <summary>
    /// Runtime pathfinding parameters passed to algorithms.
    /// </summary>
    public struct PathfindingConfig
    {
        /// <summary>
        /// Max nodes the algorithm can expand before giving up.
        /// </summary>
        public int MaxNodes;

        /// <summary>
        /// A* heuristic weight (1.0 = optimal, higher = greedy).
        /// </summary>
        public float HeuristicWeight;

        /// <summary>
        /// Cost penalty for traversing a ramp between layers.
        /// </summary>
        public float LayerTransitionPenalty;

        /// <summary>
        /// Create config from GridConfig ScriptableObject.
        /// </summary>
        public static PathfindingConfig FromGridConfig(GridConfig gridConfig)
        {
            return new PathfindingConfig
            {
                MaxNodes = gridConfig.MaxNodesPerPath,
                HeuristicWeight = gridConfig.HeuristicWeight,
                LayerTransitionPenalty = gridConfig.LayerTransitionPenalty
            };
        }

        /// <summary>
        /// Default config for testing.
        /// </summary>
        public static PathfindingConfig Default
        {
            get
            {
                return new PathfindingConfig
                {
                    MaxNodes = 5000,
                    HeuristicWeight = 1.2f,
                    LayerTransitionPenalty = 10f
                };
            }
        }
    }
}
