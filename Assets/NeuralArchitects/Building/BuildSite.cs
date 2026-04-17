// BuildSite.cs - Phase 3: Building Logic
// Build target struct representing where a block should be placed

namespace NeuralArchitects
{
    /// <summary>
    /// A build target describing where a block should be placed.
    /// </summary>
    public struct BuildSite
    {
        /// <summary>
        /// The cell where the block will be placed.
        /// </summary>
        public GridCoord TargetCell;

        /// <summary>
        /// The adjacent walkable cell where the agent stands to place the block.
        /// </summary>
        public GridCoord StandingCell;

        /// <summary>
        /// Build priority (higher = more important). Foundation and structural support get higher priority.
        /// </summary>
        public int Priority;

        /// <summary>
        /// Whether this site is currently available for claiming.
        /// </summary>
        public bool IsAvailable;

        /// <summary>
        /// Agent ID that has claimed this site (-1 = unclaimed).
        /// </summary>
        public int ClaimedByAgent;
    }
}
