// ObstacleConfig.cs — Obstacle Mechanics
// ScriptableObject configuration for player-placed obstacles.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Configuration for obstacle placement costs, lifetimes, and sizes.
    /// </summary>
    [CreateAssetMenu(fileName = "ObstacleConfig", menuName = "NeuralArchitects/Obstacle Config")]
    public class ObstacleConfig : ScriptableObject
    {
        // ===== CLUSTER =====

        [Header("Cluster Obstacle")]
        [Tooltip("Entropy cost to place a cluster")]
        public float ClusterEntropyCost = 20f;

        [Tooltip("Cluster lifetime in seconds")]
        public float ClusterLifetime = 45f;

        [Tooltip("Radius around click point to pick cells")]
        public int ClusterRadius = 2;

        [Tooltip("Minimum blocking cubes per cluster")]
        public int ClusterMinBlocks = 4;

        [Tooltip("Maximum blocking cubes per cluster")]
        public int ClusterMaxBlocks = 8;

        // ===== BARRIER =====

        [Header("Barrier Obstacle")]
        [Tooltip("Entropy cost to place a barrier")]
        public float BarrierEntropyCost = 35f;

        [Tooltip("Barrier lifetime in seconds")]
        public float BarrierLifetime = 40f;

        [Tooltip("Barrier length in cells")]
        public int BarrierLength = 5;

        [Tooltip("Barrier width in cells")]
        public int BarrierWidth = 1;

        // ===== TERRAIN DISTORTION =====

        [Header("Terrain Distortion")]
        [Tooltip("Entropy cost to place a terrain distortion")]
        public float TerrainEntropyCost = 15f;

        [Tooltip("Terrain distortion lifetime in seconds")]
        public float TerrainLifetime = 30f;

        [Tooltip("Radius of affected area")]
        public int TerrainRadius = 3;

        [Tooltip("Min time a raised block stays up before retracting")]
        public float TerrainRaisedTimeMin = 0.8f;

        [Tooltip("Max time a raised block stays up before retracting")]
        public float TerrainRaisedTimeMax = 1.2f;

        [Tooltip("Min time a lowered block stays down before rising")]
        public float TerrainLoweredTimeMin = 0.5f;

        [Tooltip("Max time a lowered block stays down before rising")]
        public float TerrainLoweredTimeMax = 1.5f;

        // ===== GENERAL =====

        [Header("General")]
        [Tooltip("Maximum number of active obstacles at once")]
        public int MaxActiveObstacles = 20;

        [Tooltip("Cooldown between obstacle placements in seconds")]
        public float PlacementCooldown = 2f;

        // ===== HELPERS =====

        /// <summary>
        /// Get entropy cost for a given obstacle type.
        /// </summary>
        public float GetCost(ObstacleType type)
        {
            if (type == ObstacleType.Cluster) return ClusterEntropyCost;
            if (type == ObstacleType.Barrier) return BarrierEntropyCost;
            return TerrainEntropyCost;
        }

        /// <summary>
        /// Get lifetime for a given obstacle type.
        /// </summary>
        public float GetLifetime(ObstacleType type)
        {
            if (type == ObstacleType.Cluster) return ClusterLifetime;
            if (type == ObstacleType.Barrier) return BarrierLifetime;
            return TerrainLifetime;
        }
    }
}
