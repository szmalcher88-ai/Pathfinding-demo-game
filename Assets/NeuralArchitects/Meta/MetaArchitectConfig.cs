// MetaArchitectConfig.cs - Phase 4a: MetaArchitect
// ScriptableObject configuration for the MetaArchitect controller.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Configuration for the MetaArchitect global control layer.
    /// </summary>
    [CreateAssetMenu(fileName = "MetaArchitectConfig", menuName = "NeuralArchitects/MetaArchitect Config")]
    public class MetaArchitectConfig : ScriptableObject
    {
        [Header("MetaArchitect")]
        [Tooltip("Seconds between MetaArchitect decisions")]
        [Range(5f, 60f)]
        public float DecisionInterval = 15f;

        [Tooltip("Enable/disable the MetaArchitect at runtime")]
        public bool Enabled = true;

        [Header("LinUCB Meta-Learning")]
        [Tooltip("LinUCB exploration parameter for meta-level arm selection. Higher = more exploration.")]
        [Range(0.1f, 5.0f)]
        public float MetaAlpha = 1.0f;
    }
}
