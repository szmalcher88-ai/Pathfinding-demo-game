// ObstacleData.cs — Obstacle Mechanics
// Data types for player-placed obstacles.

namespace NeuralArchitects
{
    // ===== OBSTACLE TYPE =====

    /// <summary>
    /// Types of obstacles the player can place on the grid.
    /// </summary>
    public enum ObstacleType
    {
        /// <summary>Random cluster of blocking cubes within a radius.</summary>
        Cluster,

        /// <summary>Linear wall of blocking cubes perpendicular to tower direction.</summary>
        Barrier,

        /// <summary>Dynamic shifting maze: blocks randomly rise and retract within the area, blocking ~50% of cells at any moment.</summary>
        TerrainDistortion
    }

    // ===== OBSTACLE DATA =====

    /// <summary>
    /// Per-obstacle instance data. Stored in pre-allocated pool.
    /// </summary>
    public struct ObstacleData
    {
        /// <summary>Unique obstacle ID (monotonically increasing).</summary>
        public int Id;

        /// <summary>Obstacle type determines grid behavior and visual style.</summary>
        public ObstacleType Type;

        /// <summary>Center grid coordinate of the obstacle placement.</summary>
        public GridCoord Origin;

        /// <summary>Time.time when the obstacle was placed.</summary>
        public float SpawnTime;

        /// <summary>Seconds until the obstacle expires and is removed.</summary>
        public float Lifetime;

        /// <summary>Whether this pool slot is currently active.</summary>
        public bool IsActive;

        /// <summary>Number of grid cells affected by this obstacle.</summary>
        public int CellCount;

        /// <summary>Start index into ObstacleManager's flat cell array.</summary>
        public int CellStartIndex;

        /// <summary>Whether ALL grid modifications have been applied.</summary>
        public bool GridApplied;

        /// <summary>Number of cells whose grid changes have been applied so far.</summary>
        public int CellsAppliedCount;
    }
}
