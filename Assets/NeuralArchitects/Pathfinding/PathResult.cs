// PathResult.cs - Phase 1: Pathfinding Foundation
// Path result data returned by the PathfindingManager
// Fixed: removed NativeArray<GridCoord> to eliminate ownership ambiguity and memory leaks.
// Path data is now copied into a pre-allocated GridCoord[] managed array owned by the result.

namespace NeuralArchitects
{
    /// <summary>
    /// Status of a completed path request.
    /// </summary>
    public enum PathStatus : byte
    {
        Success,
        NoPathFound,
        StartBlocked,
        GoalBlocked,
        NodeLimitReached,
        Stale,
        Error
    }

    /// <summary>
    /// Result of a completed path request.
    /// Path data is copied into a managed array — no NativeArray ownership issues.
    /// Consumers should read Path[0..PathLength-1]. The array may be longer than PathLength.
    /// </summary>
    public struct PathResult
    {
        /// <summary>
        /// Request ID this result corresponds to.
        /// </summary>
        public int RequestId;

        /// <summary>
        /// Agent ID that submitted the request.
        /// </summary>
        public int AgentId;

        /// <summary>
        /// Status of the pathfinding result.
        /// </summary>
        public PathStatus Status;

        /// <summary>
        /// The computed path as a managed array. Valid indices: [0..PathLength-1].
        /// Null when Status != Success. Array may be pooled — do not hold references across frames.
        /// </summary>
        public GridCoord[] Path;

        /// <summary>
        /// Number of valid path nodes (0 if no path).
        /// </summary>
        public int PathLength;

        /// <summary>
        /// Number of nodes expanded during pathfinding.
        /// </summary>
        public int NodesExpanded;

        /// <summary>
        /// Time in milliseconds taken to compute the path.
        /// </summary>
        public float TimeMs;

        /// <summary>
        /// Name of the algorithm used.
        /// </summary>
        public string AlgorithmName;
    }
}
