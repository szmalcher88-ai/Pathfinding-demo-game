// ExperienceMapConfig.cs - Phase 2: Experience Map
// ScriptableObject holding experience map configuration

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Configuration for the multi-layer experience map.
    /// Controls decay, blur, and composite cost weights.
    /// </summary>
    [CreateAssetMenu(fileName = "ExperienceMapConfig", menuName = "NeuralArchitects/Experience Map Config")]
    public class ExperienceMapConfig : ScriptableObject
    {
        // ===== TEMPORAL DECAY =====

        [Header("Temporal Decay")]
        [Tooltip("Decay factor applied per interval (0-1). Lower = faster decay to baseline")]
        [Range(0.8f, 0.999f)]
        public float DecayFactor = 0.95f;

        [Tooltip("Seconds between decay passes")]
        [Range(0.1f, 5.0f)]
        public float DecayIntervalSeconds = 1.0f;

        // ===== SPATIAL BLUR =====

        [Header("Spatial Blur")]
        [Tooltip("Seconds between spatial blur passes")]
        [Range(0.5f, 10.0f)]
        public float BlurIntervalSeconds = 2.0f;

        [Tooltip("Blur kernel center weight (self)")]
        [Range(0.1f, 0.9f)]
        public float BlurCenterWeight = 0.5f;

        [Tooltip("Blur kernel neighbor weight (cardinal neighbors share remaining weight)")]
        [Range(0.01f, 0.25f)]
        public float BlurNeighborWeight = 0.125f;

        // ===== COMPOSITE COST WEIGHTS =====

        [Header("Composite Cost Weights")]
        [Tooltip("Weight for accumulated node expansions in composite cost")]
        [Range(0f, 1f)]
        public float NodeExpansionWeight = 0.4f;

        [Tooltip("Weight for path failure count in composite cost")]
        [Range(0f, 1f)]
        public float PathFailureWeight = 0.4f;

        [Tooltip("Weight for traffic density in composite cost")]
        [Range(0f, 1f)]
        public float TrafficDensityWeight = 0.2f;

        // ===== UPDATE PARAMETERS =====

        [Header("Update Parameters")]
        [Tooltip("How much a single success updates node expansion cost")]
        [Range(0.01f, 1.0f)]
        public float SuccessLearningRate = 0.1f;

        [Tooltip("How much a single failure updates failure count")]
        [Range(0.1f, 5.0f)]
        public float FailurePenalty = 1.0f;

        [Tooltip("Traffic density increment per path cell traversal")]
        [Range(0.01f, 1.0f)]
        public float TrafficIncrement = 0.1f;

        [Tooltip("How much a blocked cell update increases failure cost")]
        [Range(0.5f, 5.0f)]
        public float BlockedPenalty = 2.0f;

        // ===== COST RANGE =====

        [Header("Cost Range")]
        [Tooltip("Minimum experience cost value")]
        public float MinCost = 0.0f;

        [Tooltip("Maximum experience cost value")]
        public float MaxCost = 10.0f;

        [Tooltip("Default cost for unvisited cells")]
        public float DefaultCost = 0.5f;
    }
}
