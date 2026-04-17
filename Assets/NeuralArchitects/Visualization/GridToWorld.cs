// GridToWorld.cs - Phase 3: Visualization Utility
// Shared static utility for converting grid coordinates to world positions

using System.Runtime.CompilerServices;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Static utility for converting between grid coordinates and world positions.
    /// All rendering and positioning code should use this class.
    /// </summary>
    public static class GridToWorld
    {
        // ===== CACHED PARAMETERS =====

        private static float _cellSize = 1.0f;
        private static float _layerHeight = 3.0f;

        /// <summary>
        /// Initialize grid-to-world conversion parameters.
        /// </summary>
        public static void Init(float cellSize, float layerHeight)
        {
            _cellSize = cellSize;
            _layerHeight = layerHeight;
        }

        /// <summary>
        /// Current cell size.
        /// </summary>
        public static float CellSize
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { return _cellSize; }
        }

        /// <summary>
        /// Current layer height.
        /// </summary>
        public static float LayerHeight
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { return _layerHeight; }
        }

        // ===== CONVERSION =====

        /// <summary>
        /// Convert a GridCoord to a world position (center of the cell).
        /// Formula: new Vector3(coord.X * cellSize, coord.Layer * layerHeight, coord.Y * cellSize)
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 ToWorld(GridCoord coord)
        {
            return new Vector3(
                coord.X * _cellSize,
                coord.Layer * _layerHeight,
                coord.Y * _cellSize
            );
        }

        /// <summary>
        /// Convert x, y, layer to world position.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 ToWorld(int x, int y, int layer)
        {
            return new Vector3(
                x * _cellSize,
                layer * _layerHeight,
                y * _cellSize
            );
        }

        /// <summary>
        /// Convert a world position to the nearest GridCoord.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static GridCoord FromWorld(Vector3 worldPos)
        {
            int x = (int)(worldPos.x / _cellSize + 0.5f);
            int layer = (int)(worldPos.y / _layerHeight + 0.5f);
            int y = (int)(worldPos.z / _cellSize + 0.5f);
            return new GridCoord(x, y, layer);
        }

        /// <summary>
        /// Get the world-space center of the grid (at layer 0).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 GetGridCenter(int gridWidth, int gridHeight)
        {
            return new Vector3(
                gridWidth * _cellSize * 0.5f,
                0f,
                gridHeight * _cellSize * 0.5f
            );
        }

        /// <summary>
        /// Interpolate between two grid positions in world space.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 Lerp(GridCoord from, GridCoord to, float t)
        {
            Vector3 a = ToWorld(from);
            Vector3 b = ToWorld(to);
            return Vector3.LerpUnclamped(a, b, t);
        }
    }
}
