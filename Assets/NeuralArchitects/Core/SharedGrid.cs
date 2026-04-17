// SharedGrid.cs - Phase 1: Grid Architecture
// Multi-layer 2D grid with NativeArray storage and allocation-free neighbor lookup

using System;
using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Mathematics;

namespace NeuralArchitects
{
    /// <summary>
    /// Multi-layer 2D grid storing cell states as byte flags in a NativeArray.
    /// Thread-safe for reads from Jobs. Writes must happen on the main thread.
    /// </summary>
    public class SharedGrid : IDisposable
    {
        // ===== STORAGE =====

        private NativeArray<byte> _cells;
        private int _width;
        private int _height;
        private int _layerCount;
        private int _cellsPerLayer;
        private int _totalCells;
        private bool _disposed;

        // ===== EVENTS =====

        /// <summary>
        /// Fired when a cell state changes. Parameters: coord, oldState, newState.
        /// </summary>
        public event Action<GridCoord, CellState, CellState> OnGridChanged;

        // ===== PROPERTIES =====

        /// <summary>
        /// Grid width in cells.
        /// </summary>
        public int Width
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { return _width; }
        }

        /// <summary>
        /// Grid height in cells.
        /// </summary>
        public int Height
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { return _height; }
        }

        /// <summary>
        /// Number of vertical layers.
        /// </summary>
        public int LayerCount
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { return _layerCount; }
        }

        /// <summary>
        /// Total cell count across all layers.
        /// </summary>
        public int TotalCells
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { return _totalCells; }
        }

        /// <summary>
        /// Direct read-only access to grid data for Jobs.
        /// </summary>
        public NativeArray<byte> RawCells
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { return _cells; }
        }

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a grid from configuration. All cells initialized to Walkable.
        /// </summary>
        public SharedGrid(GridConfig config)
        {
            _width = config.Width;
            _height = config.Height;
            _layerCount = config.LayerCount;
            _cellsPerLayer = _width * _height;
            _totalCells = _cellsPerLayer * _layerCount;

            _cells = new NativeArray<byte>(_totalCells, Allocator.Persistent);

            // Initialize all cells as walkable
            for (int i = 0; i < _totalCells; i++)
            {
                _cells[i] = (byte)CellState.Walkable;
            }
        }

        /// <summary>
        /// Create a grid with explicit dimensions. All cells initialized to Walkable.
        /// </summary>
        public SharedGrid(int width, int height, int layerCount)
        {
            _width = width;
            _height = height;
            _layerCount = layerCount;
            _cellsPerLayer = _width * _height;
            _totalCells = _cellsPerLayer * _layerCount;

            _cells = new NativeArray<byte>(_totalCells, Allocator.Persistent);

            for (int i = 0; i < _totalCells; i++)
            {
                _cells[i] = (byte)CellState.Walkable;
            }
        }

        // ===== FLAT INDEX CONVERSION =====

        /// <summary>
        /// Convert grid coordinate to flat array index.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int ToFlatIndex(GridCoord coord)
        {
            return coord.X + coord.Y * _width + coord.Layer * _cellsPerLayer;
        }

        /// <summary>
        /// Convert x, y, layer to flat array index.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int ToFlatIndex(int x, int y, int layer)
        {
            return x + y * _width + layer * _cellsPerLayer;
        }

        /// <summary>
        /// Convert flat array index back to grid coordinate.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public GridCoord FromFlatIndex(int index)
        {
            int layer = index / _cellsPerLayer;
            int remainder = index - layer * _cellsPerLayer;
            int y = remainder / _width;
            int x = remainder - y * _width;
            return new GridCoord(x, y, layer);
        }

        /// <summary>
        /// Static flat index conversion for Burst jobs.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ToFlatIndexStatic(int x, int y, int layer, int width, int cellsPerLayer)
        {
            return x + y * width + layer * cellsPerLayer;
        }

        /// <summary>
        /// Static reverse conversion for Burst jobs.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static GridCoord FromFlatIndexStatic(int index, int width, int cellsPerLayer)
        {
            int layer = index / cellsPerLayer;
            int remainder = index - layer * cellsPerLayer;
            int y = remainder / width;
            int x = remainder - y * width;
            return new GridCoord(x, y, layer);
        }

        // ===== CELL ACCESS =====

        /// <summary>
        /// Get cell state at coordinate.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public CellState GetCell(GridCoord coord)
        {
            return (CellState)_cells[ToFlatIndex(coord)];
        }

        /// <summary>
        /// Get cell state at x, y, layer.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public CellState GetCell(int x, int y, int layer)
        {
            return (CellState)_cells[ToFlatIndex(x, y, layer)];
        }

        /// <summary>
        /// Set cell state at coordinate. Fires OnGridChanged if state differs.
        /// </summary>
        public void SetCell(GridCoord coord, CellState state)
        {
            int idx = ToFlatIndex(coord);
            CellState oldState = (CellState)_cells[idx];
            if (oldState != state)
            {
                _cells[idx] = (byte)state;
                OnGridChanged?.Invoke(coord, oldState, state);
            }
        }

        /// <summary>
        /// Add flags to a cell via bitwise OR.
        /// </summary>
        public void SetCellFlags(GridCoord coord, CellState flags)
        {
            int idx = ToFlatIndex(coord);
            CellState oldState = (CellState)_cells[idx];
            CellState newState = oldState | flags;
            if (oldState != newState)
            {
                _cells[idx] = (byte)newState;
                OnGridChanged?.Invoke(coord, oldState, newState);
            }
        }

        /// <summary>
        /// Remove flags from a cell via bitwise AND NOT.
        /// </summary>
        public void ClearCellFlags(GridCoord coord, CellState flags)
        {
            int idx = ToFlatIndex(coord);
            CellState oldState = (CellState)_cells[idx];
            CellState newState = oldState & ~flags;
            if (oldState != newState)
            {
                _cells[idx] = (byte)newState;
                OnGridChanged?.Invoke(coord, oldState, newState);
            }
        }

        // ===== QUERIES =====

        /// <summary>
        /// Check if coordinate is within grid bounds.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsValid(GridCoord coord)
        {
            return coord.X >= 0 && coord.X < _width &&
                   coord.Y >= 0 && coord.Y < _height &&
                   coord.Layer >= 0 && coord.Layer < _layerCount;
        }

        /// <summary>
        /// Check if cell is walkable (has Walkable flag and not Blocked).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsWalkable(GridCoord coord)
        {
            if (!IsValid(coord)) return false;
            byte cell = _cells[ToFlatIndex(coord)];
            return (cell & (byte)CellState.Walkable) != 0 &&
                   (cell & (byte)CellState.Blocked) == 0;
        }

        /// <summary>
        /// Check if cell is a ramp (connects to layer above).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsRamp(GridCoord coord)
        {
            if (!IsValid(coord)) return false;
            return (_cells[ToFlatIndex(coord)] & (byte)CellState.Ramp) != 0;
        }

        /// <summary>
        /// Static walkability check for Burst jobs.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsWalkableStatic(int x, int y, int layer, NativeArray<byte> gridData,
            int width, int height, int layers, int cellsPerLayer)
        {
            if (x < 0 || x >= width || y < 0 || y >= height || layer < 0 || layer >= layers)
                return false;
            byte cell = gridData[x + y * width + layer * cellsPerLayer];
            return (cell & (byte)CellState.Walkable) != 0 &&
                   (cell & (byte)CellState.Blocked) == 0;
        }

        /// <summary>
        /// Static ramp check for Burst jobs.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsRampStatic(int x, int y, int layer, NativeArray<byte> gridData,
            int width, int cellsPerLayer)
        {
            int idx = x + y * width + layer * cellsPerLayer;
            return (gridData[idx] & (byte)CellState.Ramp) != 0;
        }

        // ===== NEIGHBORS (ALLOCATION-FREE) =====

        /// <summary>
        /// Get walkable neighbors of a cell. 4-connected on same layer, plus ramp connections.
        /// Clears and fills the provided NativeList. Returns neighbor count.
        /// </summary>
        public int GetNeighbors(GridCoord coord, ref NativeList<GridCoord> neighbors)
        {
            neighbors.Clear();

            int x = coord.X;
            int y = coord.Y;
            int layer = coord.Layer;

            // 4 cardinal neighbors on same layer
            if (x > 0 && IsWalkable(new GridCoord(x - 1, y, layer)))
                neighbors.Add(new GridCoord(x - 1, y, layer));

            if (x < _width - 1 && IsWalkable(new GridCoord(x + 1, y, layer)))
                neighbors.Add(new GridCoord(x + 1, y, layer));

            if (y > 0 && IsWalkable(new GridCoord(x, y - 1, layer)))
                neighbors.Add(new GridCoord(x, y - 1, layer));

            if (y < _height - 1 && IsWalkable(new GridCoord(x, y + 1, layer)))
                neighbors.Add(new GridCoord(x, y + 1, layer));

            // Ramp UP: if current cell is a ramp, connect to layer above
            if (layer < _layerCount - 1 && IsRamp(coord))
            {
                GridCoord above = new GridCoord(x, y, layer + 1);
                if (IsWalkable(above))
                    neighbors.Add(above);
            }

            // Ramp DOWN: if cell below is a ramp, connect to layer below
            if (layer > 0)
            {
                GridCoord below = new GridCoord(x, y, layer - 1);
                if (IsRamp(below) && IsWalkable(below))
                    neighbors.Add(below);
            }

            return neighbors.Length;
        }

        /// <summary>
        /// Static neighbor lookup for Burst jobs. Operates on raw NativeArray.
        /// </summary>
        public static int GetNeighborsStatic(int x, int y, int layer,
            NativeArray<byte> gridData, int width, int height, int layers, int cellsPerLayer,
            ref NativeList<GridCoord> neighbors)
        {
            neighbors.Clear();

            // 4 cardinal neighbors on same layer
            if (x > 0 && IsWalkableStatic(x - 1, y, layer, gridData, width, height, layers, cellsPerLayer))
                neighbors.Add(new GridCoord(x - 1, y, layer));

            if (x < width - 1 && IsWalkableStatic(x + 1, y, layer, gridData, width, height, layers, cellsPerLayer))
                neighbors.Add(new GridCoord(x + 1, y, layer));

            if (y > 0 && IsWalkableStatic(x, y - 1, layer, gridData, width, height, layers, cellsPerLayer))
                neighbors.Add(new GridCoord(x, y - 1, layer));

            if (y < height - 1 && IsWalkableStatic(x, y + 1, layer, gridData, width, height, layers, cellsPerLayer))
                neighbors.Add(new GridCoord(x, y + 1, layer));

            // Ramp UP: current cell is ramp -> connect above
            if (layer < layers - 1)
            {
                int curIdx = x + y * width + layer * cellsPerLayer;
                if ((gridData[curIdx] & (byte)CellState.Ramp) != 0)
                {
                    if (IsWalkableStatic(x, y, layer + 1, gridData, width, height, layers, cellsPerLayer))
                        neighbors.Add(new GridCoord(x, y, layer + 1));
                }
            }

            // Ramp DOWN: cell below is ramp -> connect below
            if (layer > 0)
            {
                int belowIdx = x + y * width + (layer - 1) * cellsPerLayer;
                if ((gridData[belowIdx] & (byte)CellState.Ramp) != 0)
                {
                    if (IsWalkableStatic(x, y, layer - 1, gridData, width, height, layers, cellsPerLayer))
                        neighbors.Add(new GridCoord(x, y, layer - 1));
                }
            }

            return neighbors.Length;
        }

        /// <summary>
        /// Count walkable neighbors (for density calculation). No allocations.
        /// </summary>
        public int GetNeighborCount(GridCoord coord)
        {
            int count = 0;
            int x = coord.X;
            int y = coord.Y;
            int layer = coord.Layer;

            if (x > 0 && IsWalkable(new GridCoord(x - 1, y, layer))) count++;
            if (x < _width - 1 && IsWalkable(new GridCoord(x + 1, y, layer))) count++;
            if (y > 0 && IsWalkable(new GridCoord(x, y - 1, layer))) count++;
            if (y < _height - 1 && IsWalkable(new GridCoord(x, y + 1, layer))) count++;

            if (layer < _layerCount - 1 && IsRamp(coord))
            {
                GridCoord above = new GridCoord(x, y, layer + 1);
                if (IsWalkable(above)) count++;
            }
            if (layer > 0)
            {
                GridCoord below = new GridCoord(x, y, layer - 1);
                if (IsRamp(below) && IsWalkable(below)) count++;
            }

            return count;
        }

        // ===== GENERATION =====

        /// <summary>
        /// Generate terrain using DeterministicRNG. Places obstacles and ramps.
        /// Clears the tower footprint + buffer zone and carves 3-cell-wide corridors
        /// from the tower to grid edges for resource accessibility.
        /// </summary>
        /// <param name="config">Grid config with dimensions and obstacle density.</param>
        /// <param name="towerCenterX">Tower center X (-1 = no tower exclusion zones).</param>
        /// <param name="towerCenterY">Tower center Y (-1 = no tower exclusion zones).</param>
        /// <param name="towerBaseWidth">Tower base width in cells (used only when center >= 0).</param>
        public void Generate(GridConfig config, int towerCenterX = -1, int towerCenterY = -1,
            int towerBaseWidth = 16)
        {
            DeterministicRNG.Init(config.MasterSeed);

            // Reset all cells to walkable
            for (int i = 0; i < _totalCells; i++)
            {
                _cells[i] = (byte)CellState.Walkable;
            }

            // Tower exclusion zones: only apply when tower center is explicitly provided.
            // Tests call Generate(config) without tower info → no exclusion zones.
            bool hasTowerExclusion = (towerCenterX >= 0 && towerCenterY >= 0);
            int towerMinX = 0, towerMaxX = 0, towerMinY = 0, towerMaxY = 0;
            int corridorHalf = 1;

            if (hasTowerExclusion)
            {
                int towerHalf = towerBaseWidth / 2;
                int towerBuffer = 3; // Extra cells around tower kept clear
                towerMinX = towerCenterX - towerHalf - towerBuffer;
                towerMaxX = towerCenterX + towerHalf + towerBuffer;
                towerMinY = towerCenterY - towerHalf - towerBuffer;
                towerMaxY = towerCenterY + towerHalf + towerBuffer;
                if (towerMinX < 1) towerMinX = 1;
                if (towerMinY < 1) towerMinY = 1;
                if (towerMaxX >= _width - 1) towerMaxX = _width - 2;
                if (towerMaxY >= _height - 1) towerMaxY = _height - 2;
            }

            // Place obstacles per layer
            for (int layer = 0; layer < _layerCount; layer++)
            {
                for (int y = 0; y < _height; y++)
                {
                    for (int x = 0; x < _width; x++)
                    {
                        // Skip border cells (keep perimeter walkable for connectivity)
                        if (x == 0 || x == _width - 1 || y == 0 || y == _height - 1)
                            continue;

                        // Always consume the RNG value to keep deterministic sequence
                        // consistent regardless of tower exclusion parameters.
                        float roll = DeterministicRNG.NextFloat01();

                        if (hasTowerExclusion)
                        {
                            // Skip tower footprint + buffer zone
                            if (x >= towerMinX && x <= towerMaxX &&
                                y >= towerMinY && y <= towerMaxY)
                                continue;

                            // Skip cardinal corridors from tower to grid edges (3 cells wide).
                            // North/South corridors: x near towerCenterX
                            if (x >= towerCenterX - corridorHalf && x <= towerCenterX + corridorHalf)
                                continue;
                            // East/West corridors: y near towerCenterY
                            if (y >= towerCenterY - corridorHalf && y <= towerCenterY + corridorHalf)
                                continue;
                        }

                        if (roll < config.ObstacleDensity)
                        {
                            int idx = ToFlatIndex(x, y, layer);
                            _cells[idx] = (byte)CellState.Blocked;
                        }
                    }
                }
            }

            // Ramps are now placed exclusively by TowerBuilder.PlaceLayerRamps()
            // when a layer reaches 60% fill. No terrain ramps are generated here.
            // The RNG calls below preserve deterministic sequence for backward compatibility.
            if (_layerCount > 1)
            {
                for (int layer = 0; layer < _layerCount - 1; layer++)
                {
                    for (int y = 1; y < _height - 1; y++)
                    {
                        for (int x = 1; x < _width - 1; x++)
                        {
                            // Consume RNG to keep deterministic sequence identical
                            DeterministicRNG.NextFloat01();
                        }
                    }
                }
            }
        }

        // ===== SNAPSHOT =====

        /// <summary>
        /// Create a thread-safe copy of the grid data for Burst jobs.
        /// Caller is responsible for disposing the returned array.
        /// </summary>
        public NativeArray<byte> CreateSnapshot(Allocator allocator)
        {
            var snapshot = new NativeArray<byte>(_totalCells, allocator);
            NativeArray<byte>.Copy(_cells, snapshot);
            return snapshot;
        }

        // ===== OBSTACLE DENSITY =====

        /// <summary>
        /// Calculate local obstacle density around a coordinate within a given radius.
        /// Returns value in range [0..1].
        /// </summary>
        public float GetLocalObstacleDensity(GridCoord coord, int radius)
        {
            int blocked = 0;
            int total = 0;

            int minX = coord.X - radius;
            if (minX < 0) minX = 0;
            int maxX = coord.X + radius;
            if (maxX >= _width) maxX = _width - 1;
            int minY = coord.Y - radius;
            if (minY < 0) minY = 0;
            int maxY = coord.Y + radius;
            if (maxY >= _height) maxY = _height - 1;

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    total++;
                    byte cell = _cells[ToFlatIndex(x, y, coord.Layer)];
                    if ((cell & (byte)CellState.Blocked) != 0)
                        blocked++;
                }
            }

            return total > 0 ? (float)blocked / total : 0f;
        }

        // ===== NOTIFY =====

        /// <summary>
        /// Manually fire grid changed event for a coordinate.
        /// </summary>
        public void NotifyGridChanged(GridCoord coord)
        {
            CellState state = GetCell(coord);
            OnGridChanged?.Invoke(coord, state, state);
        }

        // ===== LIFECYCLE =====

        /// <summary>
        /// Dispose NativeArray storage.
        /// </summary>
        public void Dispose()
        {
            if (!_disposed && _cells.IsCreated)
            {
                _cells.Dispose();
                _disposed = true;
            }
        }
    }
}
