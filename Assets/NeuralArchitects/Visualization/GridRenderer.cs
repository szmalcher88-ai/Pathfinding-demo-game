// GridRenderer.cs - Phase 3: Visualization
// Renders grid floor lines and cell overlays using Gizmos/GL.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Renders grid floor visualization using OnDrawGizmos.
    /// Shows walkable/blocked cells, resources, and grid lines.
    /// </summary>
    public class GridRenderer : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("References")]
        [Tooltip("Visualization config")]
        public VisualizationConfig VizConfig;

        [Header("Display")]
        [Tooltip("Which layer to display (0-based)")]
        public int DisplayLayer = 0;

        [Tooltip("Show grid lines")]
        public bool ShowGridLines = true;

        [Tooltip("Show cell types (walkable/blocked/resource)")]
        public bool ShowCellTypes = true;

        [Tooltip("Cell overlay opacity")]
        [Range(0f, 1f)]
        public float CellOverlayAlpha = 0.3f;

        [Tooltip("Show resource nodes as large yellow spheres")]
        public bool ShowResourceNodes = true;

        [Tooltip("Resource sphere radius")]
        [Range(0.5f, 3f)]
        public float ResourceSphereRadius = 1.5f;

        // ===== GRID REFERENCE =====

        private SharedGrid _grid;
        private ResourceManager _resourceManager;

        /// <summary>
        /// Set the grid reference for rendering.
        /// </summary>
        public void SetGrid(SharedGrid grid)
        {
            _grid = grid;
        }

        /// <summary>
        /// Set the resource manager reference for rendering resource nodes.
        /// </summary>
        public void SetResourceManager(ResourceManager resourceManager)
        {
            _resourceManager = resourceManager;
        }

        // ===== GIZMOS =====

        private void OnDrawGizmos()
        {
            if (_grid == null || VizConfig == null) return;

            float cellSize = VizConfig.CellSize;
            float layerY = DisplayLayer * VizConfig.LayerHeight;

            if (ShowGridLines)
            {
                DrawGridLines(cellSize, layerY);
            }

            if (ShowCellTypes)
            {
                DrawCellOverlays(cellSize, layerY);
            }

            if (ShowResourceNodes && _resourceManager != null)
            {
                DrawResourceNodes(cellSize, layerY);
            }
        }

        private void DrawGridLines(float cellSize, float layerY)
        {
            Gizmos.color = VizConfig.GridLineColor;

            // Vertical lines
            for (int x = 0; x <= _grid.Width; x++)
            {
                Vector3 start = new Vector3(x * cellSize - cellSize * 0.5f, layerY, -cellSize * 0.5f);
                Vector3 end = new Vector3(x * cellSize - cellSize * 0.5f, layerY,
                    _grid.Height * cellSize - cellSize * 0.5f);
                Gizmos.DrawLine(start, end);
            }

            // Horizontal lines
            for (int y = 0; y <= _grid.Height; y++)
            {
                Vector3 start = new Vector3(-cellSize * 0.5f, layerY, y * cellSize - cellSize * 0.5f);
                Vector3 end = new Vector3(_grid.Width * cellSize - cellSize * 0.5f, layerY,
                    y * cellSize - cellSize * 0.5f);
                Gizmos.DrawLine(start, end);
            }
        }

        private void DrawCellOverlays(float cellSize, float layerY)
        {
            Vector3 cubeSize = new Vector3(cellSize * 0.9f, 0.1f, cellSize * 0.9f);

            for (int y = 0; y < _grid.Height; y++)
            {
                for (int x = 0; x < _grid.Width; x++)
                {
                    CellState state = _grid.GetCell(x, y, DisplayLayer);
                    Color color;

                    if ((state & CellState.Resource) != 0)
                    {
                        color = VizConfig.ResourceColor;
                    }
                    else if ((state & CellState.Blocked) != 0)
                    {
                        color = VizConfig.BlockedColor;
                    }
                    else if ((state & CellState.Walkable) != 0)
                    {
                        color = VizConfig.WalkableColor;
                    }
                    else
                    {
                        continue;
                    }

                    color.a *= CellOverlayAlpha;
                    Gizmos.color = color;

                    Vector3 center = new Vector3(x * cellSize, layerY, y * cellSize);
                    Gizmos.DrawCube(center, cubeSize);
                }
            }
        }

        private void DrawResourceNodes(float cellSize, float layerY)
        {
            int nodeCount = _resourceManager.TotalNodeCount;

            for (int i = 0; i < nodeCount; i++)
            {
                ResourceNode node = _resourceManager.GetNode(i);
                if (!node.IsActive) continue;

                Vector3 worldPos = new Vector3(
                    node.Position.X * cellSize,
                    layerY + ResourceSphereRadius,
                    node.Position.Y * cellSize);

                // Bright yellow for active resources
                Gizmos.color = new Color(1.0f, 0.95f, 0.1f, 0.85f);
                Gizmos.DrawSphere(worldPos, ResourceSphereRadius);

                // Wire sphere outline for visibility
                Gizmos.color = new Color(0.8f, 0.6f, 0.0f, 1.0f);
                Gizmos.DrawWireSphere(worldPos, ResourceSphereRadius);
            }

            // Draw depleted nodes as dark semi-transparent
            for (int i = 0; i < nodeCount; i++)
            {
                ResourceNode node = _resourceManager.GetNode(i);
                if (node.IsActive) continue;

                Vector3 worldPos = new Vector3(
                    node.Position.X * cellSize,
                    layerY + ResourceSphereRadius * 0.5f,
                    node.Position.Y * cellSize);

                Gizmos.color = new Color(0.4f, 0.4f, 0.1f, 0.3f);
                Gizmos.DrawSphere(worldPos, ResourceSphereRadius * 0.5f);
            }

            // ===== DEBRIS NODES (Sprint 2B-2) =====
            // Draw debris as orange-red spheres, slightly smaller than normal resources

            int debrisPoolSize = _resourceManager.DebrisPoolSize;
            for (int i = 0; i < debrisPoolSize; i++)
            {
                ResourceNode debris = _resourceManager.GetDebrisNode(i);
                if (!debris.IsActive) continue;

                Vector3 worldPos = new Vector3(
                    debris.Position.X * cellSize,
                    layerY + ResourceSphereRadius * 0.8f,
                    debris.Position.Y * cellSize);

                // Orange-red for debris
                Gizmos.color = new Color(1.0f, 0.35f, 0.1f, 0.9f);
                Gizmos.DrawSphere(worldPos, ResourceSphereRadius * 0.8f);

                // Wire outline
                Gizmos.color = new Color(0.8f, 0.2f, 0.0f, 1.0f);
                Gizmos.DrawWireSphere(worldPos, ResourceSphereRadius * 0.8f);
            }
        }
    }
}
