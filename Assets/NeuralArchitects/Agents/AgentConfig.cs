// AgentConfig.cs - Phase 3: Agent Behavior
// ScriptableObject with agent tuning parameters

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Configuration for agent behavior parameters.
    /// </summary>
    [CreateAssetMenu(fileName = "AgentConfig", menuName = "NeuralArchitects/Agent Config")]
    public class AgentConfig : ScriptableObject
    {
        // ===== MOVEMENT =====

        [Header("Movement")]
        [Tooltip("Agent movement speed in cells per second")]
        public float MoveSpeed = 5f;

        [Tooltip("Interpolation smoothing factor (0 = instant, 1 = very smooth)")]
        [Range(0f, 0.95f)]
        public float MoveSmoothFactor = 0.3f;

        // ===== ACTIONS =====

        [Header("Actions")]
        [Tooltip("Time in seconds to collect a resource")]
        public float CollectTime = 0.5f;

        [Tooltip("Time in seconds to place a block")]
        public float PlaceTime = 0.3f;

        [Tooltip("Time before agent transitions to Stuck state after no progress")]
        public float StuckTimeout = 5.0f;

        [Tooltip("Time to wait in Stuck state before retrying")]
        public float StuckRetryDelay = 2.0f;

        // ===== PATHFINDING =====

        [Header("Pathfinding")]
        [Tooltip("Max age of path requests in frames before they become stale (300 = ~5s at 60fps)")]
        public int PathRequestMaxAge = 300;

        [Tooltip("Distance in cells before agent re-requests path")]
        public int ReplanDistance = 3;

        [Tooltip("Maximum path length the agent will accept")]
        public int MaxAcceptablePathLength = 200;

        // ===== EXPLORER =====

        [Header("Explorer Role")]
        [Tooltip("Number of random cells the explorer samples to pick highest cost")]
        public int ExplorerSampleCount = 20;

        [Tooltip("ExperienceMap cost threshold — only explore cells above this")]
        public float ExplorerCostThreshold = 0.3f;

        [Tooltip("How long an explorer stays at the destination before returning")]
        public float ExplorerLingerTime = 1.0f;

        // ===== ROLE DISTRIBUTION =====

        [Header("Role Distribution")]
        [Tooltip("Percentage of agents assigned as Builders")]
        [Range(0f, 1f)]
        public float BuilderRatio = 0.6f;

        [Tooltip("Percentage of agents assigned as Couriers")]
        [Range(0f, 1f)]
        public float CourierRatio = 0.3f;

        // Explorer gets the remainder: 1 - Builder - Courier
    }
}
