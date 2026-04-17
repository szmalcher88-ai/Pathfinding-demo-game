// GridConfig.cs - Phase 1: Grid Architecture
// ScriptableObject holding all grid and pathfinding tunables

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Central configuration for grid dimensions, pathfinding budgets, and generation parameters.
    /// </summary>
    [CreateAssetMenu(fileName = "GridConfig", menuName = "NeuralArchitects/Grid Config")]
    public class GridConfig : ScriptableObject
    {
        // ===== GRID DIMENSIONS =====

        [Header("Grid Dimensions")]
        [Tooltip("Grid width in cells")]
        public int Width = 64;

        [Tooltip("Grid height in cells")]
        public int Height = 64;

        [Tooltip("Number of vertical layers (floors). Must exceed pyramid height + 1 for ramp landings.")]
        [Range(1, 16)]
        public int LayerCount = 12;

        // ===== GENERATION =====

        [Header("Generation")]
        [Tooltip("Master seed for deterministic RNG — critical for Phase 4 split-screen")]
        public uint MasterSeed = 42;

        [Tooltip("Obstacle density per layer [0..1]")]
        [Range(0f, 0.5f)]
        public float ObstacleDensity = 0.25f;

        [Tooltip("Probability of a ramp at eligible positions")]
        [Range(0f, 0.1f)]
        public float RampDensity = 0.03f;

        // ===== PATHFINDING =====

        [Header("Pathfinding")]
        [Tooltip("Max path requests processed per frame (15 keeps frame time under 10ms for 100 agents)")]
        [Range(1, 100)]
        public int PathBudgetPerFrame = 15;

        [Tooltip("Max nodes A* can expand before giving up (3000 caps worst-case cross-layer paths)")]
        [Range(100, 50000)]
        public int MaxNodesPerPath = 3000;

        [Tooltip("A* heuristic weight (1.0 = standard, >1 = greedy)")]
        [Range(1.0f, 3.0f)]
        public float HeuristicWeight = 1.2f;

        [Tooltip("Cost penalty for traversing a ramp between layers")]
        [Range(1f, 20f)]
        public float LayerTransitionPenalty = 10f;

        // ===== METRICS =====

        [Header("Metrics")]
        [Tooltip("Ring buffer size for metrics history (frames)")]
        public int MetricsRingBufferSize = 300;

        // ===== COMPUTED PROPERTIES =====

        /// <summary>
        /// Total number of cells across all layers.
        /// </summary>
        public int TotalCells
        {
            get { return Width * Height * LayerCount; }
        }

        /// <summary>
        /// Number of cells per layer.
        /// </summary>
        public int CellsPerLayer
        {
            get { return Width * Height; }
        }
    }
}
