// SimulationConfig.cs - Phase 3: Simulation
// Master configuration referencing all sub-configs

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Master simulation configuration referencing all sub-configs.
    /// </summary>
    [CreateAssetMenu(fileName = "SimulationConfig", menuName = "NeuralArchitects/Simulation Config")]
    public class SimulationConfig : ScriptableObject
    {
        // ===== CONFIG REFERENCES =====

        [Header("Sub-Configurations")]
        [Tooltip("Grid configuration")]
        public GridConfig GridConfig;

        [Tooltip("Agent behavior configuration")]
        public AgentConfig AgentConfig;

        [Tooltip("Building/tower configuration")]
        public BuildingConfig BuildingConfig;

        [Tooltip("Visualization configuration")]
        public VisualizationConfig VisualizationConfig;

        [Tooltip("Experience map configuration")]
        public ExperienceMapConfig ExperienceMapConfig;

        [Tooltip("LinUCB bandit configuration")]
        public LinUCBConfig LinUCBConfig;

        [Tooltip("MetaArchitect configuration (global control layer)")]
        public MetaArchitectConfig MetaArchitectConfig;

        [Tooltip("Obstacle placement configuration")]
        public ObstacleConfig ObstacleConfig;

        // ===== SIMULATION =====

        [Header("Simulation")]
        [Tooltip("Number of agents to spawn")]
        [Range(10, 500)]
        public int AgentCount = 100;

        [Tooltip("Time scale multiplier (1 = real-time)")]
        [Range(0.1f, 10f)]
        public float TimeScale = 1.0f;

        [Tooltip("Whether to enable the LinUCB meta-controller")]
        public bool EnableMetaController = true;

        [Tooltip("Whether to enable the experience map")]
        public bool EnableExperienceMap = true;

        [Tooltip("Target frame rate (0 = unlimited)")]
        public int TargetFrameRate = 60;

        // ===== SPAWN =====

        [Header("Spawn")]
        [Tooltip("Stagger spawn over N frames to avoid spikes")]
        public int SpawnStaggerFrames = 30;
    }
}
