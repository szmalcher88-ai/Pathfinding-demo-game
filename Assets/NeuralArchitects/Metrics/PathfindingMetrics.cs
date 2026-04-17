// PathfindingMetrics.cs - Phase 1: Metrics Foundation
// Per-frame pathfinding metrics data structure

namespace NeuralArchitects
{
    /// <summary>
    /// Snapshot of pathfinding metrics for a single frame.
    /// </summary>
    public struct PathfindingMetrics
    {
        /// <summary>
        /// Frame number this snapshot belongs to.
        /// </summary>
        public int FrameNumber;

        /// <summary>
        /// Number of paths computed this frame.
        /// </summary>
        public int PathsComputed;

        /// <summary>
        /// Number of paths that failed this frame.
        /// </summary>
        public int PathsFailed;

        /// <summary>
        /// Total nodes expanded across all paths this frame.
        /// </summary>
        public int TotalNodesExpanded;

        /// <summary>
        /// Average nodes expanded per path this frame.
        /// </summary>
        public float AvgNodesPerPath;

        /// <summary>
        /// Total pathfinding time in milliseconds this frame.
        /// </summary>
        public float TotalTimeMs;

        /// <summary>
        /// Average pathfinding time per path in milliseconds.
        /// </summary>
        public float AvgTimePerPathMs;

        /// <summary>
        /// Number of pending requests at end of frame.
        /// </summary>
        public int PendingRequests;

        /// <summary>
        /// Average path length in nodes this frame.
        /// </summary>
        public float AvgPathLength;

        /// <summary>
        /// Number of stale requests discarded this frame.
        /// </summary>
        public int StaleRequestsDiscarded;
    }
}
