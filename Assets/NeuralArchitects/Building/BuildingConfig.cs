// BuildingConfig.cs - Phase 3: Building Logic
// ScriptableObject with tower construction parameters

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Configuration for tower building parameters.
    /// </summary>
    [CreateAssetMenu(fileName = "BuildingConfig", menuName = "NeuralArchitects/Building Config")]
    public class BuildingConfig : ScriptableObject
    {
        // ===== TOWER SHAPE =====

        [Header("Tower Shape")]
        [Tooltip("Width of the tower base in cells")]
        public int TowerBaseWidth = 16;

        [Tooltip("How much to shrink each side per layer (1 = shrink 2 total per layer)")]
        public int ShrinkPerLayer = 1;

        [Tooltip("Maximum number of tower layers to generate build sites for (0 = use grid LayerCount)")]
        [Range(0, 20)]
        public int MaxLayers = 10;

        [Tooltip("Center X of the tower base on the grid")]
        public int TowerCenterX = 32;

        [Tooltip("Center Y of the tower base on the grid")]
        public int TowerCenterY = 32;

        // ===== STRUCTURAL RULES =====

        [Header("Structural Rules")]
        [Tooltip("Minimum support cells required below a new block")]
        public int MinSupportCells = 1;

        [Tooltip("Whether to auto-place ramps at tower edges for layer transitions")]
        public bool AutoPlaceRamps = true;

        [Tooltip("How many ramps per layer edge to auto-place")]
        public int RampsPerLayerEdge = 2;

        // ===== RESOURCES =====

        [Header("Resources")]
        [Tooltip("Number of resource nodes to spawn on layer 0")]
        public int ResourceNodeCount = 20;

        [Tooltip("Resources per node before depletion")]
        public int ResourcesPerNode = 10;

        [Tooltip("Time in seconds for a depleted node to respawn (10s balances 100 agents vs 20 nodes)")]
        public float ResourceRespawnTime = 10f;

        [Tooltip("Minimum distance from tower center for resource nodes")]
        public int ResourceMinDistFromTower = 8;

        // ===== GRID CHANGE BATCHING =====

        [Header("Grid Changes")]
        [Tooltip("Maximum pending grid changes before force-flush")]
        public int MaxPendingChanges = 64;
    }
}
