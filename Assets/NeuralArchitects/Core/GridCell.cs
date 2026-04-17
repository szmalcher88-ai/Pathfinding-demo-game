// GridCell.cs - Phase 1: Grid Architecture
// Foundation types: CellState flags and GridCoord coordinate struct

using System;
using System.Runtime.CompilerServices;

namespace NeuralArchitects
{
    // ===== CELL STATE FLAGS =====

    /// <summary>
    /// Cell state represented as byte flags for cache efficiency and NativeArray compatibility.
    /// </summary>
    [Flags]
    public enum CellState : byte
    {
        Empty      = 0,
        Walkable   = 1 << 0,   // 0000_0001
        Blocked    = 1 << 1,   // 0000_0010
        Ramp       = 1 << 2,   // 0000_0100 — connects to layer above
        Resource   = 1 << 3,   // 0000_1000 — Phase 3: resource pickup
        Built      = 1 << 4,   // 0001_0000 — Phase 3: placed block
        Reserved   = 1 << 5,   // 0010_0000 — Phase 3: agent claimed
        Occupied   = 1 << 6    // 0100_0000 — agent currently standing here
    }

    // ===== GRID COORDINATE =====

    /// <summary>
    /// 3D grid coordinate with x, y, and layer. Value type with equality support.
    /// </summary>
    public readonly struct GridCoord : IEquatable<GridCoord>
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Layer;

        /// <summary>
        /// Create a grid coordinate.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public GridCoord(int x, int y, int layer)
        {
            X = x;
            Y = y;
            Layer = layer;
        }

        /// <summary>
        /// Zero coordinate (0, 0, layer 0).
        /// </summary>
        public static readonly GridCoord Zero = new GridCoord(0, 0, 0);

        /// <summary>
        /// Invalid coordinate sentinel.
        /// </summary>
        public static readonly GridCoord Invalid = new GridCoord(-1, -1, -1);

        // ===== EQUALITY =====

        /// <summary>
        /// Value equality based on x, y, and layer.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(GridCoord other)
        {
            return X == other.X && Y == other.Y && Layer == other.Layer;
        }

        public override bool Equals(object obj)
        {
            return obj is GridCoord other && Equals(other);
        }

        /// <summary>
        /// Bit-packed hash: supports up to 1024x1024 grids with 4096 layers.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override int GetHashCode()
        {
            return X | (Y << 10) | (Layer << 20);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool operator ==(GridCoord a, GridCoord b)
        {
            return a.X == b.X && a.Y == b.Y && a.Layer == b.Layer;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool operator !=(GridCoord a, GridCoord b)
        {
            return a.X != b.X || a.Y != b.Y || a.Layer != b.Layer;
        }

        // ===== DISTANCE =====

        /// <summary>
        /// Manhattan distance between two coordinates (includes layer difference).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Manhattan(GridCoord a, GridCoord b)
        {
            int dx = a.X > b.X ? a.X - b.X : b.X - a.X;
            int dy = a.Y > b.Y ? a.Y - b.Y : b.Y - a.Y;
            int dl = a.Layer > b.Layer ? a.Layer - b.Layer : b.Layer - a.Layer;
            return dx + dy + dl;
        }

        /// <summary>
        /// Layer distance between two coordinates.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int LayerDistance(GridCoord a, GridCoord b)
        {
            int dl = a.Layer - b.Layer;
            return dl > 0 ? dl : -dl;
        }

        // ===== STRING =====

        public override string ToString()
        {
            return string.Concat("(", X.ToString(), ",", Y.ToString(), ",L", Layer.ToString(), ")");
        }
    }
}
