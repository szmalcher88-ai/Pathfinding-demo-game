// PathRequest.cs - Phase 1: Pathfinding Foundation
// Path request data for the PathfindingManager queue

namespace NeuralArchitects
{
    /// <summary>
    /// Priority levels for path requests.
    /// </summary>
    public enum PathPriority : byte
    {
        Low = 0,
        Normal = 1,
        High = 2,
        Critical = 3
    }

    /// <summary>
    /// A queued path request submitted by an agent or system.
    /// </summary>
    public struct PathRequest
    {
        /// <summary>
        /// Unique request ID for tracking.
        /// </summary>
        public int RequestId;

        /// <summary>
        /// ID of the requesting agent.
        /// </summary>
        public int AgentId;

        /// <summary>
        /// Starting coordinate.
        /// </summary>
        public GridCoord Start;

        /// <summary>
        /// Goal coordinate.
        /// </summary>
        public GridCoord Goal;

        /// <summary>
        /// Request priority for queue ordering.
        /// </summary>
        public PathPriority Priority;

        /// <summary>
        /// Frame number when this request was submitted (for staleness detection).
        /// </summary>
        public int SubmitFrame;

        /// <summary>
        /// Maximum age in frames before the request is considered stale and discarded.
        /// </summary>
        public int MaxAgeFrames;

        /// <summary>
        /// Check if this request is stale based on current frame.
        /// </summary>
        public bool IsStale(int currentFrame)
        {
            return MaxAgeFrames > 0 && (currentFrame - SubmitFrame) > MaxAgeFrames;
        }
    }
}
