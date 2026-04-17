// ExperienceMapGizmos.cs - Phase 2: Debug Visualization
// Draws heatmap overlay of ExperienceMap data using OnDrawGizmos.
// Supports multiple visualization modes: TrafficDensity, PathFailure, NodeExpansions, Composite.

#if UNITY_EDITOR
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Visualization mode for the experience map gizmos.
    /// </summary>
    public enum ExperienceMapVisualization : byte
    {
        Composite,
        TrafficDensity,
        PathFailure,
        NodeExpansions
    }

    /// <summary>
    /// Draws a heatmap overlay of ExperienceMap data in the Scene view.
    /// Attach to a GameObject and assign the ExperienceMap reference at runtime.
    /// </summary>
    [ExecuteInEditMode]
    public class ExperienceMapGizmos : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Visualization")]
        [Tooltip("Which data channel to visualize")]
        public ExperienceMapVisualization Mode = ExperienceMapVisualization.Composite;

        [Tooltip("Layer to visualize")]
        [Range(0, 7)]
        public int VisualizeLayer = 0;

        [Tooltip("Cell size for gizmo drawing")]
        public float CellSize = 1.0f;

        [Tooltip("Gizmo opacity")]
        [Range(0f, 1f)]
        public float Opacity = 0.5f;

        [Tooltip("Enable/disable visualization")]
        public bool ShowHeatmap = true;

        // ===== COLORS =====

        [Header("Color Ramp")]
        [Tooltip("Low cost color")]
        public Color LowColor = new Color(0f, 0.5f, 1f, 0.3f);

        [Tooltip("Medium cost color")]
        public Color MidColor = new Color(1f, 1f, 0f, 0.5f);

        [Tooltip("High cost color")]
        public Color HighColor = new Color(1f, 0f, 0f, 0.7f);

        // ===== RUNTIME REFERENCE =====

        /// <summary>
        /// Set this at runtime from your game manager.
        /// </summary>
        [System.NonSerialized]
        public ExperienceMap Map;

        // ===== GIZMOS =====

        private void OnDrawGizmos()
        {
            if (!ShowHeatmap || Map == null) return;
            if (VisualizeLayer >= Map.LayerCount) return;

            float maxVal = GetMaxValue();
            if (maxVal <= 0f) maxVal = 1f;

            Vector3 offset = transform.position;

            for (int y = 0; y < Map.Height; y++)
            {
                for (int x = 0; x < Map.Width; x++)
                {
                    GridCoord coord = new GridCoord(x, y, VisualizeLayer);
                    float value = GetValue(coord);
                    float normalized = value / maxVal;

                    if (normalized < 0.01f) continue; // Skip near-zero cells

                    Color color = GetHeatColor(normalized);
                    color.a *= Opacity;
                    Gizmos.color = color;

                    Vector3 pos = offset + new Vector3(
                        x * CellSize + CellSize * 0.5f,
                        VisualizeLayer * CellSize * 3f,
                        y * CellSize + CellSize * 0.5f);

                    Gizmos.DrawCube(pos, new Vector3(CellSize * 0.9f, CellSize * 0.1f, CellSize * 0.9f));
                }
            }
        }

        // ===== VALUE EXTRACTION =====

        private float GetValue(GridCoord coord)
        {
            ExperienceCell cell = Map.GetCellData(coord);

            switch (Mode)
            {
                case ExperienceMapVisualization.TrafficDensity:
                    return cell.TrafficDensity;
                case ExperienceMapVisualization.PathFailure:
                    return cell.PathFailureCount;
                case ExperienceMapVisualization.NodeExpansions:
                    return cell.AccumulatedNodeExpansions;
                case ExperienceMapVisualization.Composite:
                default:
                    return Map.GetCost(coord);
            }
        }

        private float GetMaxValue()
        {
            switch (Mode)
            {
                case ExperienceMapVisualization.Composite:
                    return Map.GetMaxCompositeCost();
                default:
                    // Scan for max of the specific channel
                    float maxVal = 0f;
                    for (int y = 0; y < Map.Height; y++)
                    {
                        for (int x = 0; x < Map.Width; x++)
                        {
                            float val = GetValue(new GridCoord(x, y, VisualizeLayer));
                            if (val > maxVal) maxVal = val;
                        }
                    }
                    return maxVal;
            }
        }

        // ===== COLOR RAMP =====

        private Color GetHeatColor(float t)
        {
            // 3-stop gradient: low -> mid -> high
            if (t < 0.5f)
            {
                float localT = t * 2f;
                return Color.Lerp(LowColor, MidColor, localT);
            }
            else
            {
                float localT = (t - 0.5f) * 2f;
                return Color.Lerp(MidColor, HighColor, localT);
            }
        }
    }
}
#endif
