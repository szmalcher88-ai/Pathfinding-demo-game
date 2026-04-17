// VisualizationConfig.cs - Phase 3: Visualization
// ScriptableObject with rendering and camera parameters

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Configuration for visualization and rendering.
    /// </summary>
    [CreateAssetMenu(fileName = "VisualizationConfig", menuName = "NeuralArchitects/Visualization Config")]
    public class VisualizationConfig : ScriptableObject
    {
        // ===== GRID SIZING =====

        [Header("Grid Sizing")]
        [Tooltip("World size of each grid cell")]
        public float CellSize = 1.0f;

        [Tooltip("World height between grid layers (should be slightly more than BlockScale.y for tight stacking)")]
        public float LayerHeight = 1.0f;

        // ===== BLOCK RENDERING =====

        [Header("Block Rendering")]
        [Tooltip("Mesh to use for tower blocks (instanced)")]
        public Mesh BlockMesh;

        [Tooltip("Material for tower blocks (must support instancing)")]
        public Material BlockMaterial;

        [Tooltip("Scale of each block in world units")]
        public Vector3 BlockScale = new Vector3(0.9f, 0.5f, 0.9f);

        // ===== AGENT RENDERING =====

        [Header("Agent Rendering")]
        [Tooltip("Mesh to use for agents")]
        public Mesh AgentMesh;

        [Tooltip("Material for agents (must support instancing)")]
        public Material AgentMaterial;

        [Tooltip("Scale of each agent in world units")]
        public Vector3 AgentScale = new Vector3(0.4f, 0.8f, 0.4f);

        // ===== COLORS =====

        [Header("Colors")]
        [Tooltip("Color for Builder agents")]
        public Color BuilderColor = new Color(0.2f, 0.6f, 1.0f);

        [Tooltip("Color for Courier agents")]
        public Color CourierColor = new Color(1.0f, 0.8f, 0.2f);

        [Tooltip("Color for Explorer agents")]
        public Color ExplorerColor = new Color(0.2f, 1.0f, 0.4f);

        [Tooltip("Color for agents carrying resources")]
        public Color CarryingColor = new Color(1.0f, 0.4f, 0.1f);

        [Tooltip("Color for Stuck agents")]
        public Color StuckColor = new Color(1.0f, 0.1f, 0.1f);

        [Tooltip("Color for tower blocks (base)")]
        public Color BlockBaseColor = new Color(0.6f, 0.6f, 0.7f);

        [Tooltip("Color for grid floor lines")]
        public Color GridLineColor = new Color(0.3f, 0.3f, 0.3f, 0.5f);

        [Tooltip("Color for walkable cells")]
        public Color WalkableColor = new Color(0.4f, 0.5f, 0.4f, 0.3f);

        [Tooltip("Color for blocked cells")]
        public Color BlockedColor = new Color(0.6f, 0.2f, 0.2f, 0.5f);

        [Tooltip("Color for resource cells")]
        public Color ResourceColor = new Color(0.9f, 0.9f, 0.2f, 0.7f);

        [Tooltip("Color for ramp blocks")]
        public Color RampColor = new Color(1.0f, 0.6f, 0.1f);

        [Tooltip("Scale for ramp blocks (stretched to look like a ramp)")]
        public Vector3 RampScale = new Vector3(0.9f, 0.3f, 0.9f);

        [Tooltip("Optional separate material for ramps (if null, uses BlockMaterial)")]
        public Material RampMaterial;

        // ===== PARTICLE EFFECTS =====

        [Header("Particle Effects")]
        [Tooltip("Enable block placement particle effects")]
        public bool EnablePlacementVFX = true;

        // ===== CAMERA =====

        [Header("Camera")]
        [Tooltip("Default camera distance from center")]
        public float DefaultCameraDistance = 50f;

        [Tooltip("Camera rotation speed")]
        public float CameraRotationSpeed = 60f;

        [Tooltip("Camera zoom speed")]
        public float CameraZoomSpeed = 10f;

        [Tooltip("Minimum camera distance")]
        public float MinCameraDistance = 10f;

        [Tooltip("Maximum camera distance")]
        public float MaxCameraDistance = 120f;

        [Tooltip("Default camera pitch angle")]
        public float DefaultCameraPitch = 45f;
    }
}
